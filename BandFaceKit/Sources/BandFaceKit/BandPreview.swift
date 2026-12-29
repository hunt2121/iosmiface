// SPDX-License-Identifier: LicenseRef-BandFace
//
// Превʼю циферблата на екрані браслета через наш міні-застосунок (tools/preview_app, протокол — на початку index.js).
// Показ іде у спільній сесії BandLink як фонова дія: будь-яка дія користувача (встановлення, перемикання) перериває
// передачу картинки між повідомленнями, і тоді показ завершується помилкою `LinkError.superseded`.

import Foundation

public enum BandPreview {
    public static let appID = "com.bandface.preview"

    public enum Failure: Error, Sendable, Equatable {
        /// Застосунку на браслеті немає
        case notInstalled
        /// Застосунок не відкрився або не підтвердив показ
        case notShown
    }

    /// Найбільше перевірене повідомлення, байтів (Band 11, 23 грудня)
    static let messageSize = 4096
}

/// Один показ у відкритій сесії.
struct PreviewShow {
    let session: BandSession
    let app: RpkInfo
    let number: Int
    let isCurrent: @Sendable () async -> Bool
    var pingWait: Duration = .milliseconds(1200)
    var launchWait: Duration = .seconds(4)
    var imageWait: Duration = .seconds(6)

    /// `key` — ім'я, під яким картинка лишається на браслеті на наступні рази (nil — не зберігати)
    func run(_ jpeg: Data, key: String?, open: Bool) async throws {
        var alive = false
        if open {
            // разом із ключем питаємо, чи застосунок відкритий: на це він відповідає одразу, навіть коли ще готує картинку
            if let key { try await say("S\(number):\(key)") }
            try await say("P\(number):")
            var reply = await answer(timeout: pingWait)
            if let key, reply?.hasPrefix("p") == true { reply = try await saved(key, ask: false) }
            if reply?.hasPrefix("c") == true { return }
            alive = reply != nil
        }
        try await check()
        if !alive {
            try await launch()
            try await check()
            if let key {
                if try await saved(key, ask: true)?.hasPrefix("c") == true { return }
                try await check()
            }
        }
        for attempt in 0..<2 {
            let messages = Self.messages(jpeg, number: number, key: key).map { Command.messageToApp(app, $0) }
            guard try await session.sendCommandsInWindow(messages, window: 3, ackTimeout: .milliseconds(1500), isCurrent: isCurrent) else {
                throw BandLink.LinkError.superseded
            }
            let result = await answer(timeout: imageWait) { $0.hasPrefix("c") || $0.hasPrefix("e") }
            if result?.hasPrefix("c") == true { return }
            try await check()
            guard result != nil, attempt == 0 else { break }   // «e…» — картинка зіпсувалась у дорозі: ще раз
        }
        throw BandPreview.Failure.notShown
    }

    /// Чи є картинка на браслеті: «c…» — уже видно, «m…» — немає, «e…» — зіпсована. Застосунок відкритий, тож мовчання
    /// ще не означає, що картинки немає: питаємо знову, а не передаємо її вдруге. nil — так і не відповів
    private func saved(_ key: String, ask: Bool) async throws -> String? {
        for attempt in 0..<4 {
            if ask || attempt > 0 { try await say("S\(number):\(key)") }
            if let answer = await answer(timeout: pingWait, where: { "cme".contains($0.prefix(1)) }) { return answer }
            try await check()
        }
        return nil
    }

    private func check() async throws { if await !isCurrent() { throw BandLink.LinkError.superseded } }

    private func say(_ text: String) async throws { try await session.sendCommandWithoutReply(Command.messageToApp(app, text)) }

    /// Відкрити застосунок і дочекатися, поки він відповість
    private func launch() async throws {
        await session.clearAppEvents()
        try await session.sendCommandWithoutReply(Command.phoneAppStatus(app, 1))
        try await session.sendCommandWithoutReply(Command.launchApp(app, page: nil))
        let end = ContinuousClock.now + launchWait
        while ContinuousClock.now < end {
            if await next(timeout: .milliseconds(500)) != nil { return }
            try await check()
            try await session.sendCommandWithoutReply(Command.phoneAppStatus(app, 1))
            try await say("P0:")
        }
        throw BandPreview.Failure.notShown
    }

