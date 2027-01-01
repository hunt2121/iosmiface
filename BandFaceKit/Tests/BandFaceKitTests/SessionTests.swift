// SPDX-License-Identifier: LicenseRef-BandFace
//
// Наскрізний тест сесії з імітацією браслета. Імітація поводиться як Band 10:
// надсилає не більше 6 непідтверджених кадрів і чекає сукупного підтвердження.

import XCTest
@testable import BandFaceKit

final class MockBand: BandTransport, @unchecked Sendable {
    private let lock = NSLock()
    private let authKey: [UInt8]
    private let bandNonce = Array<UInt8>(0x20...0x2F)
    private var parser = FrameParser()
    private var keys: SessionKeys?
    private var phoneNonce: [UInt8] = []
    private var sequence: UInt8 = 0
    private var unacked = 0
    private var held: [[UInt8]] = [] // кадри, що чекають місця у вікні
    weak var session: BandSession?

    private(set) var receivedParts: [[UInt8]] = []
    private(set) var acksReceived: [UInt8] = []
    private(set) var commandsReceived: [String] = []
    private(set) var phoneSequences: [UInt8] = []
    var installStatus: UInt64 = 0
    /// Циферблати на браслеті (для BandLinkTests); активний — `activeFace`
    var faces: [String] = []
    var activeFace = ""
    /// Скільки разів відкривали сесію
    private(set) var opens = 0
    private(set) var closes = 0
    /// Браслет забув сесію: мовчить, доки її не відкриють знову
    var forgotSession = false
    /// Мовчить на ці команди
    var mute: Set<String> = []
    /// Після стількох частин файлу перестає відповідати (nil — приймає все)
    var stallAfterParts: Int?
    /// Кидає прийом (4/5 зі статусом 1) після стількох частин: по числу на кожну передачу
    var abortAfter: [Int] = []
    /// Стільки разів відповідає на 22/0, що попередню передачу ще не закрито
    var busy = 0
    /// Отримані байти файлу: з цього місця браслет просить продовжити; nil — завжди з початку
    var resume: Int?
    private var partsNow = 0
    private var dropped = false

    init(authKey: [UInt8]) { self.authKey = authKey }

    func write(_ frame: [UInt8]) async throws {
        let outgoing: [[UInt8]] = lock.withLock {
            var out: [[UInt8]] = []
            for f in parser.append(frame) { out += handle(f) }
            return out
        }
        for bytes in outgoing { session?.receive(Data(bytes)) }
    }

    private func handle(_ frame: Frame) -> [[UInt8]] {
        switch frame.type {
        case .session:
            let code = frame.payload.first
            if code == 1 {
                opens += 1; forgotSession = false
                sequence = 0; unacked = 0; held = []; keys = nil
                let response = SessionControl(code: .openResponse, parameters: [(key: 1, value: [3, 0, 65])])
                return [Frame(type: .session, sequence: 0, payload: response.payload).encoded()]
            }
            if forgotSession { return [] }
            if code == 3 {
                closes += 1; keys = nil
                return [Frame(type: .session, sequence: 0, payload: SessionControl(code: .closeResponse).payload).encoded()]
            }
            return []
        case .ack:
            acksReceived.append(frame.sequence)
            unacked = 0
            let release = held
            held = []
            return release.flatMap { emit($0) }
        case .data:
            if forgotSession { return [] }
            phoneSequences.append(frame.sequence)
            let packet = DataPacket(payload: frame.payload)!
            if packet.channel == DataChannel.file.rawValue {
                if let limit = stallAfterParts, receivedParts.count >= limit { return [] }
                if dropped { return [] }
                receivedParts.append(packet.body)
                partsNow += 1
                if let position = resume { resume = position + packet.body.count - 4 - (partsNow == 1 ? 22 : 0) }
                if let limit = abortAfter.first, partsNow >= limit { abortAfter.removeFirst(); dropped = true; return emit(Self.aborted) }
                // Як Band 10: частини файлу браслет підтверджує сам
                return [Frame.ack(frame.sequence).encoded()]
            }
            let body = packet.opcode == DataOpcode.encrypted.rawValue
                ? BandCrypto.aesCTR(key: keys!.encryptionKey, iv: keys!.encryptionKey, data: packet.body)
                : packet.body
            let command = try! Command(body: body)
            commandsReceived.append(command.name)
            if mute.contains(command.name) { return [] }
            if command.name == "20/8" { return [Frame.ack(frame.sequence).encoded()] + reply(to: command).flatMap { emit($0) } }
            return reply(to: command).flatMap { emit($0) }
        }
    }

    private static let aborted = Command.build(4, 5) { w in w.message(6) { f in f.message(7) { $0.varint(2, UInt64(1)) } } }

