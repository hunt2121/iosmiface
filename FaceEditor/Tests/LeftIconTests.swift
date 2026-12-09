import XCTest
@testable import BandFace
import FaceCompiler

final class LeftIconTests: XCTestCase {
    private func project() -> FaceProject {
        let root = XNode("Watchface")
        root.set("id", "1").set("name", "t")
        root.add("Resources")
        root.add("Theme").set("type", "normal").set("name", "").set("bgColor", "#000000")
        return FaceProject(id: "left-icon-test", folder: FileManager.default.temporaryDirectory.appendingPathComponent("left-icon-test"), root: root, files: [:], meta: ProjectMeta())
    }

    private func number(_ p: FaceProject, align: String) -> XNode {
        ElementFactory.addDigits(p, source: "healthHeartRate", gen: Generator(kind: .digits, color: "#FFFFFF", fontSize: 40, weight: 700, style: "rounded"), theme: 0, center: (106, 200))
        let n = p.resources.all("DataItemImageNumber")[0]
        n.set("totalDigits", int: 3).set("leadingZero", bool: false).set("align", align)
        return n
    }

    private func icon() -> RGBAImage {
        AssetFactory.render(20, 18) { ctx in ctx.setFillColor(AssetFactory.color("#FF453A").cgColor); ctx.fill(CGRect(x: 0, y: 0, width: 20, height: 18)) }
    }

    func testCenterGroupShiftsNumberAndAddsTiles() {
        let p = project(); let n = number(p, align: "center")
        let l = ElementFactory.layouts(of: n, in: p)[0]
        let x0 = Int(l.int("x"))
        LeftIcon.setImage(p, n, icon())
        LeftIcon.setShow(p, n, true)
        XCTAssertEqual(Int(l.int("x")), x0 + (20 + 6) / 2)
        let v = p.resources.all("DataItemImageValues")
        XCTAssertEqual(v.count, 1)
        XCTAssertEqual(v[0].all("Param").map { Int($0.int("value")) }, [0, 10, 100])
        XCTAssertEqual(p.resource(ref: v[0].string("ref"))?.all("Image").count, 3)
        // вимкнення повертає число на місце й прибирає створені елементи
        LeftIcon.setShow(p, n, false)
        XCTAssertEqual(Int(l.int("x")), x0)
        XCTAssertTrue(p.resources.all("DataItemImageValues").isEmpty)
    }

    func testIconMovesWithNumber() {
        let p = project(); let n = number(p, align: "left")
        LeftIcon.setImage(p, n, icon())
        LeftIcon.setShow(p, n, true)
        let l = ElementFactory.layouts(of: n, in: p)[0]
        let icons = LeftIcon.iconLayouts(p, l)
        XCTAssertEqual(icons.count, 1)
        XCTAssertTrue(LeftIcon.ownerLayout(p, icons[0]) === l)
        let (x0, y0, ix, iy) = (Int(l.int("x")), Int(l.int("y")), Int(icons[0].int("x")), Int(icons[0].int("y")))
        LeftIcon.move(p, l, dx: 7, dy: -4)
        XCTAssertEqual(Int(l.int("x")), x0 + 7); XCTAssertEqual(Int(l.int("y")), y0 - 4)
        XCTAssertEqual(Int(icons[0].int("x")), ix + 7); XCTAssertEqual(Int(icons[0].int("y")), iy - 4)
    }

    func testLeftAlignedIsStaticImage() {
        let p = project(); let n = number(p, align: "left")
        LeftIcon.setImage(p, n, icon())
        LeftIcon.setShow(p, n, true)
        XCTAssertTrue(p.resources.all("DataItemImageValues").isEmpty)
        let built = p.meta.extras[n.string("name") ?? ""]?.built ?? []
        XCTAssertEqual(built.count, 1)
    }

    func testSignFramesPadMinusBeforeDot() {
        let p = project(); let n = number(p, align: "left")
        // набір зі своїх картинок: без генератора й без кадрів 10–11
        p.meta.generators[n.string("name") ?? ""] = nil
        DigitSigns.set(p, n, index: 11, image: icon())
        XCTAssertEqual(p.resource(ref: n.string("ref"))?.all("Image").count, 12)
    }
}
