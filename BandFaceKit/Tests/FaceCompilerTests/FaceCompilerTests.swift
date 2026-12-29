// SPDX-License-Identifier: LicenseRef-BandFace
import XCTest
@testable import FaceCompiler

final class FaceCompilerTests: XCTestCase {
    func testToIntLikeTinyXML() {
        XCTAssertEqual(toInt(Array(" 12px".utf8)), 12)
        XCTAssertEqual(toInt(Array("-7".utf8)), -7)
        XCTAssertEqual(toInt(Array("0x1F".utf8)), 31)
        XCTAssertNil(toInt(Array("abc".utf8)))
        XCTAssertEqual(toBool(Array("True".utf8)), true)
        XCTAssertEqual(toBool(Array("2".utf8)), true)
    }

    func testRLERoundtrip() {
        var raw: [UInt8] = []
        for i in 0..<5000 { raw.append(UInt8((i / 37) % 7)); raw.append(UInt8(i % 3)); raw.append(9) }
        let block = RLE.block(raw, elem: 3)
        let back = RLE.decompress(block, from: 8, outSize: raw.count, elem: 3)
        XCTAssertEqual(back, raw)
    }

    func testPNGRoundtrip() {
        let w = 37, h = 23
        var px = [UInt8](repeating: 0, count: w * h * 4)
        for i in 0..<px.count { px[i] = UInt8((i * 7 + i / 13) & 0xFF) }
        let png = PNG.encode(w, h, px)
        let img = PNG.decode(png)
        XCTAssertEqual(img?.w, w); XCTAssertEqual(img?.h, h); XCTAssertEqual(img?.rgba, px)
    }

    /// RGB565A8 у exe не ідемпотентний (декодування й кодування округлюють по-різному), тому тут indexed8.
    /// Новий циферблат із нуля -> .bin -> розпакування -> знову .bin: результат однаковий.
    func testBuildUnpackBuild() throws {
        let w = 20, h = 10
        var px = [UInt8](repeating: 0, count: w * h * 4)
        for i in stride(from: 0, to: px.count, by: 4) { px[i] = 200; px[i + 1] = UInt8(i % 256); px[i + 2] = 40; px[i + 3] = 255 }
        let manifest = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Watchface id="123456789" name="Test">
            <Resources>
                <Image name="bg" src="bg.png" compressMethod="RLEReversed" format="indexed8" recolorEnable="false"/>
                <ImageArray name="digits" compressMethod="RLEReversed" format="indexed8" recolorEnable="false">
                    <Image src="d/0.png"/>
                    <Image src="d/1.png"/>
                </ImageArray>
                <DataItemImageNumber name="hour" source="timeHour" ref="@digits" totalDigits="2" decimalDigits="0" align="left" leadingZero="true" trailingZero="false" renderRule="alwaysShow" rotation="0" decimalOffsetX="0" space="1"/>
                <DataItemText name="t" color="#FF8800" opacity="80" fontId="misans" fontWeight="bold" letterSpace="1" align="center" longMode="clip" style="normal" lineSpace="2" w="100" h="30" rotation="0" string="Hi %s">
                    <Content source="timeHour"/>
                </DataItemText>
            </Resources>
            <Theme type="normal" name="main" bgColor="#000000">
                <Layout ref="@bg" x="0" y="0"/>
                <Layout ref="@hour" x="10" y="20"/>
                <Layout ref="@t" x="0" y="50"/>
            </Theme>
        </Watchface>
        """
        let png = Data(PNG.encode(w, h, px))
        let st = MemoryStorage(["manifest.xml": Data(manifest.utf8), "bg.png": png, "d/0.png": png, "d/1.png": png])
        let bin = try WatchfaceCompiler.build(from: st)
        let out = MemoryStorage()
        try WatchfaceCompiler.unpack(bin, to: out)
        XCTAssertNotNil(out.files["manifest.xml"])
        let bin2 = try WatchfaceCompiler.build(from: out)
        XCTAssertEqual(bin, bin2)
    }

    /// Назва-переклад у заголовку (Band 11): збирається, розпаковується в HeaderName і збирається знову тим самим файлом
    func testHeaderTranslationNameRoundtrip() throws {
        let manifest = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Watchface id="123456789" name="@Translation_100663296" hdr4="0x10004" hdr10="0x903" hdr14="0x10000" hdr1e="0x2">
            <HeaderName>
                <Item language="en_US" str="Hello"/>
                <Item language="uk_UA" str="Привіт"/>
            </HeaderName>
            <Resources>
            </Resources>
            <Theme type="normal" name="main" bgColor="#000000">
            </Theme>
        </Watchface>
        """
        let bin = [UInt8](try WatchfaceCompiler.build(from: MemoryStorage(["manifest.xml": Data(manifest.utf8)])))
        XCTAssertEqual(bin.u32(0x68), 0xFFFF_FFFF)
        XCTAssertEqual(bin.u32(0x6C), 0x600_0000)
        XCTAssertEqual(Int(bin.u32(0x78)), 8 + 33 * 4 + 5 + 12)
        let out = MemoryStorage()
        try WatchfaceCompiler.unpack(Data(bin), to: out)
        let xml = String(decoding: out.files["manifest.xml"]!, as: UTF8.self)
        XCTAssertTrue(xml.contains("<HeaderName>"))
        XCTAssertTrue(xml.contains("language=\"uk_UA\" str=\"Привіт\""))
        XCTAssertEqual(Data(bin), try WatchfaceCompiler.build(from: out))
    }

