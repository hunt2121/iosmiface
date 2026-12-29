// SPDX-License-Identifier: LicenseRef-BandFace
//
// Дані здоров'я (тип 8): ідентифікатори даних (Data ID), списки й запити файлів, збирання файлу з
// сегментів MASS і розбір SpO2 з файлів «разові вимірювання» та «поминутний запис».
//
// Усе за текстовим описом протоколу. Те, що в описі не встановлено, тут не вгадується: файл, який не
// збігається з описом, повертає помилку, а сирі байти залишаються для журналу.

import Foundation

// MARK: - Data ID

/// 7 байтів, little-endian: u32 час UTC, i8 пояс (кроки по 15 хв), u8 версія, байт типу.
public struct FitnessDataID: Equatable, Hashable, Sendable {
    public static let length = 7

    public enum DailyType: Int, Sendable {
        case dailyActivityData = 0, manualMeasure = 6
    }

    public let bytes: [UInt8]

    public init?(_ bytes: [UInt8]) {
        guard bytes.count == Self.length else { return nil }
        self.bytes = bytes
    }

    public var timestamp: UInt32 { bytes.le32(at: 0) }
    public var timeZoneSteps: Int { Int(Int8(bitPattern: bytes[4])) }
    public var version: Int { Int(bytes[5]) }
    /// Біт 7 байта 6: 0 = daily, 1 = sport.
    public var isSport: Bool { bytes[6] & 0x80 != 0 }
    /// Біти 2–6 байта 6.
    public var dailyType: Int { Int((bytes[6] >> 2) & 0x1F) }
    /// Біти 0–1: 0 RECORD, 1 REPORT, 2 GPS, 3 RECOVER_RATE.
    public var fileType: Int { Int(bytes[6] & 0x03) }

    public var isManualMeasure: Bool { !isSport && dailyType == DailyType.manualMeasure.rawValue }
    public var isDailyRecord: Bool { !isSport && dailyType == DailyType.dailyActivityData.rawValue && fileType == 0 }

    /// Звіт за день (dailyType 0, REPORT): підсумки доби, які рахує браслет.
    public var isDailyReport: Bool { !isSport && dailyType == 0 && fileType == 1 }

    /// Сон: нічний (dailyType 3) або денний (2). Поки лише збираємо сирі файли для розбору.
    public var isSleep: Bool { !isSport && (dailyType == 2 || dailyType == 3) }

    /// Лише ті ID, з яких ми читаємо SpO2.
    public var carriesSpO2: Bool { isManualMeasure || isDailyRecord }

    public var hex: String { bytes.hexString }
}

// MARK: - Команди й списки

public enum FitnessCommands {
    /// (8,1): ID за сьогодні. qya.5 = r1b {1: причина}; 0 — фонова автосинхронізація.
    public static func todayIDs(reason: UInt64 = 0) -> [UInt8] {
        Command.build(Command.Kind.fitness, 1) { w in
            w.message(Command.Field.fitness) { q in q.message(5) { $0.varint(1, reason) } }
        }
    }

    /// (8,2): ID за історію, без навантаження.
    public static func historyIDs() -> [UInt8] { Command.build(Command.Kind.fitness, 2) }

    // ДОПУЩЕННЯ (в описі не встановлено, у якому полі qya лежать самі ID у запитах 3, 4, 5):
    // дзеркально до відповіді — одне ID в qya.3, пакет ID в qya.2. Місце для зміни лише тут.
    static let singleIDField = 3
    static let manyIDsField = 2

    /// (8,4): один ID (7 байтів).
    public static func requestOne(_ id: FitnessDataID) -> [UInt8] {
        Command.build(Command.Kind.fitness, 4) { w in
            w.message(Command.Field.fitness) { $0.bytes(singleIDField, id.bytes) }
        }
    }

    /// (8,3): пакет N×7 байтів.
    public static func requestMany(_ ids: [FitnessDataID]) -> [UInt8] {
        Command.build(Command.Kind.fitness, 3) { w in
            w.message(Command.Field.fitness) { $0.bytes(manyIDsField, ids.flatMap(\.bytes)) }
        }
    }

