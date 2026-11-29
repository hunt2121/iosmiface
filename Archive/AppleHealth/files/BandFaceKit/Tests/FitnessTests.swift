import XCTest
@testable import BandFaceKit

final class FitnessTests: XCTestCase {
    // MARK: SpO2: налаштування

    private func zxa(supportsAllDay: Bool, mode: UInt64, period: UInt64, alert: Bool, threshold: UInt64) -> Command {
        let body = Command.build(8, 8) { w in
            w.message(Command.Field.fitness) { q in
                q.message(7) { z in
                    z.varint(1, supportsAllDay ? 1 : 0)
                    z.varint(2, mode)
                    z.varint(3, period)
                    z.message(4) { g in g.varint(1, alert ? 1 : 0); g.varint(2, threshold) }
                    z.varint(9, 5) // невідоме поле: має повернутися без змін
                }
            }
        }
        return try! Command(body: body)
    }

    func testReadSettings() {
        let s = SpO2Settings(response: zxa(supportsAllDay: true, mode: 1, period: 30, alert: true, threshold: 85))!
        XCTAssertTrue(s.supportsAllDay)
        XCTAssertEqual(s.mode, .basic)
        XCTAssertEqual(s.period, 30)
        XCTAssertEqual(s.alertEnabled, true)
        XCTAssertEqual(s.alertThreshold, 85)
        XCTAssertEqual(s.availableModes, [.off, .allDay])
    }

    func testWriteChangesOnlyOneField() throws {
        let s = SpO2Settings(response: zxa(supportsAllDay: true, mode: 1, period: 30, alert: true, threshold: 85))!
        let request = try Command(body: try s.writeRequest(.period(10)))
        XCTAssertEqual(request.name, "8/9")
        let z = request.root.message(at: [10, 7])!
        XCTAssertEqual(z.varint(1), 1)   // поле 1 не змінено
        XCTAssertEqual(z.varint(2), 1)
        XCTAssertEqual(z.varint(3), 10)  // змінене
        XCTAssertEqual(z.message(4)?.varint(1), 1)
        XCTAssertEqual(z.message(4)?.varint(2), 85)
        XCTAssertEqual(z.varint(9), 5)   // невідоме збережено
    }

    func testThresholdChangeKeepsSwitch() throws {
        let s = SpO2Settings(response: zxa(supportsAllDay: false, mode: 1, period: 10, alert: true, threshold: 85))!
        let z = try Command(body: try s.writeRequest(.alertThreshold(90))).root.message(at: [10, 7])!
        XCTAssertEqual(z.message(4)?.varint(1), 1)
        XCTAssertEqual(z.message(4)?.varint(2), 90)
    }

    func testAllDayOnlyWhenSupported() {
        let s = SpO2Settings(response: zxa(supportsAllDay: false, mode: 1, period: 10, alert: false, threshold: 80))!
        XCTAssertThrowsError(try s.writeRequest(.mode(.allDay))) {
            XCTAssertEqual($0 as? SpO2Settings.ChangeError, .allDayNotSupported)
        }
        XCTAssertEqual(s.availableModes, [.off])
    }

    func testRejectsBadValues() {
        let s = SpO2Settings(response: zxa(supportsAllDay: true, mode: 1, period: 10, alert: true, threshold: 80))!
        XCTAssertThrowsError(try s.writeRequest(.period(15)))
        XCTAssertThrowsError(try s.writeRequest(.alertThreshold(95)))
    }

    // MARK: ID

    private func dataID(time: UInt32, version: UInt8, typeByte: UInt8) -> FitnessDataID {
        var b: [UInt8] = []
        b.appendLE32(time)
        b += [0x08, version, typeByte]   // пояс +2 год
        return FitnessDataID(b)!
    }