    /// Назви стилів: за замовчуванням «Style N» / «AOD»; задана пишеться в запис теми; обрізка по межі символа.
    func testStyleNames() throws {
        func names(_ a: String, _ b2: String) throws -> [String] {
            let m = """
            <?xml version="1.0" encoding="UTF-8"?>
            <Watchface id="123456789" name="T"><Resources/>
            <Theme type="normal" name="\(a)" bgColor="#000000"/>
            <Theme type="AOD" bgColor="#000000"/>
            <Theme type="normal" name="\(b2)" bgColor="#000000"/></Watchface>
            """
            let bin = try WatchfaceCompiler.build(from: MemoryStorage(["manifest.xml": Data(m.utf8)]))
            let out = MemoryStorage()
            try WatchfaceCompiler.unpack(bin, to: out)
            let root = try XCTUnwrap(XML.parse([UInt8](try XCTUnwrap(out.files["manifest.xml"]))))
            return root.all("Theme").map { $0.string("name") ?? "" }
        }
        XCTAssertEqual(try names("", ""), ["Style 1", "AOD", "Style 2"])
        XCTAssertEqual(try names("Спорт", "OnlySteps"), ["Спорт", "AOD", "OnlySteps"])
        let long = try names(String(repeating: "я", count: 40), "x")[0]
        XCTAssertLessThanOrEqual(long.utf8.count, 64)
        XCTAssertEqual(long.count, 32)
    }

    /// Однакові за байтами блоки — один раз на весь файл (normal і AOD); Layout у кожній темі свій.
    func testSameBlocksSharedAcrossThemes() throws {
        let w = 120, h = 120
        var px = [UInt8](repeating: 255, count: w * h * 4)
        var seed: UInt32 = 5
        for i in stride(from: 0, to: px.count, by: 4) {
            for k in 0..<3 { seed = seed &* 1664525 &+ 1013904223; px[i + k] = UInt8(seed >> 24) }
        }
        let png = Data(PNG.encode(w, h, px))
        func bin(_ aod: Bool) throws -> [UInt8] {
            let m = """
            <?xml version="1.0" encoding="UTF-8"?>
            <Watchface id="123456789" name="Test"><Resources>
            <Image name="bg" src="bg.png" compressMethod="RLEReversed" format="RGB565" recolorEnable="false"/></Resources>
            <Theme type="normal" name="main" bgColor="#000000"><Layout ref="@bg" x="0" y="0"/></Theme>
            \(aod ? "<Theme type=\"AOD\" name=\"aod\" bgColor=\"#000000\"><Layout ref=\"@bg\" x=\"0\" y=\"0\"/></Theme>" : "")
            </Watchface>
            """
            return [UInt8](try WatchfaceCompiler.build(from: MemoryStorage(["manifest.xml": Data(m.utf8), "bg.png": png])))
        }
        let one = try bin(false), two = try bin(true)
        XCTAssertLessThan(two.count - one.count, 1000)
    }

    // MARK: Метрики

