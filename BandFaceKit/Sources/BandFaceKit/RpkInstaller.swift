// SPDX-License-Identifier: MIT
import Foundation

extension Command {
    public static func rpkListRequest() -> [UInt8] { build(20, 0) }
    public static func rpkInstallRequest(id: String, versionCode: UInt32, size: Int) -> [UInt8] {
        build(20, 1) { w in w.message(22) { r in r.message(2) {
            $0.string(1, id); $0.varint(2, UInt64(versionCode)); $0.varint(3, UInt64(size))
        } } }
    }
    public static func rpkDeleteRequest(id: String, sha: [UInt8]) -> [UInt8] {
        build(20, 3) { w in w.message(22) { r in r.message(5) {
            $0.string(1, id); $0.bytes(2, sha)
        } } }
    }
}

extension ProtoMessage {
    /// Текстовий дамп для діагностики: номери полів, числа, рядки; байти — hex (до `limit`), вкладені повідомлення розбираються
    public func dump(depth: Int = 0, limit: Int = 48) -> String {
        let pad = String(repeating: "  ", count: depth)
        return fields.map { f -> String in
            switch f.value {
            case .varint(let v): return "\(pad)\(f.number): \(v)"
            case .fixed32(let v): return "\(pad)\(f.number): f32 \(v)"
            case .fixed64(let v): return "\(pad)\(f.number): f64 \(v)"
            case .lengthDelimited(let b):
                if depth < 4, !b.isEmpty, let m = try? ProtoMessage(b), !m.fields.isEmpty,
                   b.count > 4, !b.allSatisfy({ $0 >= 0x20 && $0 < 0x7F }) {
                    return "\(pad)\(f.number): {\(b.count) Б}\n" + m.dump(depth: depth + 1, limit: limit)
                }
                if !b.isEmpty, b.allSatisfy({ $0 >= 0x20 && $0 < 0x7F }) { return "\(pad)\(f.number): \"\(String(decoding: b, as: UTF8.self))\"" }
                let hex = b.prefix(limit).map { String(format: "%02X", $0) }.joined()
                return "\(pad)\(f.number): \(b.count) Б \(hex)\(b.count > limit ? "…" : "")"
            }
        }.joined(separator: "\n")
    }
}

public struct RpkInfo: Identifiable, Sendable, Equatable {
    public let id: String
    public let name: String
    /// Opaque bytes returned by the device, required verbatim for deletion.
    public let sha: [UInt8]
    /// Версія з запису браслета (поле 3, імовірно versionCode); nil — браслет не віддав
    public let versionCode: UInt32?

    init(id: String, name: String, sha: [UInt8], versionCode: UInt32? = nil) {
        self.id = id; self.name = name; self.sha = sha; self.versionCode = versionCode
    }

    static func list(from command: Command) throws -> [RpkInfo] {
        try checkStatus(command)
        guard command.matches(20, 0), let list = command.root.message(at: [22, 1]) else {
            throw RpkError.badResponse("no RPK list")
        }
        return try list.all(1).map { value in
            guard case .lengthDelimited(let bytes) = value,
                  let message = try? ProtoMessage(bytes), let id = message.string(1), !id.isEmpty else {
                throw RpkError.badResponse("bad RPK list entry")
            }
            return RpkInfo(id: id, name: message.string(5) ?? id, sha: message.bytes(2) ?? [],
                           versionCode: message.varint(3).map { UInt32(truncatingIfNeeded: $0) })
        }
    }
}

private func checkStatus(_ command: Command) throws {
    if let status = command.status, status != 0 {
        throw RpkError.rejected(Int(Int32(truncatingIfNeeded: status)))
    }
}

protocol RpkCommandSession: Sendable {
    func command(_ body: [UInt8], timeout: Duration?) async throws -> Command
    func sendCommandWithoutReply(_ body: [UInt8]) async throws
    func sendFileParts(_ parts: [[UInt8]], progress: (@Sendable (Int, Int) -> Void)?) async throws
    /// Результат встановлення, який браслет надіслав сам (nil — ще не надсилав)
    func rpkInstallResult() async -> Int?
}
extension RpkCommandSession { func rpkInstallResult() async -> Int? { nil } }
extension BandSession: RpkCommandSession {}

/// Operations on an already authenticated session, isolated for protocol tests.
struct RpkOperations {
    let session: any RpkCommandSession
    var verificationAttempts = 12
    var verificationDelay: Duration = .milliseconds(500)

    func list() async throws -> [RpkInfo] {
        try RpkInfo.list(from: await session.command(Command.rpkListRequest(), timeout: .seconds(5)))
    }

    /// Лише читання: запити 20/21 і 20/7 (за описом протоколу — стан застосунків), відповіді в журнал.
    /// Мета — побачити, чи віддає браслет значки встановлених застосунків. Помилки не впливають на список.
    func probeIcons(_ log: @Sendable (String) -> Void) async {
        for subtype in [UInt64(21), 7] {
            do {
                let reply = try await session.command(Command.build(20, subtype), timeout: .seconds(4))
                log("20/\(subtype): тип \(reply.type)/\(reply.subtype), статус \(reply.status.map(String.init) ?? "—")\n" + reply.root.dump())
            } catch { log("20/\(subtype): \(error)") }
        }
    }

