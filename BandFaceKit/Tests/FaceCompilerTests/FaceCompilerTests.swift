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
}
