// SPDX-License-Identifier: MIT
import XCTest
@testable import BandFaceKit

final class PreviewTestTests: XCTestCase {
    private let key = Array<UInt8>(0x00...0x0F)

    private func run(_ band: MockBand, _ images: [BandPreviewImage]) async throws -> (Bool, [String]) {
        let session = BandSession(transport: band)
        band.keep(session)
        try await session.open()
        try await session.authenticate(authKey: key)
        let log = Lines()
        let test = PreviewTest(session: session, report: { log.add($0) }, wait: .milliseconds(200), imageWait: .milliseconds(500))
        let shown = try await test.run(images)
        await session.close()
        return (shown, log.all)
    }

    func testImagesArriveWhole() async throws {
        let band = MockBand(authKey: key)
        band.previewLimit = 2048
        let images = [1, 5000, 20_001].map { BandPreviewImage(name: "t", ext: "jpg", data: Data((0..<$0).map { UInt8($0 % 251) })) }
        let (shown, log) = try await run(band, images)
        XCTAssertTrue(shown)
        XCTAssertEqual(band.previews, images.map(\.data))
        XCTAssertTrue(log.contains("preview: message size 2048"), "\(log)")
    }

    func testSilentAppStillGetsImages() async throws {
        let band = MockBand(authKey: key)
        band.previewLimit = 0
        let (shown, log) = try await run(band, [BandPreviewImage(name: "t", ext: "png", data: Data(count: 3000))])
        XCTAssertFalse(shown)
        XCTAssertEqual(band.commandsReceived.filter { $0 == "20/4" }.count, 3)
        XCTAssertTrue(log.contains { $0.contains("sending blindly") })
    }

    func testMissingAppIsReported() async throws {
        do { _ = try await run(MockBand(authKey: key), []); XCTFail("no error") }
        catch { XCTAssertTrue("\(error)".contains("not installed")) }
    }
}

private final class Lines: @unchecked Sendable {
    private let lock = NSLock()
    private var lines: [String] = []
    func add(_ s: String) { lock.withLock { lines.append(s) } }
    var all: [String] { lock.withLock { lines } }
}