    func testDataIDFields() {
        let manual = dataID(time: 1_700_000_000, version: 2, typeByte: 6 << 2)
        XCTAssertTrue(manual.isManualMeasure)
        XCTAssertFalse(manual.isSport)
        XCTAssertEqual(manual.timeZoneSteps, 8)
        XCTAssertEqual(manual.version, 2)
        let record = dataID(time: 1, version: 3, typeByte: 0)
        XCTAssertTrue(record.isDailyRecord)
        XCTAssertFalse(dataID(time: 1, version: 3, typeByte: 0x80 | (6 << 2)).carriesSpO2) // sport
        XCTAssertFalse(dataID(time: 1, version: 3, typeByte: 3 << 2).carriesSpO2)         // сон
    }

    func testIDListParsing() throws {
        let a = dataID(time: 10, version: 2, typeByte: 6 << 2)
        let b = dataID(time: 20, version: 3, typeByte: 0)
        let many = try Command(body: Command.build(8, 1) { w in
            w.message(10) { $0.bytes(2, a.bytes + b.bytes) }
        })
        XCTAssertEqual(FitnessCommands.parseIDList(many), [a, b])
        let one = try Command(body: Command.build(8, 2) { w in w.message(10) { $0.bytes(3, a.bytes) } })
        XCTAssertEqual(FitnessCommands.parseIDList(one), [a])
        let bad = try Command(body: Command.build(8, 2) { w in w.message(10) { $0.bytes(2, [1, 2, 3]) } })
        XCTAssertEqual(FitnessCommands.parseIDList(bad), [])
        let empty = try Command(body: Command.build(8, 2))
        XCTAssertEqual(FitnessCommands.parseIDList(empty), [])
    }

    func testRequestEncodings() throws {
        let id = dataID(time: 10, version: 2, typeByte: 6 << 2)
        let today = try Command(body: FitnessCommands.todayIDs())
        XCTAssertEqual(today.name, "8/1")
        XCTAssertEqual(today.root.varint(at: [10, 5, 1]), 0)
        XCTAssertEqual(try Command(body: FitnessCommands.historyIDs()).name, "8/2")
        XCTAssertEqual(try Command(body: FitnessCommands.requestOne(id)).name, "8/4")
        XCTAssertEqual(try Command(body: FitnessCommands.confirm(id)).name, "8/5")
    }

    // MARK: MASS

    private func segments(of data: [UInt8], size: Int, base: Int) -> [[UInt8]] {
        var withCRC = data
        withCRC.appendLE32(Checksum.crc32(data))
        let chunks = stride(from: 0, to: withCRC.count, by: size).map { Array(withCRC[$0..<min($0 + size, withCRC.count)]) }
        return chunks.enumerated().map { index, chunk in
            var s: [UInt8] = []
            s.appendLE16(UInt16(index + base)); s.appendLE16(UInt16(chunks.count))
            return s + chunk
        }
    }

    func testMassAssemblyOutOfOrder() throws {
        let data = (0..<50).map { UInt8($0) }
        for base in [0, 1] {
            var assembler = MassAssembler()
            for s in segments(of: data, size: 8, base: base).reversed() { try assembler.add(s) }
            XCTAssertTrue(assembler.isComplete)
            XCTAssertEqual(try assembler.finish(), data)
        }
    }

    func testMassDetectsCorruptionAndGaps() throws {
        var segs = segments(of: [1, 2, 3, 4, 5, 6, 7, 8, 9, 10], size: 6, base: 1)
        var damaged = MassAssembler()
        var broken = segs; broken[0][5] ^= 0xFF
        for s in broken { try damaged.add(s) }
        XCTAssertThrowsError(try damaged.finish()) { XCTAssertEqual($0 as? MassAssembler.Failure, .crcMismatch) }

        var partial = MassAssembler()
        segs.removeLast()
        for s in segs { try partial.add(s) }
        XCTAssertFalse(partial.isComplete)
        XCTAssertThrowsError(try partial.finish())
    }

    // MARK: Розбір файлів

    private func fileHeader(_ id: FitnessDataID) -> [UInt8] {
        id.bytes + [0]   // Data ID (7) + 0x00
    }