    /// (8,5): підтвердження одного ID. Надсилати лише після успішного розбору й запису в Health.
    public static func confirm(_ id: FitnessDataID) -> [UInt8] {
        Command.build(Command.Kind.fitness, 5) { w in
            w.message(Command.Field.fitness) { $0.bytes(singleIDField, id.bytes) }
        }
    }

    /// Відповідь (8,1)/(8,2): qya.2 = N×7 байтів, qya.3 = один ID; інше — немає даних. Інших полів не читаємо.
    public static func parseIDList(_ command: Command) -> [FitnessDataID] {
        guard let qya = command.root.message(Command.Field.fitness) else { return [] }
        if let packed = qya.bytes(2), !packed.isEmpty, packed.count % FitnessDataID.length == 0 {
            return stride(from: 0, to: packed.count, by: FitnessDataID.length).compactMap {
                FitnessDataID(Array(packed[$0..<$0 + FitnessDataID.length]))
            }
        }
        if let one = qya.bytes(3), let id = FitnessDataID(one) { return [id] }
        return []
    }
}

// MARK: - MASS: збирання файлу

/// Сегмент: u16 seq, u16 total, дані. Після збирання останні 4 байти = CRC-32 решти.
public struct MassAssembler: Sendable {
    public enum Failure: Error, Equatable, Sendable {
        case badSegment
        case inconsistentTotal
        case incomplete
        case crcMismatch
    }

    private var parts: [Int: [UInt8]] = [:]
    private var total: Int?

    public init() {}

    public var isComplete: Bool {
        guard let total else { return false }
        return parts.count == total
    }

    public mutating func add(_ segment: [UInt8]) throws {
        guard segment.count >= 4 else { throw Failure.badSegment }
        let seq = Int(segment.le16(at: 0))
        let count = Int(segment.le16(at: 2))
        guard count > 0, seq <= count else { throw Failure.badSegment }
        if let total, total != count { throw Failure.inconsistentTotal }
        total = count
        parts[seq] = Array(segment[4...])
    }

    /// Склеює сегменти за номером і перевіряє CRC-32; повертає файл без CRC.
    public func finish() throws -> [UInt8] {
        guard let total, parts.count == total else { throw Failure.incomplete }
        // Нумерація з 0 або з 1: потрібен суцільний діапазон довжиною total.
        let keys = parts.keys.sorted()
        guard keys == Array(0..<total) || keys == Array(1...total) else { throw Failure.incomplete }
        let joined = keys.flatMap { parts[$0]! }
        guard joined.count >= 4 else { throw Failure.crcMismatch }
        let body = Array(joined.dropLast(4))
        guard joined.le32(at: joined.count - 4) == Checksum.crc32(body) else { throw Failure.crcMismatch }
        return body
    }
}

// MARK: - Розбір файлу

public struct SpO2Sample: Equatable, Hashable, Sendable {
    /// UTC, секунди.
    public let time: UInt32
    public let percent: Int
}

/// Кроки й пульс однієї хвилини з поминутного запису.
public struct MinuteRecord: Equatable, Hashable, Sendable {
    /// UTC, секунди (початок хвилини)
    public let time: UInt32
    /// Кроки за хвилину (0 — немає)
    public let steps: Int
    /// Пульс, уд/хв (nil — немає або поза 30…200)
    public let heartRate: Int?
    /// Стрес браслета (поле 9 запису, 1…100; більше значення — гірше; nil — немає). У Health його писати не можна: це не HRV
    public var stress: Int? = nil
    /// Калорії за хвилину (поле 2, біти 0…5; кілокалорії — одиниці припущені, звіряти зі звітом за день)
    public var calories: Int = 0
    /// Дистанція за хвилину (поле 4, u16; метри — за відношенням до кроків ~0,6 м/крок)
    public var distance: Int = 0
}

public struct SpO2File: Equatable, Sendable {
    public let id: FitnessDataID
    public let samples: [SpO2Sample]
    /// Хвилини з кроками й/або пульсом (лише поминутні записи)
    public let minutes: [MinuteRecord]
    /// Значення, відкинуті як 0 («немає») або поза 70…100.
    public let skipped: Int
    /// Час записів підтверджено за журналом реального браслета (див. `parseDailyRecord`).
    public let timesVerified: Bool

