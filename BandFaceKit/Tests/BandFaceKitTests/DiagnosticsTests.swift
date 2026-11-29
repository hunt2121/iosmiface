import XCTest
@testable import BandFaceKit

final class DiagnosticsTests: XCTestCase {
    func testOpenResponseInfo() {
        let control = SessionControl(code: .openResponse, parameters: [
            (SessionControl.ParameterKey.version.rawValue, [3, 0, 65]),
            (SessionControl.ParameterKey.maxFrameSize.rawValue, [0x00, 0xFC]),
            (SessionControl.ParameterKey.window.rawValue, [0x20, 0x00]),
            (SessionControl.ParameterKey.timeoutMs.rawValue, [0x10, 0x27]),
        ])
        let info = OpenResponseInfo(control)
        XCTAssertEqual(info.version, "3.0.65")
        XCTAssertEqual(info.maxFrameSize, 0xFC00)
        XCTAssertEqual(info.window, 32)
        XCTAssertEqual(info.timeoutMs, 10_000)
        XCTAssertEqual(info.description, "version 3.0.65, maxFrameSize 64512, window 32, timeoutMs 10000")
    }

    func testOpenResponseWithMissingParameters() {
        let info = OpenResponseInfo(SessionControl(code: .openResponse))
        XCTAssertNil(info.version)
        XCTAssertEqual(info.description, "version ?, maxFrameSize ?, window ?, timeoutMs ?")
    }

    func testTransferStats() {
        let stats = FileTransferStats(parts: 100, bytes: 400 * 1024, chunkSize: 4096, durationMs: 2000, resends: 1,
                                      ackIntervalsMs: [10, 30, 20])
        XCTAssertEqual(stats.kbPerSecond, 200, accuracy: 0.001)
        XCTAssertEqual(stats.partsPerSecond, 50, accuracy: 0.001)
        XCTAssertTrue(stats.description.contains("ack interval ms min/avg/max 10/20/30"))
        XCTAssertTrue(stats.description.contains("resends 1"))
    }

    func testSummaryLine() {
        let stats = FileTransferStats(parts: 10, bytes: 100 * 1024, chunkSize: 4096, durationMs: 1000, resends: 0, ackIntervalsMs: [])
        let timings = InstallTimings(
            phases: [("open", 120), ("auth", 800), ("22/0", 50), ("transfer", 1000), ("close", 30)],
            totalMs: 2300, transfer: stats)
        XCTAssertEqual(timings.summaryLine, "open 120 мс, auth 800 мс, upload 1050 мс (100 КБ/с), total 2300 мс")
        XCTAssertTrue(timings.detailLine.hasPrefix("timing: open 120 мс, auth 800 мс"))
        // без передачі файлу (циферблат уже є) — без швидкості
        let none = InstallTimings(phases: [("open", 1), ("auth", 2)], totalMs: 5, transfer: nil)
        XCTAssertEqual(none.summaryLine, "open 1 мс, auth 2 мс, upload 0 мс, total 5 мс")
    }

    func testLowLatencyCommand() throws {
        let command = try Command(body: Command.lowLatency(value: 2))
        XCTAssertEqual(command.name, "2/67")
        XCTAssertEqual(command.root.varint(at: [4, 1]), 2)
    }

    func testPhaseLogMeasuresEvenOnError() async {
        let log = PhaseLog()
        struct Boom: Error {}
        _ = try? await log.measure("x") { () async throws -> Int in throw Boom() }
        XCTAssertEqual(log.phases.map(\.name), ["x"])
    }
}