    func testMetricsCountsAndTable() {
        func n(_ c: MetricCategory) -> Int { MetricsCatalog.all.filter { $0.category == c }.count }
        XCTAssertEqual(MetricsCatalog.all.count, 205)
        XCTAssertEqual(n(.supported), 134); XCTAssertEqual(n(.luaOnly), 16); XCTAssertEqual(n(.unknown), 13)
        XCTAssertEqual(n(.unsupported), 34); XCTAssertEqual(n(.tableError), 8)
        XCTAssertFalse(MetricsCatalog.search("").contains { $0.category == .tableError })
        let table = Dictionary(FaceTables.sources.map { ($0.0, $0.1) }, uniquingKeysWith: { a, _ in a })
        for m in MetricsCatalog.all {
            if m.category == .tableError { XCTAssertNil(table[m.name], m.name) }
            else if m.name != "healthCalorie" { XCTAssertEqual(table[m.name], m.id, m.name) }
        }
        XCTAssertEqual(table["miscdateYestarday"], 0x1328); XCTAssertEqual(table["miscdateTomorrow"], 0x1330)
        XCTAssertTrue(MetricsCatalog.byName("healthBloodSugarValue")!.unreliable)
        XCTAssertFalse(MetricsCatalog.byName("timeHour")!.unreliable)
    }

    func testMetricsSearchAndSections() {
        XCTAssertTrue(MetricsCatalog.search("пульс").contains { $0.name.hasPrefix("healthHeartRate") })
        XCTAssertTrue(MetricsCatalog.search("0x1108").contains { $0.name == "timeHour" })
        XCTAssertTrue(MetricsCatalog.search("1108").contains { $0.name == "timeHour" })
        let w = MetricsCatalog.search("WEATHER")
        XCTAssertFalse(w.isEmpty)
        XCTAssertTrue(w.allSatisfy { $0.name.lowercased().contains("weather") || $0.group == "weather" })
        XCTAssertTrue(w.contains { $0.category == .luaOnly })
        let d = MetricsCatalog.sections(query: "", showUnknown: false, showUnsupported: false)
        XCTAssertEqual(d.first { $0.category == .supported }?.items.count, 134)
        XCTAssertEqual(d.first { $0.category == .luaOnly }?.items.count, 0)
        XCTAssertEqual(d.first { $0.category == .luaOnly }?.total, 16)
        XCTAssertEqual(d.first { $0.category == .unknown }?.items.count, 0)
        let all = MetricsCatalog.sections(query: "", showUnknown: true, showUnsupported: true)
        XCTAssertEqual(all.first { $0.category == .unknown }?.items.count, 13)
        XCTAssertEqual(all.first { $0.category == .unsupported }?.items.count, 34)
        XCTAssertTrue(MetricsCatalog.sections(query: "24H", showUnknown: false, showUnsupported: false)
            .contains { $0.category == .unsupported && $0.items.contains { $0.name == "timeHour24H" } })
    }