    init(id: FitnessDataID, samples: [SpO2Sample], skipped: Int, timesVerified: Bool, minutes: [MinuteRecord] = []) {
        self.id = id
        self.samples = samples
        self.skipped = skipped
        self.timesVerified = timesVerified
        self.minutes = minutes
    }

    public var isManual: Bool { id.isManualMeasure }

    /// Ключ для відсікання дублікатів: хвилина вимірювання. Файли поминутних записів перекриваються на одну
    /// хвилину, а разове вимірювання дублює запис тієї ж хвилини, тому ключ не залежить від Data ID.
    public func dedupeKey(_ sample: SpO2Sample) -> String { "\(sample.time / 60)" }
}

public enum SpO2FileParser {
    public enum Failure: Error, Equatable, Sendable {
        case tooShort
        case notSpO2Source
        case unsupportedVersion(Int)
        /// Довжини не збігаються з описом: нічого не писати, зберегти сирий файл.
        case inconsistent(String)
    }

    public static let validRange = 70...100
    /// Крок між поминутними записами, с.
    static let recordInterval: UInt32 = 60
    static let heartRateRange = 30...200

    public static func parse(_ file: [UInt8]) throws -> SpO2File {
        guard file.count >= FitnessDataID.length, let id = FitnessDataID(Array(file[0..<FitnessDataID.length])) else {
            throw Failure.tooShort
        }
        guard id.carriesSpO2 else { throw Failure.notSpO2Source }
        // За журналом реального браслета: Data ID (7) + 0x00; далі карта валідності й тіло.
        // (Серверний ID з опису — це перші 6 байтів самого Data ID, окремо в файлі його немає.)
        let headerEnd = FitnessDataID.length + 1
        guard file.count >= headerEnd else { throw Failure.tooShort }
        let rest = Array(file[headerEnd...])
        return id.isManualMeasure ? try parseManual(id, rest) : try parseDailyRecord(id, rest)
    }

    // MARK: Разові вимірювання (dailyType 6)

    private static func parseManual(_ id: FitnessDataID, _ rest: [UInt8]) throws -> SpO2File {
        // Карта: v1 = 1 байт (пропускаємо), v≥2 = 0.
        guard id.version >= 1 else { throw Failure.unsupportedVersion(id.version) }
        let mapLength = id.version == 1 ? 1 : 0
        guard rest.count >= mapLength else { throw Failure.tooShort }
        let body = Array(rest[mapLength...])

        var samples: [SpO2Sample] = []
        var minutes: [MinuteRecord] = []
        var skipped = 0
        var position = 0
        while position + 5 <= body.count {
            let time = body.le32(at: position)
            let typeByte = body[position + 4]
            let type: Int
            let length: Int
            if id.version == 1 {
                type = Int(typeByte)
                switch type {
                case 1, 2, 3: length = 1      // пульс, SpO2, стрес
                case 4: length = 4            // температура: u16 + u16
                case 5: length = 6            // тиск: u16, u16, u8, u8
                default: throw Failure.inconsistent("v1: unknown measurement type \(type) at \(position)")
                }
            } else {
                type = Int(typeByte & 0x0F)
                length = Int(typeByte >> 4)
            }
            let valueStart = position + 5
            guard length > 0, valueStart + length <= body.count else {
                throw Failure.inconsistent("record at \(position) runs past the end")
            }
            if type == 2 {
                let value: Int?
                switch length {
                case 1: value = Int(body[valueStart])
                case 2: value = Int(body.le16(at: valueStart))
                default: value = nil // сирі байти: невідомий вміст
                }
                if let value, validRange.contains(value) {
                    samples.append(SpO2Sample(time: time, percent: value))
                } else {
                    skipped += 1
                }
            } else if type == 1, length == 1, heartRateRange.contains(Int(body[valueStart])) {
                // разовий пульс (1 байт, уд/хв)
                minutes.append(MinuteRecord(time: time, steps: 0, heartRate: Int(body[valueStart])))
            } else if type == 3, length == 1, (1...100).contains(Int(body[valueStart])) {
                // разове вимірювання стресу (1 байт, 1…100; збігається з полем стресу поминутного запису)
                minutes.append(MinuteRecord(time: time, steps: 0, heartRate: nil, stress: Int(body[valueStart])))
            }
            position = valueStart + length
        }
        guard position == body.count else {
            throw Failure.inconsistent("\(body.count - position) trailing bytes")
        }
        return SpO2File(id: id, samples: samples, skipped: skipped, timesVerified: true, minutes: minutes)
    }