    /// Нумерує кадр і надсилає його або притримує, якщо вікно з 6 кадрів заповнене.
    private func emit(_ body: [UInt8]) -> [[UInt8]] {
        guard unacked < 6 else {
            held.append(body)
            return []
        }
        unacked += 1
        let encrypted = keys != nil && (try? Command(body: body))?.type != Command.Kind.auth
        let payloadBody = encrypted
            ? BandCrypto.aesCTR(key: keys!.decryptionKey, iv: keys!.decryptionKey, data: body)
            : body
        let packet = DataPacket(channel: .protobuf, opcode: encrypted ? .encrypted : .plain, body: payloadBody)
        let frame = Frame(type: .data, sequence: sequence, payload: packet.payload).encoded()
        sequence &+= 1
        return [frame]
    }

    private func reply(to command: Command) -> [[UInt8]] {
        switch (command.type, command.subtype) {
        case (1, 26):
            phoneNonce = command.root.bytes(at: [3, 30, 1])!
            let k = SessionKeys(authKey: authKey, phoneNonce: phoneNonce, bandNonce: bandNonce)
            keys = nil // відповідь на крок 1 — відкритим текстом
            let hmac = k.expectedBandHMAC(phoneNonce: phoneNonce, bandNonce: bandNonce)
            let out = Command.build(1, 26) { w in
                w.message(3) { a in a.message(31) { $0.bytes(1, self.bandNonce); $0.bytes(2, hmac) } }
            }
            pendingKeys = k
            return [out]
        case (1, 27):
            guard let k = pendingKeys,
                  command.root.bytes(at: [3, 32, 1]) == k.phoneConfirmation(phoneNonce: phoneNonce, bandNonce: bandNonce)
            else { return [] }
            let out = Command.build(1, 27)
            keys = k
            return [out]
        case (2, 2):
            return [Command.build(2, 2) { w in w.message(4) { s in s.message(3) {
                $0.string(1, "SN"); $0.string(2, "3.2.7"); $0.string(4, "M2459B1")
            } } }]
        case (2, 1):
            return [Command.build(2, 1) { w in w.message(4) { s in s.message(2) { b in b.message(1) { $0.varint(1, UInt64(52)) } } } }]
        case (4, 4):
            let status = installStatus
            return [Command.build(4, 4) { w in w.message(6) { $0.varint(5, status) } }]
        case (22, 0):
            partsNow = 0; dropped = false
            if busy > 0 {
                busy -= 1
                return [Command.build(22, 0) { w in w.message(24) { d in d.message(2) { $0.varint(2, UInt64(1)) } } }, Self.aborted]
            }
            let position = UInt64(resume ?? 0)
            return [Command.build(22, 0) { w in w.message(24) { d in d.message(2) { m in
                m.varint(2, UInt64(0)); m.varint(4, position); m.varint(5, UInt64(4096))
            } } }]
        case (4, 0):
            let list = faces, active = activeFace
            return [Command.build(4, 0) { w in w.message(6) { f in f.message(1) { l in
                for id in list { l.message(1) { $0.string(1, id); $0.varint(3, UInt64(id == active ? 1 : 0)) } }
            } } }]
        case (4, 2):
            faces.removeAll { $0 == command.root.string(at: [6, 2]) }
            return [Command.build(4, 2)]
        case (20, 0):
            return [Command.build(20, 0) { w in w.message(22) { r in r.message(1) { l in
                l.message(1) { $0.string(1, "com.test"); $0.bytes(2, [1]); $0.string(5, "Test") }
                if self.previewLimit != nil { l.message(1) { $0.string(1, BandPreview.appID); $0.bytes(2, [2]) } }
            } } }]
        case (20, 4):
            previewRunning = true
            return []
        case (20, 8):
            if let data = command.root.bytes(at: [22, 9, 2]), let text = String(bytes: data, encoding: .utf8), text == "K" || text == "X" {
                previewWords.append(text)
                if text == "X" { previewRunning = false }
                return []
            }
            guard let limit = previewLimit, let data = command.root.bytes(at: [22, 9, 2]), data.count <= limit,
                  let text = String(bytes: data, encoding: .utf8), let colon = text.firstIndex(of: ":") else { return [] }
            guard previewRunning || !previewNeedsLaunch else { return [] }
            let head = text[text.index(after: text.startIndex)..<colon], tail = text[text.index(after: colon)...]
            switch text.first {
            case "P": return [appReply("p\(head):\(data.count)")]
            case "I":
                let parts = tail.split(separator: ":")
                previewSize = Int(parts[1])!; previewData = Data(); previewID = String(head); previewKey = parts.count > 2 ? String(parts[2]) : nil
                return []
            case "S":
                previewAsked.append(String(tail))
                return [appReply((previewSaved.contains(String(tail)) ? "c" : "m") + head)]
            default:
                guard Int(head) == previewData.count, let part = Data(base64Encoded: String(tail)) else { return [appReply("e0:order")] }
                previewData += part
                guard previewData.count == previewSize else { return [] }
                previews.append(previewData)
                if let previewKey { previewSaved.insert(previewKey) }
                return [appReply("d\(previews.count):\(previewSize):1:1"), appReply("c\(previewID)")]
            }
        case (2, 92):
            return [Command.build(2, 92)]
        case (4, 1):
            if let id = command.root.string(at: [6, 2]), !faces.isEmpty {
                let known = faces.contains(id)
                if known { activeFace = id }
                return [Command.build(4, 1) { w in w.message(6) { $0.varint(4, UInt64(known ? 1 : 0)) } }]
            }
            return [Command.build(4, 1) { w in w.message(6) { $0.varint(4, UInt64(1)) } }]
        default:
            return []
        }
    }