    /// Метрики з розділу «не підтримуються» й невідомий ID: імпорт зберігає ID, збирання назад — байт у байт.
    func testImportKeepsUnsupportedAndUnknownMetricIds() throws {
        let px = [UInt8](repeating: 200, count: 8 * 8 * 4)
        let png = Data(PNG.encode(8, 8, px))
        func item(_ n: String, _ src: String) -> String {
            "<DataItemImageNumber name=\"\(n)\" source=\"\(src)\" ref=\"@d\" totalDigits=\"2\" decimalDigits=\"0\" align=\"left\" leadingZero=\"false\" trailingZero=\"false\" renderRule=\"alwaysShow\" rotation=\"0\" decimalOffsetX=\"0\" space=\"0\"/>"
        }
        let m = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Watchface id="123456789" name="M"><Resources>
        <ImageArray name="d" compressMethod="RLEReversed" format="indexed8" recolorEnable="false"><Image src="a.png"/><Image src="a.png"/></ImageArray>
        \(item("n1", "timeHour24H"))
        \(item("n2", "1241"))
        </Resources>
        <Theme type="normal" name="x" bgColor="#000000"><Layout ref="@n1" x="0" y="0"/><Layout ref="@n2" x="0" y="20"/></Theme></Watchface>
        """
        let bin = try WatchfaceCompiler.build(from: MemoryStorage(["manifest.xml": Data(m.utf8), "a.png": png]))
        let out = MemoryStorage()
        try WatchfaceCompiler.unpack(bin, to: out)
        let text = String(decoding: try XCTUnwrap(out.files["manifest.xml"]), as: UTF8.self)
        XCTAssertTrue(text.contains("source=\"timeHour24H\""))
        XCTAssertTrue(text.contains("source=\"1241\""))
        XCTAssertEqual(MetricsCatalog.unknownIdHex("1241"), "0x1241")
        XCTAssertNil(MetricsCatalog.unknownIdHex("timeHour"))
        XCTAssertEqual(try WatchfaceCompiler.build(from: out), bin)
    }

    /// Кути з десятими («-130.9») і параметр поза 30...1000 переживають імпорт → збирання без змін
    func testPointerAnglesWithTenthsAndParamAreKept() throws {
        let png = Data(PNG.encode(8, 8, [UInt8](repeating: 200, count: 8 * 8 * 4)))
        let m = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Watchface id="123456789" name="P"><Resources>
        <Image name="h" src="a.png" compressMethod="RLEReversed" format="indexed8" recolorEnable="false"/>
        <DataItemPointer name="p" source="timeHour" ref="@h" param="0" renderRule="alwaysShow" pivotX="43" pivotY="43" angleStart="-130.9" angleRange="261.4"/>
        </Resources>
        <Theme type="normal" name="x" bgColor="#000000"><Layout ref="@p" x="0" y="0"/></Theme></Watchface>
        """
        let bin = try WatchfaceCompiler.build(from: MemoryStorage(["manifest.xml": Data(m.utf8), "a.png": png]))
        let out = MemoryStorage()
        try WatchfaceCompiler.unpack(bin, to: out)
        let text = String(decoding: try XCTUnwrap(out.files["manifest.xml"]), as: UTF8.self)
        XCTAssertTrue(text.contains("angleStart=\"-130.9\""))
        XCTAssertTrue(text.contains("angleRange=\"261.4\""))
        XCTAssertTrue(text.contains("param=\"0\""))
        XCTAssertEqual(try WatchfaceCompiler.build(from: out), bin)
    }