    // MARK: Поминутний запис (dailyType 0, RECORD)

    /// Розмір поля в записі (байти) за версією ≥3. hrPreAbnormal (№10) має динамічний розмір: у файлах реального
    /// браслета його ознака «є», але запис завжди 16 байтів, тож розмір нульовий; це перевіряємо кратністю тіла.
    private static let fieldSizes: [(number: Int, size: Int?)] = [
        (1, 2), (2, 1), (3, 1), (4, 2), (5, 1), (6, 1), (7, 2), (8, 1), (9, 1), (10, nil), (11, 2), (12, 2),
    ]

    private static func parseDailyRecord(_ id: FitnessDataID, _ rest: [UInt8]) throws -> SpO2File {
        let fieldCount: Int
        switch id.version {
        case 3: fieldCount = 10
        case 4: fieldCount = 12
        default: throw Failure.unsupportedVersion(id.version)
        }
        let mapLength = (fieldCount + 1) / 2   // v3 = 5, v4 = 6
        guard rest.count >= mapLength else { throw Failure.tooShort }
        let map = Array(rest[0..<mapLength])
        let body = Array(rest[mapLength...])

        var recordLength = 0
        var hrPreAbnormalPresent = false
        var offsets: [Int: Int] = [:]
        for (index, field) in fieldSizes.prefix(fieldCount).enumerated() {
            let byte = map[index / 2]
            let nibble = index % 2 == 0 ? byte >> 4 : byte & 0x0F
            guard nibble & 8 != 0 else { continue } // exist
            guard let size = field.size else { hrPreAbnormalPresent = true; continue }
            offsets[field.number] = recordLength
            recordLength += size
        }
        // Поля: 1 — кроки (u16, біти 0…13), 5 — пульс (u8), 8 — SpO2 (u8), 9 — стрес (u8, 1…100)
        let stepsOffset = offsets[1], hrOffset = offsets[5], spo2Offset = offsets[8], stressOffset = offsets[9]
        let caloriesOffset = offsets[2], distanceOffset = offsets[4]
        if stepsOffset == nil && hrOffset == nil && spo2Offset == nil && stressOffset == nil {
            return SpO2File(id: id, samples: [], skipped: 0, timesVerified: true)
        }
        guard recordLength > 0, body.count % recordLength == 0 else {
            throw Failure.inconsistent("body \(body.count) B is not a multiple of record \(recordLength) B"
                + (hrPreAbnormalPresent ? " (hrPreAbnormal present)" : ""))
        }

        var samples: [SpO2Sample] = []
        var minutes: [MinuteRecord] = []
        var skipped = 0
        for (n, start) in stride(from: 0, to: body.count, by: recordLength).enumerated() {
            // Запис n = час у Data ID + n·60 с. Підтверджено журналом: файл від 13:15 UTC має SpO2 98 у першому
            // записі, що збігається з разовим вимірюванням 13:15; розмір файла = кількість хвилин до наступного ID.
            let time = id.timestamp &+ UInt32(n) &* recordInterval
            if let o = spo2Offset {
                let value = Int(body[start + o])
                if validRange.contains(value) {
                    samples.append(SpO2Sample(time: time, percent: value))
                } else {
                    skipped += 1
                }
            }
            let steps = stepsOffset.map { Int(body.le16(at: start + $0)) & 0x3FFF } ?? 0
            let rate = hrOffset.map { Int(body[start + $0]) }.flatMap { heartRateRange.contains($0) ? $0 : nil }
            let stress = stressOffset.map { Int(body[start + $0]) }.flatMap { (1...100).contains($0) ? $0 : nil }
            let calories = caloriesOffset.map { Int(body[start + $0]) & 0x3F } ?? 0
            let distance = distanceOffset.map { Int(body.le16(at: start + $0)) } ?? 0
            if steps > 0 || rate != nil || stress != nil || calories > 0 || distance > 0 {
                minutes.append(MinuteRecord(time: time, steps: steps, heartRate: rate, stress: stress,
                                            calories: calories, distance: distance))
            }
        }
        return SpO2File(id: id, samples: samples, skipped: skipped, timesVerified: true, minutes: minutes)
    }
}

