// SPDX-License-Identifier: MIT
//
// Довга сесія на імітації браслета: повторне використання, черга, збої й відновлення.

import XCTest
@testable import BandFaceKit

final class BandLinkTests: XCTestCase {
    let authKey = Array<UInt8>(0x00...0x0F)

    private func makeLink(_ band: MockBand, idle: Duration = .seconds(30)) -> BandLink {
        var options = BandLink.Configuration()
        options.commandsAfterAuth = [Command.build(2, 92)]
        options.idleTimeout = idle
        options.reusedTimeout = .milliseconds(150)
        options.freshTimeout = .milliseconds(400)
        options.afterAuthTimeout = .milliseconds(100)
        options.slowAfterAuthTimeout = .milliseconds(100)
        options.slowPause = .milliseconds(10)
        return BandLink(configuration: options) {
            var configuration = BandSession.Configuration()
            configuration.commandTimeout = .milliseconds(400)
            configuration.sessionOpenTimeout = .milliseconds(300)
            configuration.sessionCloseTimeout = .milliseconds(100)
            configuration.fileAckTimeout = .milliseconds(80)
            configuration.fileResendAttempts = 1
            let session = BandSession(transport: band, configuration: configuration)
            band.keep(session)
            return session
        }
    }

    private func makeBand() -> MockBand {
        let band = MockBand(authKey: authKey)
        band.faces = ["1", "2", "3"]
        band.activeFace = "1"
        return band
    }

    func testActionsShareOneSession() async throws {
        let band = makeBand(), link = makeLink(band)
        let first = try await link.faces(authKey: authKey)
        XCTAssertEqual(first.first(where: \.isActive)?.id, "1")
        let list = try await link.activate(id: "2", authKey: authKey)
        XCTAssertNil(list)
        XCTAssertEqual(band.activeFace, "2")
        let left = try await link.delete(id: "3", authKey: authKey)
        XCTAssertEqual(left.map(\.id), ["1", "2"])
        XCTAssertEqual(band.opens, 1)
        XCTAssertEqual(band.commandsReceived, ["1/26", "1/27", "2/92", "4/0", "4/1", "4/2", "4/0"])
    }

    func testForgottenSessionIsReopened() async throws {
        let band = makeBand(), link = makeLink(band)
        _ = try await link.faces(authKey: authKey)
        band.forgotSession = true
        _ = try await link.activate(id: "2", authKey: authKey)
        XCTAssertEqual(band.activeFace, "2")
        XCTAssertEqual(band.opens, 2)
    }

    func testDetailsShareSession() async throws {
        let band = makeBand(), link = makeLink(band)
        _ = try await link.faces(authKey: authKey)
        let details = try await link.details(authKey: authKey)
        XCTAssertEqual(details.info.battery, 52)
        XCTAssertEqual(details.apps?.map(\.id), ["com.test"])
        XCTAssertEqual(band.opens, 1)
    }

    func testSilentCommandAfterAuthDoesNotBlock() async throws {
        let band = makeBand(), link = makeLink(band)
        band.mute = ["2/92"]
        _ = try await link.activate(id: "3", authKey: authKey)
        XCTAssertEqual(band.activeFace, "3")
    }

    func testSilentActivationFailsAfterOneRetry() async throws {
        let band = makeBand(), link = makeLink(band)
        band.mute = ["4/1"]
        do { _ = try await link.activate(id: "2", authKey: authKey); XCTFail("no answer reported as success") }
        catch { XCTAssertEqual(error as? BandError, .timeout) }
        XCTAssertEqual(band.commandsReceived.filter { $0 == "4/1" }.count, 2)
        band.mute = []
        _ = try await link.activate(id: "2", authKey: authKey)
        XCTAssertEqual(band.activeFace, "2")
    }

    func testRefusedActivationReturnsRealList() async throws {
        let band = makeBand(), link = makeLink(band)
        let list = try await link.activate(id: "99", authKey: authKey)
        XCTAssertEqual(list?.first(where: \.isActive)?.id, "1")
        XCTAssertEqual(band.opens, 1)
    }