    /// Усі ARGB-зображення й масиви → палітра (to256): ≤256 кольорів — точно, інакше з округленням.
    func testFixImagesConvertsAll() throws {
        func img(_ colors: Int, _ seed: UInt32) -> Data {
            var px = [UInt8](repeating: 255, count: 40 * 40 * 4)
            var s = seed
            for i in 0..<(40 * 40) {
                s = s &* 1664525 &+ 1013904223
                let c = Int(s >> 16) % colors
                px[i * 4] = UInt8(truncatingIfNeeded: c * 7); px[i * 4 + 1] = UInt8(truncatingIfNeeded: c >> 4); px[i * 4 + 2] = UInt8(truncatingIfNeeded: c * 3)
            }
            return Data(PNG.encode(40, 40, px))
        }
        let m = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Watchface id="123456789" name="F"><Resources>
        <Image name="few" src="few.png" compressMethod="RLEReversed" format="RGBA32" recolorEnable="false"/>
        <Image name="many" src="many.png" compressMethod="RLEReversed" format="RGBA32" recolorEnable="false"/>
        <ImageArray name="arrOk" compressMethod="RLEReversed" format="RGBA32" recolorEnable="false"><Image src="few.png"/><Image src="few.png"/></ImageArray>
        </Resources><Theme type="normal" name="x" bgColor="#000000"><Layout ref="@few" x="0" y="0"/></Theme></Watchface>
        """
        let few = img(30, 1)
        let st = MemoryStorage(["manifest.xml": Data(m.utf8), "few.png": few, "many.png": img(1000, 2)])
        XCTAssertEqual(Band10.fixImages(st), 3)                        // усі три ресурси — у палітру
        XCTAssertEqual(PNG.decode([UInt8](try XCTUnwrap(st.files["few.png"])))?.rgba, PNG.decode([UInt8](few))?.rgba)   // ≤256 кольорів — точно
    }

    // MARK: to256 після оптимізації пам'яті

    /// Стара реалізація (6 масивів по 262 144 Int на виклик) — еталон: нова мусить давати ті самі байти
        func to256Reference(_ px: [UInt8], _ w: Int, _ h: Int) -> [UInt8] {
            let n = w * h
            guard n > 0, FaceCatalog.colorCount(px) > 256 else { return px }
            let bins = 1 << 18
            var count = [Int](repeating: 0, count: bins)
            var sr = count, sg = count, sb = count, sa = count
            var clear = false
            for i in 0..<n {
                let o = i * 4, a = Int(px[o + 3])
                if a < 8 { clear = true; continue }
                let k = Band10.key(px, o)
                count[k] += 1; sr[k] += Int(px[o]); sg[k] += Int(px[o + 1]); sb[k] += Int(px[o + 2]); sa[k] += a
            }
            var boxes: [[Int]] = [(0..<bins).filter { count[$0] > 0 }]
            let colors = clear ? 255 : 256
            while boxes.count < colors {
                var best = -1, bestScore = 0, bestCh = 0
                for (i, box) in boxes.enumerated() where box.count > 1 {
                    var lo = [99, 99, 99, 99], hi = [-1, -1, -1, -1], weight = 0
                    for k in box {
                        for c in 0..<4 { let v = Band10.ch(k, c); if v < lo[c] { lo[c] = v }; if v > hi[c] { hi[c] = v } }
                        weight += count[k]
                    }
                    var c0 = 0, span = -1
                    // альфа має 8 рівнів проти 32 у кольорів — зважуємо, щоб її різниця важила так само
                    for c in 0..<4 { let s = (hi[c] - lo[c]) * (c == 3 ? 4 : 1); if s > span { span = s; c0 = c } }
                    let score = span * weight
                    if score > bestScore { bestScore = score; best = i; bestCh = c0 }
                }
                guard best >= 0 else { break }
                let bc = bestCh
                let sorted = boxes[best].sorted { Band10.ch($0, bc) < Band10.ch($1, bc) }
                let total = sorted.reduce(0) { $0 + count[$1] }
                var acc = 0, cut = 1
                for (j, k) in sorted.enumerated() {
                    acc += count[k]
                    if acc * 2 >= total { cut = max(1, min(sorted.count - 1, j + 1)); break }
                }
                boxes[best] = Array(sorted[..<cut])
                boxes.append(Array(sorted[cut...]))
            }
            var map = [Int](repeating: 0, count: bins)
            var pal = [UInt8](repeating: 0, count: boxes.count * 4)
            for (i, box) in boxes.enumerated() {
                var r = 0, g = 0, b = 0, a = 0, weight = 0
                for k in box { r += sr[k]; g += sg[k]; b += sb[k]; a += sa[k]; weight += count[k]; map[k] = i }
                weight = max(weight, 1)
                pal[i * 4] = UInt8(r / weight); pal[i * 4 + 1] = UInt8(g / weight); pal[i * 4 + 2] = UInt8(b / weight); pal[i * 4 + 3] = UInt8(a / weight)
            }
            var out = [UInt8](repeating: 0, count: px.count)
            for i in 0..<n {
                let o = i * 4
                if px[o + 3] < 8 { continue }   // прозорий: 0,0,0,0
                let c = map[Band10.key(px, o)] * 4
                out[o] = pal[c]; out[o + 1] = pal[c + 1]; out[o + 2] = pal[c + 2]; out[o + 3] = pal[c + 3]
            }
            return out
        }

    func testTo256MatchesReferenceByteForByte() {
        for (w, h, seed) in [(120, 120, UInt32(1)), (200, 150, 2), (64, 64, 3), (37, 91, 4)] {
            var px = [UInt8](repeating: 0, count: w * h * 4)
            var s = seed
            for i in 0..<(w * h) {
                for k in 0..<4 { s = s &* 1664525 &+ 1013904223; px[i * 4 + k] = UInt8(s >> 24) }
                if i % 7 == 0 { px[i * 4 + 3] %= 8 }                  // трохи майже прозорих пікселів
            }
            XCTAssertEqual(Band10.to256(px, w, h), to256Reference(px, w, h), "\(w)x\(h)")
        }
    }

    /// Band 10: справжні ваги тексту браслета (перевірено на браслеті).
    func testBandFontRulesEffectiveWeights() {
        XCTAssertEqual(BandFontRules.effective(fontId: "misans", weight: "bold").weight, "regular")
        XCTAssertEqual(BandFontRules.effective(fontId: "misans", weight: "heavy").weight, "regular")
        XCTAssertEqual(BandFontRules.effective(fontId: "misans", weight: "demibold").weight, "demibold")
        XCTAssertTrue(BandFontRules.effective(fontId: "misans", weight: "semibold").broken)
        XCTAssertFalse(BandFontRules.effective(fontId: "misanslatin", weight: "semibold").broken)
        XCTAssertEqual(BandFontRules.workingWeights(fontId: "misans"), ["regular", "demibold"])
        XCTAssertEqual(BandFontRules.workingWeights(fontId: "notosans"), ["regular"])
    }

    /// Старий формат (версія 0, запис теми 0x58): після збереження циферблат знову відкривається й нічого не губить;
    /// відкривається й файл, який редактор раніше зберіг із версією 0 і записами 0xA0.
    func testOldFormatReopensAfterSave() throws {
        let manifest = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Watchface id="123456789" name="Old">
            <Resources><Image name="a" src="a.png" compressMethod="none" format="indexed8" recolorEnable="false"/></Resources>
            <Theme type="normal" name="main" bgColor="#000000" preview="@a"><Layout ref="@a" x="3" y="4"/></Theme>
            <Theme type="AOD" name="AOD" bgColor="#000000"><Layout ref="@a" x="5" y="6"/></Theme>
        </Watchface>
        """
        var px = [UInt8](repeating: 0, count: 8 * 6 * 4)
        for i in 0..<px.count { px[i] = i % 4 == 3 ? 255 : UInt8(i) }
        let modern = [UInt8](try WatchfaceCompiler.build(from: MemoryStorage(["manifest.xml": Data(manifest.utf8), "a.png": Data(PNG.encode(8, 6, px))])))
        var broken = modern
        put32(&broken, 4, 0)
        // справжній старий файл: записи тем по 0x58, усі зміщення менші на 2 × 0x48
        let cut: UInt32 = 2 * 0x48
        var old = [UInt8](modern[0..<(0xA8 + 0x58)])
        old += modern[(0xA8 + 0xA0)..<(0xA8 + 0xA0 + 0x58)]
        old += modern[(0xA8 + 2 * 0xA0)...]
        func move(_ o: Int) { let v = old.u32(o); if v != 0 { put32(&old, o, v - cut) } }
        put32(&old, 4, 0)
        move(0x20)
        for t in 0..<2 {
            let e = 0xA8 + 0x58 * t
            move(e + 4)
            for k in 0..<10 {
                move(e + 12 + 8 * k)
                let table = Int(old.u32(e + 12 + 8 * k))
                for i in 0..<Int(old.u32(e + 8 + 8 * k)) { move(table + 16 * i + 8) }
            }
        }
        for src in [old, broken] {
            let first = MemoryStorage()
            try WatchfaceCompiler.unpack(Data(src), to: first)
            let saved = try WatchfaceCompiler.build(from: first)
            XCTAssertEqual([UInt8](saved).u32(4), 0x10000)
            let again = MemoryStorage()
            try WatchfaceCompiler.unpack(saved, to: again)
            let m = String(decoding: again.files["manifest.xml"] ?? Data(), as: UTF8.self)
            XCTAssertTrue(m.contains("type=\"AOD\"") && m.contains("x=\"3\" y=\"4\"") && m.contains("x=\"5\" y=\"6\""))
            for (k, v) in first.files where k.hasSuffix(".png") { XCTAssertEqual(again.files[k], v) }
            XCTAssertEqual(try WatchfaceCompiler.build(from: again), saved)
        }
        // проєкт, збережений раніше з hdr4="0x0", теж збирається правильно
        let p = MemoryStorage()
        try WatchfaceCompiler.unpack(Data(modern), to: p)
        let xml = String(decoding: p.files["manifest.xml"] ?? Data(), as: UTF8.self).replacingOccurrences(of: "<Watchface ", with: "<Watchface hdr4=\"0x0\" ")
        p.files["manifest.xml"] = Data(xml.utf8)
        XCTAssertEqual([UInt8](try WatchfaceCompiler.build(from: p)), modern)
    }
}
