// SPDX-License-Identifier: MIT
//
// Тест «превʼю на браслеті»: відкрити наш міні-застосунок (tools/preview_app), дізнатися розмір повідомлення,
// який приймає браслет, і надіслати кілька картинок із заміром часу. Команди 20/4, 20/7, 20/8 раніше не
// пробували, тому невідомі значення перебираються, а все отримане йде у звіт.
// Прибрати тест: видалити цей файл, його тест і розділ «Повідомлення застосунків» у BandSession.swift.

import Foundation

extension Command {
    private static func app(_ w: inout ProtoWriter, _ app: RpkInfo) {
        w.message(1) { $0.string(1, app.id); $0.bytes(2, app.sha) }
    }
    static func launchApp(_ app: RpkInfo, page: String?) -> [UInt8] {
        build(20, 4) { w in w.message(22) { r in r.message(6) { m in
            Self.app(&m, app)
            if let page { m.string(2, page) }
        } } }
    }
    static func phoneAppStatus(_ app: RpkInfo, _ status: UInt64) -> [UInt8] {
        build(20, 7) { w in w.message(22) { r in r.message(8) { m in Self.app(&m, app); m.varint(2, status) } } }
    }
    static func messageToApp(_ app: RpkInfo, _ text: String) -> [UInt8] {
        build(20, 8) { w in w.message(22) { r in r.message(9) { m in Self.app(&m, app); m.bytes(2, Array(text.utf8)) } } }
    }
    /// Текст від застосунку на браслеті (20/9). Номер вкладеного поля невідомий, тому шукаємо за нашим id.
    func textFromApp(_ id: String) -> String? {
        guard matches(20, 9), let box = root.message(22) else { return nil }
        for field in box.fields {
            guard let message = box.message(field.number), message.string(at: [1, 1]) == id,
                  let bytes = message.bytes(2) else { continue }
            let json = try? JSONSerialization.jsonObject(with: Data(bytes)) as? [String: Any]
            return json?["t"] as? String ?? String(bytes: bytes, encoding: .utf8)
        }
        return nil
    }
}

public struct BandPreviewImage: Sendable {
    public let name: String
    /// «jpg» або «png»
    public let ext: String
    public let data: Data
    public init(name: String, ext: String, data: Data) { self.name = name; self.ext = ext; self.data = data }
}

struct PreviewTest {
    static let appID = "com.bandface.preview"
    let session: BandSession
    let report: @Sendable (String) -> Void
    var wait: Duration = .seconds(3)
    var imageWait: Duration = .seconds(10)

    /// true — браслет підтвердив показ хоча б однієї картинки
    func run(_ images: [BandPreviewImage]) async throws -> Bool {
        guard let app = try await RpkOperations(session: session).list().first(where: { $0.id == Self.appID }) else {
            throw RpkError.badResponse("\(Self.appID) is not installed")
        }
        await session.clearAppEvents()
        let replies = try await launch(app)
        let size = replies ? try await messageSize(app) : 1024
        report("preview: message size \(size)\(replies ? "" : " (no replies, sending blindly)")")
        var shown = false
        for (index, image) in images.enumerated() {
            if try await send(image, number: index + 1, app: app, messageSize: size, replies: replies) { shown = true }
        }
        return shown
    }

    private func launch(_ app: RpkInfo) async throws -> Bool {
        let attempts: [(page: String?, status: UInt64)] = [(nil, 1), ("/pages/index", 1), (nil, 2)]
        for (page, status) in attempts {
            let start = ContinuousClock.now
            try await session.sendCommandWithoutReply(Command.phoneAppStatus(app, status))
            try await session.sendCommandWithoutReply(Command.launchApp(app, page: page))
            try await Task.sleep(for: .milliseconds(400))
            try await session.sendCommandWithoutReply(Command.phoneAppStatus(app, status))
            try await session.sendCommandWithoutReply(Command.messageToApp(app, "P0:"))
            let text = await next(app, timeout: wait) { _ in true }
            report("preview: launch page=\(page ?? "-") status=\(status) → \(text ?? "no reply"), \(Self.ms(start)) ms")
            if text != nil { return true }
        }
        return false
    }