    func testManualMeasureV2() throws {
        let id = dataID(time: 1000, version: 2, typeByte: 6 << 2)
        var body: [UInt8] = []
        func record(_ time: UInt32, _ typeLength: UInt8, _ value: [UInt8]) { body.appendLE32(time); body.append(typeLength); body += value }
        record(1000, 0x12, [97])          // SpO2, u8
        record(1100, 0x11, [70])          // разовий пульс
        record(1200, 0x22, [95, 0])       // SpO2, u16
        record(1300, 0x12, [0])           // 0 = немає
        record(1400, 0x12, [60])          // поза 70…100
        record(1500, 0x44, [1, 2, 3, 4])  // температура: пропуск
        let parsed = try SpO2FileParser.parse(fileHeader(id) + body)
        XCTAssertEqual(parsed.samples, [SpO2Sample(time: 1000, percent: 97), SpO2Sample(time: 1200, percent: 95)])
        XCTAssertEqual(parsed.skipped, 2)
        XCTAssertTrue(parsed.timesVerified)
        // разовий пульс (тип 1) іде в хвилини; температура (тип 4) пропускається
        XCTAssertEqual(parsed.minutes, [MinuteRecord(time: 1100, steps: 0, heartRate: 70)])
    }

    func testRealManualStressFile() throws {
        // фрагмент файла з журналу: тип 3 (стрес) зі значеннями 0 (пропуск) і 30
        let file = bytes("E0 4E 0B 6B 08 02 18 00 29 37 0C 6B 13 00 5D 37 0C 6B 13 1E")
        let parsed = try SpO2FileParser.parse(file)
        XCTAssertEqual(parsed.minutes, [MinuteRecord(time: 0x6B0C375D, steps: 0, heartRate: nil, stress: 30)])
    }

    func testManualMeasureV1HasMapByte() throws {
        let id = dataID(time: 1000, version: 1, typeByte: 6 << 2)
        var body: [UInt8] = [0xFF]        // карта валідності v1: 1 байт
        body.appendLE32(2000); body += [2, 98]
        let parsed = try SpO2FileParser.parse(fileHeader(id) + body)
        XCTAssertEqual(parsed.samples, [SpO2Sample(time: 2000, percent: 98)])
    }

    func testManualMeasureTruncatedIsRejected() {
        let id = dataID(time: 1000, version: 2, typeByte: 6 << 2)
        var body: [UInt8] = []
        body.appendLE32(1000); body.append(0x22); body.append(97) // u16, але лише 1 байт
        XCTAssertThrowsError(try SpO2FileParser.parse(fileHeader(id) + body)) {
            guard case SpO2FileParser.Failure.inconsistent = $0 else { return XCTFail("\($0)") }
        }
    }

    func testDailyRecordV3() throws {
        let id = dataID(time: 6000, version: 3, typeByte: 0)
        // exist (8) для полів 1,2,8; решта відсутні → запис = 2 + 1 + 1 = 4 байти, spo2 на зсуві 3
        // карта: 10 півбайтів = 5 байтів; поля 1..10 → 8,8,0,0,0,0,0,8,0,0
        let map: [UInt8] = [0x88, 0x00, 0x00, 0x08, 0x00]
        let rec1: [UInt8] = [10, 0, 5, 97]
        let rec2: [UInt8] = [11, 0, 5, 0]    // 0 = немає
        let rec3: [UInt8] = [12, 0, 5, 94]
        let parsed = try SpO2FileParser.parse(fileHeader(id) + map + rec1 + rec2 + rec3)
        XCTAssertEqual(parsed.samples, [SpO2Sample(time: 6000, percent: 97), SpO2Sample(time: 6120, percent: 94)])
        XCTAssertEqual(parsed.skipped, 1)
        XCTAssertTrue(parsed.timesVerified)
    }