    private var pendingKeys: SessionKeys?

    /// Міні-застосунок «превʼю»: nil — не встановлений, 0 — мовчить, інакше найбільше повідомлення, яке він отримає
    var previewLimit: Int?
    private(set) var previews: [Data] = []
    private var previewData = Data(), previewSize = 0, previewKey: String?, previewID = ""
    /// true — застосунок відповідає лише після запуску (20/4)
    var previewNeedsLaunch = false
    var previewRunning = false
    var previewSaved: Set<String> = []
    private(set) var previewAsked: [String] = []
    private(set) var previewWords: [String] = []
    private func appReply(_ text: String) -> [UInt8] {
        Command.build(20, 9) { w in w.message(22) { r in r.message(10) { m in
            m.message(1) { $0.string(1, BandPreview.appID); $0.bytes(2, [2]) }
            m.bytes(2, Array("{\"t\":\"\(text)\"}".utf8))
        } } }
    }
}

final class SessionTests: XCTestCase {
    let authKey = Array<UInt8>(0x00...0x0F)

    private func makeSession(_ band: MockBand) -> BandSession {
        var configuration = BandSession.Configuration()
        configuration.commandTimeout = .seconds(3)
        let session = BandSession(transport: band, configuration: configuration)
        band.session = session
        return session
    }

    private func makeInstaller() -> WatchfaceInstaller {
        var installer = WatchfaceInstaller()
        installer.pauseAfterAuth = .zero
        installer.pauseBeforeInstall = .zero
        installer.waitForInstallStatus = .zero
        return installer
    }

    func testFullInstallFlow() async throws {
        let band = MockBand(authKey: authKey)
        let session = makeSession(band)
        var bytes = FaceFileTests.makeFace()
        bytes += (0..<9_000).map { UInt8(truncatingIfNeeded: $0) }
        let face = try FaceFile(bytes: bytes)

        try await makeInstaller().install(face, authKey: authKey, session: session)

        // Після прийому файлу браслет сам вмикає циферблат — 4/1 не надсилається.
        XCTAssertEqual(band.commandsReceived, ["1/26", "1/27", "2/2", "2/1", "4/4", "22/0"])
        // Кожен кадр браслета (шість відповідей) підтверджено.
        XCTAssertTrue(Set<UInt8>(0...5).isSubset(of: Set(band.acksReceived)))
        // Номери кадрів даних телефону йдуть підряд, включно зі шматками файлу.
        XCTAssertEqual(band.phoneSequences, Array(0..<UInt8(band.phoneSequences.count)))

        let stream = band.receivedParts.flatMap { $0.dropFirst(4) }
        XCTAssertEqual(stream, FileTransfer.stream(file: face.data, md5: face.md5))
        let state = await session.state
        XCTAssertEqual(state, .closed)
    }

    func testAlreadyInstalledSkipsUpload() async throws {
        let band = MockBand(authKey: authKey)
        band.installStatus = 2
        let session = makeSession(band)
        let face = try FaceFile(bytes: FaceFileTests.makeFace())
        try await makeInstaller().install(face, authKey: authKey, session: session)
        XCTAssertEqual(band.commandsReceived, ["1/26", "1/27", "2/2", "2/1", "4/4", "4/1"])
        XCTAssertTrue(band.receivedParts.isEmpty)
    }

    func testWrongAuthKeyFails() async throws {
        let band = MockBand(authKey: authKey)
        let session = makeSession(band)
        try await session.open()
        do {
            try await session.authenticate(authKey: [UInt8](repeating: 0xEE, count: 16))
            XCTFail("expected mismatch")
        } catch {
            XCTAssertEqual(error as? BandError, .authKeyMismatch)
        }
        await session.close()
    }
}