    /// `update`: оновлення поверх встановленого (без видалення). Дозволене лише коли браслет віддав версію
    /// й у файлі вона новіша; інакше — як і раніше, `alreadyInstalled`.
    func install(_ file: RpkFile, update: Bool = false, progress: (@Sendable (Int, Int) -> Void)?) async throws -> [RpkInfo] {
        // A pre-existing ID cannot prove a successful install: без `update` потрібне явне видалення.
        // Список читається «по можливості»: якщо його формат інший, ніж очікуємо, встановлення все одно йде далі
        if let current = try? await list(), let existing = current.first(where: { $0.id == file.id }) {
            guard update, let version = existing.versionCode, file.versionCode > version else {
                throw RpkError.alreadyInstalled(file.id)
            }
        }
        let start = try await session.command(Command.rpkInstallRequest(id: file.id, versionCode: file.versionCode, size: file.size), timeout: nil)
        try checkStatus(start)
        // Статус підготовки (за описом: поле 3 у відповіді) читаємо м'яко: немає поля — не відмова
        if let status = start.root.varint(at: [22, 3, 1]), status != 0 {
            throw RpkError.rejected(Int(Int32(truncatingIfNeeded: status)))
        }
        let md5 = file.md5
        let upload = try await session.command(Command.uploadRequest(type: 0x40, md5: md5, size: file.size), timeout: nil)
        try checkStatus(upload)
        guard let ack = upload.root.message(at: [24, 2]), let errno = ack.varint(2), errno == 0 else {
            throw RpkError.transferDenied
        }
        if let echoed = ack.bytes(1), echoed != md5 { throw RpkError.badResponse("MD5 mismatch") }
        let resume = ack.varint(4) ?? 0, chunk = ack.varint(5) ?? 2048
        guard resume <= UInt64(file.size), chunk > 4, chunk <= 64000 else {
            throw RpkError.badResponse("bad transfer parameters")
        }
        let remaining = file.size - Int(resume) + 26, payloadSize = Int(chunk) - 4
        guard (remaining + payloadSize - 1) / payloadSize <= 65535 else {
            throw RpkError.tooManyParts
        }
        let parts = FileTransfer.parts(file: file.data, md5: md5, resumePosition: Int(resume), chunkSize: Int(chunk), type: 0x40)
        try await session.sendFileParts(parts, progress: progress)
        // Браслет розпаковує й реєструє застосунок: даємо йому кілька секунд, не засипаємо запитами
        try await Task.sleep(for: .seconds(3))
        // 20/2 notification alone is not proof. Query the device until the newly
        // installed package appears. This also tolerates a lost notification.
        // Для оновлення id уже в списку: дочікуємось саме нової версії
        return try await verify(id: file.id, present: true, version: update ? file.versionCode : nil, attempts: 20, delay: .seconds(3))
    }

    func delete(_ selected: RpkInfo) async throws -> [RpkInfo] {
        let current = try await list()
        guard let app = current.first(where: { $0.id == selected.id }) else { return current }
        guard !app.sha.isEmpty else { throw RpkError.missingSha }
        // The device does not reply to 20/3. Use the freshest SHA, then verify list.
        try await session.sendCommandWithoutReply(Command.rpkDeleteRequest(id: app.id, sha: app.sha))
        return try await verify(id: app.id, present: false)
    }

    private func verify(id: String, present: Bool, version: UInt32? = nil, attempts: Int? = nil, delay: Duration? = nil) async throws -> [RpkInfo] {
        let total = attempts ?? verificationAttempts, pause = delay ?? verificationDelay
        var failures = 0
        for attempt in 0..<total {
            try Task.checkCancellation()
            if attempt > 0 { try await Task.sleep(for: pause) }
            if present, let result = await session.rpkInstallResult(), result != 0 { throw RpkError.installFailed(result) }
            do {
                let apps = try await list()
                failures = 0
                if apps.contains(where: { $0.id == id && (version == nil || $0.versionCode == version) }) == present { return apps }
            } catch {
                // Зв'язок обірвався (браслет може перезапускати службу під час встановлення) — вище перевірять після перепідключення
                if let band = error as? BandError, case .disconnected = band { throw error }
                failures += 1
                if failures >= 3 { throw error }
            }
        }
        throw present ? RpkError.installUnconfirmed : RpkError.deleteUnconfirmed
    }
}

public struct RpkInstaller: Sendable {
    public var phoneInfo: [UInt8]?
    public var commandsAfterAuth: [[UInt8]] = []
    /// Діагностика: якщо задано, після читання списку надсилаються читальні запити про стан застосунків, відповіді йдуть сюди
    public var probeLog: (@Sendable (String) -> Void)?
    public init() {}

    private func run<T>(authKey: [UInt8], session: BandSession,
                        operation: (RpkOperations) async throws -> T) async throws -> T {
        do {
            try await session.open()
            try await session.authenticate(authKey: authKey, phoneInfo: phoneInfo)
            for command in commandsAfterAuth { _ = try? await session.command(command, timeout: .seconds(3)) }
            try await Task.sleep(for: .milliseconds(500))
            let result = try await operation(RpkOperations(session: session))
            await session.close()
            return result
        } catch { await session.close(); throw error }
    }

    public func list(authKey: [UInt8], session: BandSession) async throws -> [RpkInfo] {
        let probe = probeLog
        return try await run(authKey: authKey, session: session) { (ops: RpkOperations) async throws -> [RpkInfo] in
            let apps = try await ops.list()
            if let probe { await ops.probeIcons(probe) }
            return apps
        }
    }
    public func install(_ file: RpkFile, update: Bool = false, authKey: [UInt8], session: BandSession,
                        progress: (@Sendable (Int, Int) -> Void)? = nil) async throws -> [RpkInfo] {
        try await run(authKey: authKey, session: session) { try await $0.install(file, update: update, progress: progress) }
    }
    public func delete(_ app: RpkInfo, authKey: [UInt8], session: BandSession) async throws -> [RpkInfo] {
        try await run(authKey: authKey, session: session) { try await $0.delete(app) }
    }
}