// MARK: - Звіт за день

/// Звіт за день (dailyType 0, fileType REPORT). Файл: Data ID (7) + 0x00 + карта валідності (по біту на поле, старший
/// розряд першим) + значення ВСІХ полів версії підряд (little-endian); біт 0 означає лише «значення недійсне»,
/// байти поля все одно є. Перевірено на реальному файлі v5: довжина збігається до байта.
public struct DailyReport: Equatable, Sendable {
    public let id: FitnessDataID
    /// Дійсні значення за назвою поля (кроки, пульс, стрес, SpO2 тощо).
    public let values: [String: Int]

    public var restingHeartRate: Int? { values["restHr"].flatMap { (30...120).contains($0) ? $0 : nil } }
    /// Початок доби (час із Data ID, UTC).
    public var dayStart: UInt32 { id.timestamp }

    private static let fields: [(name: String, size: Int, since: Int)] = [
        ("steps", 4, 1), ("calories", 2, 1), ("curHr", 1, 1), ("restHr", 1, 1), ("maxHr", 1, 1), ("maxHrTime", 4, 1),
        ("minHr", 1, 1), ("minHrTime", 4, 1), ("avgHr", 1, 1), ("avgStress", 1, 1), ("maxStress", 1, 1),
        ("minStress", 1, 1), ("validStand", 3, 1), ("totalCalories", 2, 2), ("recoveryTime", 2, 2),
        ("curSpo2", 1, 3), ("maxSpo2", 1, 3), ("maxSpo2Time", 4, 3), ("minSpo2", 1, 3), ("minSpo2Time", 4, 3),
        ("avgSpo2", 1, 3), ("dayTrainingLoad", 2, 4), ("weekTrainingLoad", 2, 4), ("trainingLoadLevel", 1, 4),
        ("lowVitality", 1, 5), ("mediumVitality", 1, 5), ("highVitality", 1, 5), ("total7daysVitality", 2, 5),
        ("suggestActivityType", 1, 5), ("suggestActivityDuration", 1, 5),
        ("physicalFitnessStatus", 2, 6), ("physicalFitnessLevel", 2, 6), ("fatigueLevel", 2, 6),
        ("physicalStatusStress", 2, 6),
    ]

    public init(file: [UInt8]) throws {
        guard file.count >= FitnessDataID.length + 1, let id = FitnessDataID(Array(file[0..<FitnessDataID.length])) else {
            throw SpO2FileParser.Failure.tooShort
        }
        guard id.isDailyReport else { throw SpO2FileParser.Failure.notSpO2Source }
        let applicable = Self.fields.filter { $0.since <= id.version }
        guard !applicable.isEmpty else { throw SpO2FileParser.Failure.unsupportedVersion(id.version) }
        let mapLength = (applicable.count + 7) / 8
        let dataLength = applicable.reduce(0) { $0 + $1.size }
        let start = FitnessDataID.length + 1
        guard file.count == start + mapLength + dataLength else {
            throw SpO2FileParser.Failure.inconsistent("report \(file.count) B, expected \(start + mapLength + dataLength) B")
        }
        let map = Array(file[start..<start + mapLength])
        var position = start + mapLength
        var values: [String: Int] = [:]
        for (index, field) in applicable.enumerated() {
            var value = 0
            for k in 0..<field.size { value |= Int(file[position + k]) << (8 * k) }
            position += field.size
            if map[index / 8] & (0x80 >> UInt8(index % 8)) != 0 { values[field.name] = value }
        }
        self.id = id
        self.values = values
    }
}