    func testQuickTapsSendOnlyTheLast() async throws {
        let band = makeBand(), link = makeLink(band)
        let key = authKey
        await withTaskGroup(of: Void.self) { group in
            for i in 0..<12 {
                let id = ["1", "2", "3"][i % 3]
                group.addTask { _ = try? await link.activate(id: id, authKey: key) }
            }
        }
        XCTAssertLessThan(band.commandsReceived.filter { $0 == "4/1" }.count, 12)
        XCTAssertEqual(band.opens, 1)
        _ = try await link.activate(id: "2", authKey: authKey)
        XCTAssertEqual(band.activeFace, "2")
    }

    func testIdleSessionIsClosed() async throws {
        let band = makeBand(), link = makeLink(band, idle: .milliseconds(60))
        _ = try await link.faces(authKey: authKey)
        XCTAssertEqual(band.closes, 0)
        try await Task.sleep(for: .milliseconds(400))
        XCTAssertEqual(band.closes, 1)
        _ = try await link.activate(id: "2", authKey: authKey)
        XCTAssertEqual(band.opens, 2)
    }

    func testOtherAppSessionIsNotClosed() async throws {
        let band = makeBand(), link = makeLink(band)
        _ = try await link.faces(authKey: authKey)
        await link.yieldToOtherApp()   // без дій: на браслеті вже чужа сесія, не закриваємо й не відповідаємо
        await link.close()
        XCTAssertEqual(band.closes, 0)
        let state = await band.session?.state
        XCTAssertTrue(state == nil || state == .closed)
        _ = try await link.activate(id: "2", authKey: authKey)
        XCTAssertEqual(band.opens, 2)
    }

    func testConnectionLostStartsClean() async throws {
        let band = makeBand(), link = makeLink(band)
        _ = try await link.faces(authKey: authKey)
        await band.session?.connectionLost()
        _ = try await link.faces(authKey: authKey)
        XCTAssertEqual(band.opens, 2)
    }

    func testWrongKeyIsNotRetried() async throws {
        let band = makeBand(), link = makeLink(band)
        do { _ = try await link.faces(authKey: [UInt8](repeating: 1, count: 16)); XCTFail("wrong key accepted") }
        catch { XCTAssertEqual(error as? BandError, .authKeyMismatch) }
        XCTAssertEqual(band.opens, 1)
        _ = try await link.faces(authKey: authKey)
    }

    private func face(_ size: Int) throws -> FaceFile {
        try FaceFile(bytes: FaceFileTests.makeFace() + (0..<size).map { UInt8(truncatingIfNeeded: $0) })
    }

    func testTwoInstallsInOneSession() async throws {
        let band = makeBand(), link = makeLink(band)
        for size in [9_000, 60_000] {
            let before = band.receivedParts.count, file = try face(size)
            try await link.install(file, authKey: authKey)
            let stream = band.receivedParts[before...].flatMap { $0.dropFirst(4) }
            XCTAssertEqual(stream, FileTransfer.stream(file: file.data, md5: file.md5))
        }
        XCTAssertEqual(band.opens, 1)
        XCTAssertEqual(band.commandsReceived.filter { $0 != "2/92" }, ["1/26", "1/27", "2/2", "2/1", "4/4", "22/0", "2/1", "2/2", "4/4", "22/0"])
    }

    func testInstallRetriesBeforeTransferOnly() async throws {
        let band = makeBand(), link = makeLink(band)
        _ = try await link.faces(authKey: authKey)
        band.forgotSession = true
        try await link.install(try face(9_000), authKey: authKey)
        XCTAssertEqual(band.opens, 2)

        // Обрив посеред передачі: файл сам удруге не надсилається, помилка чесна
        band.stallAfterParts = band.receivedParts.count + 1
        do { try await link.install(try face(60_000), authKey: authKey); XCTFail("broken transfer reported as success") }
        catch { XCTAssertEqual(error as? BandError, .timeout) }
        XCTAssertEqual(band.commandsReceived.filter { $0 == "22/0" }.count, 2)
    }

    func testStalledTransferIsSuccessWhenFaceIsActive() async throws {
        let band = makeBand(), link = makeLink(band)
        let file = try face(60_000)
        band.stallAfterParts = 2
        band.faces.append(file.id)
        band.activeFace = file.id   // браслет прийняв файл, а підтвердження загубилося
        try await link.install(file, authKey: authKey)
    }
}

extension MockBand {
    /// `session` у MockBand слабка; у довгій сесії її тримає BandLink
    func keep(_ s: BandSession) { session = s }
}