    func testDailyRecordLengthMismatchWritesNothing() {
        let id = dataID(time: 6000, version: 3, typeByte: 0)
        let map: [UInt8] = [0x88, 0x00, 0x00, 0x08, 0x00]
        XCTAssertThrowsError(try SpO2FileParser.parse(fileHeader(id) + map + [10, 0, 5, 97, 11])) // 5 байтів не кратні 4
        // поле 10 присутнє: запис = 3 байти (поля 1 і 8), тіло з 4 байтів не кратне
        let withHrPre: [UInt8] = [0x80, 0x00, 0x00, 0x08, 0x08]
        XCTAssertThrowsError(try SpO2FileParser.parse(fileHeader(id) + withHrPre + [1, 2, 3, 4]))
    }

    func testOtherDataTypesAreNotSpO2Sources() {
        let sleep = dataID(time: 1, version: 3, typeByte: 3 << 2)
        XCTAssertThrowsError(try SpO2FileParser.parse(fileHeader(sleep) + [0]))
    }

    // MARK: Файли реального браслета (журнал Band 10, розшифровані)

    private func bytes(_ hex: String) -> [UInt8] { Hex.decode(hex.replacingOccurrences(of: " ", with: ""))! }

    func testRealManualMeasureFile() throws {
        let file = bytes("E0 4E 0B 6B 08 02 18 00 5D 21 0C 6B 12 63 74 25 0C 6B 12 62 DF 2B 0C 6B 12 63")
        let parsed = try SpO2FileParser.parse(file)
        XCTAssertEqual(parsed.samples.map(\.percent), [99, 98, 99])
        XCTAssertEqual(parsed.samples.map(\.time), [0x6B0C215D, 0x6B0C2574, 0x6B0C2BDF])
        XCTAssertTrue(parsed.isManual)
    }

    func testRealDailyRecordFile() throws {
        // файл від 13:15 UTC: 4 записи по 16 байтів, у першому SpO2 = 0x62 = 98
        let file = bytes("54 25 0C 6B 08 04 00 00 FF FF F8 CF FF FF "
            + "00 00 01 E0 00 00 00 64 E4 04 62 00 00 00 00 00 "
            + "00 00 00 E0 00 00 00 64 E4 00 00 00 00 00 00 00 "
            + "00 00 00 E0 00 00 00 64 E4 00 00 00 00 00 00 00 "
            + "00 00 00 E0 00 00 54 64 E4 00 00 00 00 00 00 00")
        let parsed = try SpO2FileParser.parse(file)
        XCTAssertEqual(parsed.samples, [SpO2Sample(time: 1_795_958_100, percent: 98)])
        XCTAssertEqual(parsed.skipped, 3)
        XCTAssertTrue(parsed.timesVerified)
        XCTAssertFalse(parsed.isManual)
        // той самий ключ, що в разового вимірювання тієї ж хвилини
        XCTAssertEqual(parsed.dedupeKey(parsed.samples[0]), "\(0x6B0C2574 / 60)")
    }

    // MARK: Кроки й пульс

    private func record(steps: Int = 0, hr: Int = 0, spo2: Int = 0, stress: Int = 0, cal: Int = 0, dist: Int = 0) -> [UInt8] {
        [UInt8(steps & 0xFF), UInt8((steps >> 8) & 0xFF), UInt8(cal), 0xE0, UInt8(dist & 0xFF), UInt8((dist >> 8) & 0xFF),
         UInt8(hr), 0x64, 0xE4, 0, UInt8(spo2), UInt8(stress), 0, 0, 0, 0]
    }

    func testStepsAndHeartRate() throws {
        let id = dataID(time: 6000, version: 4, typeByte: 0)
        let map: [UInt8] = [0xFF, 0xFF, 0xF8, 0xCF, 0xFF, 0xFF]
        // біт 14 (includeAbHr) не входить у кроки: 0x4000 | 11 → 11
        let body = record(steps: 0x4000 | 11, hr: 84) + record() + record(steps: 20, spo2: 97) + record(hr: 20)
        let parsed = try SpO2FileParser.parse(fileHeader(id) + map + body)
        XCTAssertEqual(parsed.minutes, [
            MinuteRecord(time: 6000, steps: 11, heartRate: 84),
            MinuteRecord(time: 6120, steps: 20, heartRate: nil),   // пульс 20 поза 30…200
        ])
        XCTAssertEqual(parsed.samples, [SpO2Sample(time: 6120, percent: 97)])
    }

