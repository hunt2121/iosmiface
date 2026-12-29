// SPDX-License-Identifier: LicenseRef-BandFace
//
// Налаштування SpO2 на браслеті: читання (8,8) і запис (8,9).
//
// Пакет: тип 8, підтип = команда, корисне навантаження = поле 10 (qya); у ньому поле 7 = zxa:
//   zxa.1  bool   лише читання: пристрій підтримує режим «цілодобово»
//   zxa.2  int    режим: 0 вимкнено, 1 базовий, 2 цілодобово
//   zxa.3  int    період вимірювань, хв: 10 або 30
//   zxa.4  g2b    сповіщення про низький SpO2: 1 = увімкнено, 2 = поріг % (80, 85, 90)
//
// Запис — лише «прочитати весь конфіг → змінити одне поле → надіслати весь конфіг»:
// усі інші поля (зокрема 1 і невідомі) повертаються без змін.

import Foundation

public struct SpO2Settings: Equatable, Sendable {
    public enum Mode: Int, Sendable { case off = 0, basic = 1, allDay = 2 }

    public static let periods = [10, 30]
    public static let thresholds = [80, 85, 90]

    public enum Change: Equatable, Sendable {
        case mode(Mode)
        case period(Int)
        case alertEnabled(Bool)
        case alertThreshold(Int)
    }

    public enum ChangeError: Error, Equatable, Sendable {
        case allDayNotSupported
        case invalidPeriod(Int)
        case invalidThreshold(Int)
        case alertSettingMissing
    }

    /// zxa.1: «цілодобово» підтримується (лише читання).
    public let supportsAllDay: Bool
    /// zxa.2; nil, якщо поля немає або значення поза 0…2.
    public let mode: Mode?
    public let period: Int?
    public let alertEnabled: Bool?
    public let alertThreshold: Int?
    /// Увесь прочитаний zxa — основа для запису.
    let fields: [ProtoField]

    public init(zxa: ProtoMessage) {
        fields = zxa.fields
        supportsAllDay = zxa.bool(1) ?? false
        mode = zxa.varint(2).flatMap { Mode(rawValue: Int($0)) }
        period = zxa.varint(3).map { Int($0) }
        let alert = zxa.message(4)
        alertEnabled = alert?.bool(1)
        alertThreshold = alert?.varint(2).map { Int($0) }
    }

    /// Розбирає відповідь (8,8) або (8,9); nil, якщо в ній немає zxa (qya.7).
    public init?(response command: Command) {
        guard let zxa = command.root.message(at: [Command.Field.fitness, 7]) else { return nil }
        self.init(zxa: zxa)
    }

    /// Режими, які є на браслеті (перевірено автором): вимкнено й цілодобово. Базового режиму в браслеті немає,
    /// тож його не пропонуємо; «цілодобово» — лише коли браслет це підтримує (zxa.1).
    public var availableModes: [Mode] {
        supportsAllDay ? [.off, .allDay] : [.off]
    }

    // MARK: - Запит

    /// (8,8): читання, без навантаження.
    public static func readRequest() -> [UInt8] { Command.build(Command.Kind.fitness, 8) }

    /// (8,9): записує весь конфіг із однією зміною.
    public func writeRequest(_ change: Change) throws -> [UInt8] {
        let updated = try applying(change)
        return Command.build(Command.Kind.fitness, 9) { w in
            w.message(Command.Field.fitness) { q in
                q.message(7) { z in for f in updated { z.field(f) } }
            }
        }
    }

    func applying(_ change: Change) throws -> [ProtoField] {
        switch change {
        case .mode(let mode):
            if mode == .allDay && !supportsAllDay { throw ChangeError.allDayNotSupported }
            return replacing(2, .varint(UInt64(mode.rawValue)))
        case .period(let minutes):
            guard Self.periods.contains(minutes) else { throw ChangeError.invalidPeriod(minutes) }
            return replacing(3, .varint(UInt64(minutes)))
        case .alertEnabled(let on):
            return try replacingAlert(1, .varint(on ? 1 : 0))
        case .alertThreshold(let percent):
            guard Self.thresholds.contains(percent) else { throw ChangeError.invalidThreshold(percent) }
            return try replacingAlert(2, .varint(UInt64(percent)))
        }
    }

    /// Підставляє значення поля на його місце (порядок полів зберігається); якщо поля не було — додає в кінець.
    private func replacing(_ number: Int, _ value: ProtoValue) -> [ProtoField] {
        Self.replace(fields, number, value)
    }

    private static func replace(_ list: [ProtoField], _ number: Int, _ value: ProtoValue) -> [ProtoField] {
        var out = list
        if let index = out.firstIndex(where: { $0.number == number }) {
            out[index].value = value
        } else {
            out.append(ProtoField(number: number, value: value))
        }
        return out
    }

    private func replacingAlert(_ number: Int, _ value: ProtoValue) throws -> [ProtoField] {
        // Сповіщення можна міняти лише якщо браслет віддав g2b: інакше невідомо, чи функція є.
        guard case .lengthDelimited(let bytes)? = fields.first(where: { $0.number == 4 })?.value,
              let inner = try? ProtoMessage(bytes) else { throw ChangeError.alertSettingMissing }
        let newInner = Self.replace(inner.fields, number, value)
        var w = ProtoWriter()
        for f in newInner { w.field(f) }
        return replacing(4, .lengthDelimited(w.output))
    }
}
