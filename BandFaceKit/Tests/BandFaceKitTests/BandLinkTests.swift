// SPDX-License-Identifier: LicenseRef-BandFace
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
        options.transferPause = .milliseconds(20)
        options.transferBusyWait = .milliseconds(200)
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

    /// Дія з іншим ключем не розриває відкриту сесію, а нову відкриває з ключем, який браслет уже приймав
    func testOtherKeyUsesProvenSession() async throws {
        let band = makeBand(), link = makeLink(band), other = [UInt8](repeating: 1, count: 16)
        _ = try await link.faces(authKey: authKey)
        _ = try await link.activate(id: "2", authKey: other)
        XCTAssertEqual(band.activeFace, "2")
        XCTAssertEqual(band.opens, 1)
        await link.close()
        _ = try await link.activate(id: "3", authKey: other)
        XCTAssertEqual(band.activeFace, "3")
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

    func testSilentBandStopsAfterFiveResumes() async throws {
        let band = makeBand(), link = makeLink(band)
        _ = try await link.faces(authKey: authKey)
        band.forgotSession = true
        try await link.install(try face(9_000), authKey: authKey)
        XCTAssertEqual(band.opens, 2)

        // Браслет замовк посеред передачі: п'ять продовжень, потім чесна помилка
        band.stallAfterParts = band.receivedParts.count + 1
        do { try await link.install(try face(60_000), authKey: authKey); XCTFail("broken transfer reported as success") }
        catch { XCTAssertEqual(error as? BandError, .timeout) }
        XCTAssertEqual(band.commandsReceived.filter { $0 == "22/0" }.count, 1 + 6)
    }

    /// Запам'ятовує показане на екрані
    private final class Shown: @unchecked Sendable {
        private let lock = NSLock()
        private var list: [InstallPhase] = []
        var phases: [InstallPhase] { lock.withLock { list } }
        func add(_ p: InstallPhase) { lock.withLock { list.append(p) } }
        var progress: [(Int, Int)] { phases.compactMap { if case .uploading(let a, let b) = $0 { return (a, b) } else { return nil } } }
    }

    func testFiveAbortsAreResumedSilently() async throws {
        let band = makeBand(), link = makeLink(band), shown = Shown(), file = try face(400_000)
        band.resume = 0
        band.abortAfter = [14, 13, 15, 13, 14]
        try await link.install(file, authKey: authKey) { shown.add($0) }
        XCTAssertEqual(band.commandsReceived.filter { $0 == "22/0" }.count, 6)
        XCTAssertEqual(band.resume, file.data.count + 4)   // увесь файл і контрольна сума, без повторів
        XCTAssertEqual(shown.phases.filter { $0 == .requestingInstall }.count, 1)
        XCTAssertEqual(shown.phases.last, .done(alreadyInstalled: false))
        let p = shown.progress
        XCTAssertEqual(Set(p.map(\.1)).count, 1)
        XCTAssertTrue(zip(p, p.dropFirst()).allSatisfy { $0.0 < $1.0 }, "смуга пішла назад")
        XCTAssertEqual(p.last?.0, p.last?.1)
    }

    func testSixthAbortIsShown() async throws {
        let band = makeBand(), link = makeLink(band)
        band.resume = 0
        band.abortAfter = Array(repeating: 13, count: 6)
        do { try await link.install(try face(600_000), authKey: authKey); XCTFail("broken transfer reported as success") }
        catch { XCTAssertEqual(error as? BandError, .installAborted(status: 1)) }
        XCTAssertEqual(band.commandsReceived.filter { $0 == "22/0" }.count, 6)
    }

    func testBusyBandIsWaitedFor() async throws {
        let band = makeBand(), link = makeLink(band)
        band.resume = 0
        band.abortAfter = [13]
        try await link.install(try face(200_000), authKey: authKey, canResume: { band.busy = 1; return true })
        XCTAssertEqual(band.opens, 2)
        XCTAssertEqual(band.commandsReceived.filter { $0 == "22/0" }.count, 3)
        // Відмова без обриву (перша спроба) лишається помилкою одразу
        band.busy = 1
        do { try await link.install(try face(30_000), authKey: authKey); XCTFail("refused upload reported as success") }
        catch { XCTAssertEqual(error as? BandError, .uploadRejected(status: 1)) }
    }

    func testDisconnectByUserStopsResuming() async throws {
        let band = makeBand(), link = makeLink(band)
        band.abortAfter = [13]
        do { try await link.install(try face(200_000), authKey: authKey, canResume: { false }); XCTFail("resumed after disconnect") }
        catch { XCTAssertEqual(error as? BandError, .installAborted(status: 1)) }
        XCTAssertEqual(band.commandsReceived.filter { $0 == "22/0" }.count, 1)
    }

    func testCancelStopsResuming() async throws {
        let band = makeBand(), link = makeLink(band), key = authKey, file = try face(200_000)
        band.abortAfter = [13, 13, 13]
        let task = Task { try await link.install(file, authKey: key, canResume: { withUnsafeCurrentTask { $0?.cancel() }; return true }) }
        do { try await task.value; XCTFail("cancelled install reported as success") } catch {}
        XCTAssertLessThanOrEqual(band.commandsReceived.filter { $0 == "22/0" }.count, 2)
    }

    func testStalledTransferIsSuccessWhenFaceIsActive() async throws {
        let band = makeBand(), link = makeLink(band)
        let file = try face(60_000)
        band.stallAfterParts = 2
        band.faces.append(file.id)
        band.activeFace = file.id   // браслет прийняв файл, а підтвердження загубилося
        try await link.install(file, authKey: authKey)
    }

    // MARK: Превʼю на браслеті

    private func makePreviewBand() -> MockBand {
        let band = makeBand()
        band.previewLimit = BandPreview.messageSize
        band.previewNeedsLaunch = true
        return band
    }

    func testPreviewIsSentOnceAndThenShownFromBand() async throws {
        let band = makePreviewBand(), link = makeLink(band)
        let a = Data((0..<14_000).map { UInt8($0 % 251) }), b = Data((0..<9000).map { UInt8($0 % 13) })
        try await link.showPreview(a, key: "aa", authKey: authKey)
        try await link.showPreview(b, key: "bb", authKey: authKey)
        try await link.showPreview(a, key: "aa", authKey: authKey)
        XCTAssertEqual(band.previews, [a, b])
        XCTAssertEqual(band.commandsReceived.filter { $0 == "20/4" }.count, 1)
        XCTAssertEqual(band.commandsReceived.filter { $0 == "20/0" }.count, 1)
        try await link.showPreview(b, key: nil, authKey: authKey)   // редактор: без ключа — завжди передається
        XCTAssertEqual(band.previews.count, 3)
    }

    func testPreviewReopensAppClosedOnBand() async throws {
        let band = makePreviewBand(), link = makeLink(band)
        try await link.showPreview(Data(count: 100), key: "aa", authKey: authKey)
        band.previewRunning = false
        try await link.showPreview(Data(count: 200), key: "bb", authKey: authKey)
        XCTAssertEqual(band.previews.count, 2)
        XCTAssertEqual(band.commandsReceived.filter { $0 == "20/4" }.count, 2)
    }

    func testPreviewKeepAndClose() async throws {
        let band = makePreviewBand(), link = makeLink(band)
        let before = await link.keepPreview(authKey: authKey)
        XCTAssertFalse(before)
        XCTAssertTrue(band.commandsReceived.isEmpty)   // заради «ще тут» нову сесію не відкриваємо
        try await link.showPreview(Data(count: 100), key: nil, authKey: authKey)
        let kept = await link.keepPreview(authKey: authKey)
        XCTAssertTrue(kept)
        await link.closePreview(authKey: authKey)
        let after = await link.keepPreview(authKey: authKey)
        XCTAssertFalse(after)
        try await Task.sleep(for: .milliseconds(50))
        XCTAssertEqual(band.previewWords, ["K", "X"])
    }

    func testPreviewWithoutAppKeepsSession() async throws {
        let band = makeBand(), link = makeLink(band)
        do { try await link.showPreview(Data(count: 100), key: nil, authKey: authKey); XCTFail("no error") }
        catch { XCTAssertEqual(error as? BandPreview.Failure, .notInstalled) }
        let keys = band.commandsReceived.filter { $0 == "1/26" }.count
        _ = try await link.faces(authKey: authKey)
        XCTAssertEqual(band.commandsReceived.filter { $0 == "1/26" }.count, keys)
    }

    func testPreviewStopsWhenAnotherIsChosen() async throws {
        let band = makePreviewBand()
        let session = BandSession(transport: band)
        band.keep(session)
        try await session.open()
        try await session.authenticate(authKey: authKey)
        let app = try await RpkOperations(session: session).list().first { $0.id == BandPreview.appID }!
        let counter = Counter()
        let show = PreviewShow(session: session, app: app, number: 1, isCurrent: { await counter.next() < 6 })
        do { try await show.run(Data(count: 60_000), key: nil, open: false); XCTFail("no error") }
        catch { XCTAssertEqual(error as? BandLink.LinkError, .superseded) }
        XCTAssertTrue(band.previews.isEmpty)
        // наступна картинка після кинутої доходить цілою
        try await PreviewShow(session: session, app: app, number: 2, isCurrent: { true }).run(Data(count: 7000), key: nil, open: true)
        XCTAssertEqual(band.previews, [Data(count: 7000)])
        await session.close()
    }
}

private actor Counter {
    private var n = 0
    func next() -> Int { n += 1; return n }
}

extension MockBand {
    /// `session` у MockBand слабка; у довгій сесії її тримає BandLink
    func keep(_ s: BandSession) { session = s }
}