    /// Найбільше повідомлення, що дійшло цілим. Зупиняємось на першому, яке не дійшло.
    private func messageSize(_ app: RpkInfo) async throws -> Int {
        var best = 256
        for size in [512, 1024, 2048, 4096] {
            let head = "P\(size):"
            let start = ContinuousClock.now
            try await session.sendCommandWithoutReply(Command.messageToApp(app, head + String(repeating: "x", count: size - head.count)))
            let reply = await next(app, timeout: wait) { $0.hasPrefix("p\(size):") }
            report("preview: \(size) bytes → \(reply ?? "no reply"), \(Self.ms(start)) ms")
            guard reply == "p\(size):\(size)" else { break }
            best = size
        }
        return best
    }

    static func messages(_ image: BandPreviewImage, number: Int, size: Int) -> [String] {
        let bytes = Array(image.data), step = max((size - 16) / 4 * 3, 3)
        return ["I\(number):\(image.ext):\(bytes.count)"] + stride(from: 0, to: bytes.count, by: step).map {
            "D\($0):" + Data(bytes[$0..<min($0 + step, bytes.count)]).base64EncodedString()
        }
    }

    private func send(_ image: BandPreviewImage, number: Int, app: RpkInfo, messageSize: Int, replies: Bool) async throws -> Bool {
        let bodies = Self.messages(image, number: number, size: messageSize).map { Command.messageToApp(app, $0) }
        let start = ContinuousClock.now
        try await session.sendCommandsInWindow(bodies)
        let sent = Self.ms(start)
        guard replies else {
            report("preview: \(image.name) \(image.ext) \(image.data.count) bytes sent in \(sent) ms")
            try await Task.sleep(for: wait)
            return false
        }
        var details = "", shown = false
        while let text = await next(app, timeout: imageWait, where: { "dwce".contains($0.prefix(1)) }) {
            guard text.dropFirst().hasPrefix("\(number)") else { continue }
            details += " \(text)"
            if text.hasPrefix("c") { shown = true }
            if text.hasPrefix("c") || text.hasPrefix("e") { break }
        }
        report("preview: \(image.name) \(image.ext) \(image.data.count) bytes, sent \(sent) ms, "
               + "\(shown ? "shown" : "NOT shown") \(Self.ms(start)) ms;\(details)")
        if shown { try await Task.sleep(for: .seconds(1)) }   // щоб кожну картинку було видно
        return shown
    }

    /// Наступний текст застосунку, що підходить. На запитання браслета про стан телефона відповідаємо «на звʼязку».
    private func next(_ app: RpkInfo, timeout: Duration, where matches: (String) -> Bool) async -> String? {
        let end = ContinuousClock.now + timeout
        while ContinuousClock.now < end {
            guard let command = await session.nextAppEvent(timeout: end - .now) else { return nil }
            if let text = command.textFromApp(app.id) {
                if matches(text) { return text }
            } else {
                report("preview: band sent \(command.name)")
                if command.subtype != 7 { try? await session.sendCommandWithoutReply(Command.phoneAppStatus(app, 1)) }
            }
        }
        return nil
    }

    private static func ms(_ start: ContinuousClock.Instant) -> Int {
        let d = (ContinuousClock.now - start).components
        return Int(d.seconds) * 1000 + Int(d.attoseconds / 1_000_000_000_000_000)
    }
}

extension BandLink {
    /// Тест превʼю на браслеті. Без повторів у новій сесії: повтор зіпсував би заміри.
    public func previewTest(_ images: [BandPreviewImage], authKey: [UInt8],
                            report: @escaping @Sendable (String) -> Void) async throws -> Bool {
        _ = try await rpkList(authKey: authKey)   // відкрита й жива сесія
        return try await perform(authKey: authKey, user: true, retry: { false }) { session, _ in
            try await PreviewTest(session: session, report: report).run(images)
        }
    }
}