    func testDistanceAndCalories() throws {
        let id = dataID(time: 6000, version: 4, typeByte: 0)
        let map: [UInt8] = [0xFF, 0xFF, 0xF8, 0xCF, 0xFF, 0xFF]
        // як у файлі браслета: 11 кроків → 7 м; 20 кроків → 12 м і 1 ккал; біти активності (6–7) не входять у калорії
        let body = record(steps: 11, dist: 7) + record(steps: 20, cal: 0xC0 | 1, dist: 12)
        let parsed = try SpO2FileParser.parse(fileHeader(id) + map + body)
        XCTAssertEqual(parsed.minutes, [
            MinuteRecord(time: 6000, steps: 11, heartRate: nil, stress: nil, calories: 0, distance: 7),
            MinuteRecord(time: 6060, steps: 20, heartRate: nil, stress: nil, calories: 1, distance: 12),
        ])
    }

    func testStressField() throws {
        let id = dataID(time: 6000, version: 4, typeByte: 0)
        let map: [UInt8] = [0xFF, 0xFF, 0xF8, 0xCF, 0xFF, 0xFF]
        let body = record(stress: 45) + record(stress: 0) + record(stress: 101) + record(steps: 5, stress: 100)
        let parsed = try SpO2FileParser.parse(fileHeader(id) + map + body)
        XCTAssertEqual(parsed.minutes, [
            MinuteRecord(time: 6000, steps: 0, heartRate: nil, stress: 45),
            MinuteRecord(time: 6180, steps: 5, heartRate: nil, stress: 100),   // 0 і 101 — не стрес
        ])
    }

    func testRealFileHeartRateOnly() throws {
        // той самий файл від 13:15 UTC: пульс 0x54 = 84 лише в четвертому записі (13:18)
        let file = bytes("54 25 0C 6B 08 04 00 00 FF FF F8 CF FF FF "
            + "00 00 01 E0 00 00 00 64 E4 04 62 00 00 00 00 00 "
            + "00 00 00 E0 00 00 00 64 E4 00 00 00 00 00 00 00 "
            + "00 00 00 E0 00 00 00 64 E4 00 00 00 00 00 00 00 "
            + "00 00 00 E0 00 00 54 64 E4 00 00 00 00 00 00 00")
        let parsed = try SpO2FileParser.parse(file)
        XCTAssertEqual(parsed.minutes, [MinuteRecord(time: 1_795_958_100 + 180, steps: 0, heartRate: 84)])
    }

    func testRealDailyReport() throws {
        // файл звіту за 29.11 із журналу Band 10 (v5): 65 байтів
        let file = bytes("E0 4E 0B 6B 08 05 01 00 DF FC F8 9C 57 0A 00 00 E1 00 00 3D 6B 81 13 0C 6B 38 84 A0 0B 6B "
            + "49 20 23 1E 04 FE 00 E1 00 00 00 00 63 5D 21 0C 6B 5F AD 28 0C 6B 60 00 00 00 00 00 02 00 00 16 00 01 07")
        XCTAssertEqual(file.count, 65)
        let report = try DailyReport(file: file)
        XCTAssertEqual(report.restingHeartRate, 61)
        XCTAssertEqual(report.values["steps"], 2647)
        XCTAssertEqual(report.values["maxHr"], 107)
        XCTAssertEqual(report.values["minHr"], 56)
        XCTAssertEqual(report.values["avgHr"], 73)
        XCTAssertEqual(report.values["avgStress"], 32)
        XCTAssertEqual(report.values["maxSpo2"], 99)
        XCTAssertEqual(report.values["minSpo2"], 95)
        XCTAssertEqual(report.values["avgSpo2"], 96)
        XCTAssertNil(report.values["curHr"])   // біт валідності 0
        XCTAssertEqual(report.dayStart, 1_795_903_200)
        XCTAssertThrowsError(try DailyReport(file: Array(file.dropLast())))   // довжина не збігається
    }
}

