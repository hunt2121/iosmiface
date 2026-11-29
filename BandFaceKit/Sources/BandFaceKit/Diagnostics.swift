// SPDX-License-Identifier: MIT
//
// Діагностика сесії й встановлення: відповідь на відкриття, таймінги етапів, статистика передачі файлу.
// Лише журнал, поведінку протоколу не змінює.

import Foundation

extension Duration {
    /// Тривалість у мілісекундах.
    var milliseconds: Int { Int(components.seconds) * 1000 + Int(components.attoseconds / 1_000_000_000_000_000) }
}

/// Параметри, які браслет повернув у відповідь на відкриття сесії (TLV: версія, макс. кадр, вікно, тайм-аут).
public struct OpenResponseInfo: Sendable, Equatable, CustomStringConvertible {
    public var version: String?
    public var maxFrameSize: Int?
    public var window: Int?
    public var timeoutMs: Int?

    public init(_ control: SessionControl) {
        func value(_ key: SessionControl.ParameterKey) -> [UInt8]? {
            control.parameters.first { $0.key == key.rawValue }?.value
        }
        func number(_ key: SessionControl.ParameterKey) -> Int? {
            value(key).flatMap { $0.count >= 2 ? Int($0.le16(at: 0)) : nil }
        }
        version = value(.version).map { $0.map { String($0) }.joined(separator: ".") }
        maxFrameSize = number(.maxFrameSize)
        window = number(.window)
        timeoutMs = number(.timeoutMs)
    }

    public var description: String {
        "version \(version ?? "?"), maxFrameSize \(maxFrameSize.map(String.init) ?? "?"), "
            + "window \(window.map(String.init) ?? "?"), timeoutMs \(timeoutMs.map(String.init) ?? "?")"
    }
}

/// Статистика передачі файлу каналом 2.
public struct FileTransferStats: Sendable, Equatable, CustomStringConvertible {
    public var parts: Int
    public var bytes: Int
    /// Розмір частини з 4-байтовим заголовком (як у 22/0)
    public var chunkSize: Int
    public var durationMs: Int
    /// Скільки разів довелося надсилати непідтверджені частини повторно
    public var resends: Int
    /// Інтервали між підтвердженнями браслета, мс
    public var ackIntervalsMs: [Int]

    public init(parts: Int, bytes: Int, chunkSize: Int, durationMs: Int, resends: Int, ackIntervalsMs: [Int]) {
        self.parts = parts
        self.bytes = bytes
        self.chunkSize = chunkSize
        self.durationMs = durationMs
        self.resends = resends
        self.ackIntervalsMs = ackIntervalsMs
    }

    public var kbPerSecond: Double { durationMs > 0 ? Double(bytes) / 1024 / (Double(durationMs) / 1000) : 0 }
    public var partsPerSecond: Double { durationMs > 0 ? Double(parts) / (Double(durationMs) / 1000) : 0 }

    public var description: String {
        let acks = ackIntervalsMs
        let range = acks.isEmpty ? "-" : "\(acks.min()!)/\(acks.reduce(0, +) / acks.count)/\(acks.max()!)"
        return "file: \(parts) parts, \(bytes) B, chunk \(chunkSize), \(durationMs) ms, "
            + String(format: "%.1f parts/s, %.1f KB/s", partsPerSecond, kbPerSecond)
            + ", ack interval ms min/avg/max \(range) (\(acks.count) acks), resends \(resends)"
    }
}

/// Таймінги етапів сценарію.
public struct InstallTimings: Sendable {
    public var phases: [(name: String, ms: Int)]
    public var totalMs: Int
    public var transfer: FileTransferStats?

    public init(phases: [(name: String, ms: Int)], totalMs: Int, transfer: FileTransferStats?) {
        self.phases = phases
        self.totalMs = totalMs
        self.transfer = transfer
    }

    public func ms(_ name: String) -> Int? { phases.first { $0.name == name }?.ms }

    /// «open X мс, auth Y мс, upload Z мс (N КБ/с), total T мс»
    public var summaryLine: String {
        let upload = (ms("22/0") ?? 0) + (ms("transfer") ?? 0)
        var line = "open \(ms("open") ?? 0) мс, auth \(ms("auth") ?? 0) мс, upload \(upload) мс"
        if let transfer { line += " (\(Int(transfer.kbPerSecond.rounded())) КБ/с)" }
        return line + ", total \(totalMs) мс"
    }

    /// Усі етапи окремо.
    public var detailLine: String {
        "timing: " + phases.map { "\($0.name) \($0.ms) мс" }.joined(separator: ", ") + ", total \(totalMs) мс"
    }
}

/// Накопичує таймінги етапів (використовується послідовно в одному сценарії).
final class PhaseLog: @unchecked Sendable {
    private(set) var phases: [(name: String, ms: Int)] = []
    var transfer: FileTransferStats?
    let began = ContinuousClock.now

    func measure<T>(_ name: String, _ body: () async throws -> T) async rethrows -> T {
        let start = ContinuousClock.now
        defer { phases.append((name: name, ms: (ContinuousClock.now - start).milliseconds)) }
        return try await body()
    }

    func add(_ name: String, since start: ContinuousClock.Instant) {
        phases.append((name: name, ms: (ContinuousClock.now - start).milliseconds))
    }

    func finish() -> InstallTimings {
        InstallTimings(phases: phases, totalMs: (ContinuousClock.now - began).milliseconds, transfer: transfer)
    }
}
