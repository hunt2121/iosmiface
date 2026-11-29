// SPDX-License-Identifier: MIT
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
        XCTAssertEqual(n(.supported), 138); XCTAssertEqual(n(.luaOnly), 16); XCTAssertEqual(n(.unknown), 13)
        XCTAssertEqual(n(.unsupported), 30); XCTAssertEqual(n(.tableError), 8)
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
        XCTAssertEqual(d.first { $0.category == .supported }?.items.count, 138)
        XCTAssertEqual(d.first { $0.category == .luaOnly }?.items.count, 0)
        XCTAssertEqual(d.first { $0.category == .luaOnly }?.total, 16)
        XCTAssertEqual(d.first { $0.category == .unknown }?.items.count, 0)
        let all = MetricsCatalog.sections(query: "", showUnknown: true, showUnsupported: true)
        XCTAssertEqual(all.first { $0.category == .unknown }?.items.count, 13)
        XCTAssertEqual(all.first { $0.category == .unsupported }?.items.count, 30)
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

    /// ARGB → палітра лише коли без втрат: ≤256 кольорів → indexed8 з тими самими пікселями; >256 → лишається як є;
    /// масив — лише якщо так для всіх кадрів.
    func testFixImagesConvertsOnlyLossless() throws {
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
        <ImageArray name="arrMixed" compressMethod="RLEReversed" format="RGBA32" recolorEnable="false"><Image src="few.png"/><Image src="many.png"/></ImageArray>
        </Resources><Theme type="normal" name="x" bgColor="#000000"><Layout ref="@few" x="0" y="0"/></Theme></Watchface>
        """
        let many = img(1000, 2), few = img(30, 1)
        let st = MemoryStorage(["manifest.xml": Data(m.utf8), "few.png": few, "many.png": many])
        XCTAssertEqual(Band10.fixImages(st), 2)                        // few і arrOk
        let root = try XCTUnwrap(XML.parse([UInt8](try XCTUnwrap(st.files["manifest.xml"]))))
        func fmt(_ n: String) -> String? { root.first("Resources")?.elements.first { $0.string("name") == n }?.string("format") }
        XCTAssertEqual(fmt("few"), "indexed8"); XCTAssertEqual(fmt("arrOk"), "indexed8")
        XCTAssertEqual(fmt("many"), "RGBA32"); XCTAssertEqual(fmt("arrMixed"), "RGBA32")   // втрата — лишаємо оригінал
        XCTAssertEqual(st.files["many.png"], many)
        XCTAssertEqual(PNG.decode([UInt8](try XCTUnwrap(st.files["few.png"])))?.rgba, PNG.decode([UInt8](few))?.rgba)
    }
}