    /// Відповідь саме про цю картинку: «c<n>», «m<n>», «e<n>:…», «p<n>:…»
    private func answer(timeout: Duration, where matches: (String) -> Bool = { "cmep".contains($0.prefix(1)) }) async -> String? {
        let end = ContinuousClock.now + timeout
        while ContinuousClock.now < end {
            guard let text = await next(timeout: end - .now) else { return nil }
            let id = text.dropFirst().prefix { $0 != ":" }
            if matches(text), id == "\(number)" { return text }
        }
        return nil
    }

    /// Наступний текст застосунку; на запитання браслета про стан телефона відповідаємо «на звʼязку».
    /// Чекаємо короткими частками: показ скасували (закрили застосунок) — далі не чекаємо
    private func next(timeout: Duration) async -> String? {
        let end = ContinuousClock.now + timeout
        while ContinuousClock.now < end {
            guard let command = await session.nextAppEvent(timeout: min(end - .now, .milliseconds(200))) else {
                guard await session.state == .authenticated, await isCurrent() else { return nil }
                continue
            }
            if let text = command.textFromApp(app.id) { return text }
            if command.matches(20, 6) { try? await session.sendCommandWithoutReply(Command.phoneAppStatus(app, 1)) }
        }
        return nil
    }

    static func messages(_ jpeg: Data, number: Int, key: String?) -> [String] {
        let bytes = Array(jpeg), step = (BandPreview.messageSize - 16) / 4 * 3
        var head = "I\(number):jpg:\(bytes.count)"
        if let key { head += ":" + key }
        var all = [head]
        for start in stride(from: 0, to: bytes.count, by: step) {
            let part = Data(bytes[start..<min(start + step, bytes.count)])
            all.append("D\(start):" + part.base64EncodedString())
        }
        return all
    }
}

extension BandLink {
    /// Показує JPEG (розмір екрана браслета) на браслеті. Повертається, коли браслет підтвердив, що картинку видно.
    public func showPreview(_ jpeg: Data, key: String?, authKey: [UInt8]) async throws {
        try await perform(authKey: authKey, user: false) { session, _ in
            try await self.show(jpeg, key: key, session: session)
        }
    }

    private func show(_ jpeg: Data, key: String?, session: BandSession) async throws {
        let turn = previewTurn
        if previewApp == nil {
            previewApp = try await RpkOperations(session: session).list().first { $0.id == BandPreview.appID }
        }
        guard let app = previewApp else { throw BandPreview.Failure.notInstalled }
        previewNumber += 1
        var show = PreviewShow(session: session, app: app, number: previewNumber,
                               isCurrent: { [weak self] in await self?.previewTurn == turn })
        // мовчання зайнятого застосунку — не привід відкривати його вдруге: це довго, і від цього гасне екран
        if previewBusy { show.pingWait = show.pingWait * 4 }
        let wasOpen = previewOpen
        previewOpen = false
        previewShowing = true
        defer { previewShowing = false }
        do {
            try await show.run(jpeg, key: key, open: wasOpen)
            previewOpen = true
            previewBusy = false
        } catch LinkError.superseded {
            previewOpen = true   // застосунок відкрито, лише картинку не дослали
            previewBusy = true
            throw LinkError.superseded
        } catch BandPreview.Failure.notShown {
            previewOpen = true   // міг і відкритися: тоді його ще треба закрити
            throw BandPreview.Failure.notShown
        }
    }

    /// Прибрати превʼю з браслета негайно, не чекаючи, поки закінчиться поточна дія
    func hidePreviewNow() async {
        previewTurn += 1
        guard previewOpen || previewShowing, let app = previewApp, let session = await ready() else { return }
        previewOpen = false
        try? await session.sendCommandWithoutReply(Command.messageToApp(app, "X"))
    }

    /// Кинути картинку, що передається зараз (вибрали інший циферблат)
    public func cancelPreview() { previewTurn += 1 }

    /// Телефон ще показує циферблат. Нової сесії не відкриває: false — сесії вже немає, застосунок закриється сам.
    public func keepPreview(authKey: [UInt8]) async -> Bool { await tell("K") }

    /// Закрити застосунок на браслеті. Без сесії він закриється сам після тиші (SILENCE у tools/preview_app).
    public func closePreview(authKey: [UInt8]) async {
        await hidePreviewNow()
        _ = await tell("X")
        previewOpen = false
    }

    private func tell(_ text: String) async -> Bool {
        await acquire(user: false)
        defer { release() }
        guard previewOpen, let app = previewApp, let session = await ready() else { return false }
        do { try await session.sendCommandWithoutReply(Command.messageToApp(app, text)); return true }
        catch { return false }
    }
}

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
