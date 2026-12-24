// SPDX-License-Identifier: MIT
// Логіка редактора на симуляторі: створення, усі типи елементів, рендер, збирання й відкриття .bin.
import XCTest
import ImageIO
@testable import BandFace

@MainActor
final class FaceEditorTests: XCTestCase {
    func testCreateAddRenderCompile() throws {
        let store = ProjectStore()
        let p = store.create(name: "Test")
        defer { store.delete(p) }
        let c = (106, 260)
        // новий циферблат — дві картинкові цифри (BigWatch); додаємо згенеровані цифри, щоб перевірити перегенерацію
        XCTAssertEqual(p.layouts(0).count, 2)
        p.edit { ElementFactory.addDigits($0, source: "dateDay", gen: Generator(kind: .digits, color: "#4DE1FF", fontSize: 34, weight: 700, style: "rounded"), theme: 0, center: c) }
        p.edit { ElementFactory.addPointer($0, source: "timeMinute", gen: Generator(kind: .pointer, color: "#FFFFFF", width: 6, length: 80), theme: 0, center: c) }
        p.edit { ElementFactory.addArc($0, source: "systemStatusBattery", gen: Generator(kind: .arc, color: "#30B455", bgColor: "#3A3A3C", radius: 60, width: 10), theme: 0, center: c) }
        p.edit { ElementFactory.addLine($0, source: "healthStepProgress", gen: Generator(kind: .line, color: "#0A6CF0", bgColor: "#3A3A3C", width: 8, length: 140), theme: 0, center: c) }
        let img = AssetFactory.ring(radius: 20, width: 4, color: "#FF0000")
        p.edit { ElementFactory.addImage($0, img, theme: 0, center: c) }
        p.edit { ElementFactory.addAnimation($0, [img, img], interval: 100, theme: 0, center: c) }
        XCTAssertEqual(p.layouts(0).count, 8)
        let (ui, boxes) = FaceRenderer(p).render(theme: 0)
        XCTAssertEqual(boxes.count, 8)
        XCTAssertEqual(ui.size.width, 212)
        let (bin, warnings) = try p.compile()
        XCTAssertTrue(warnings.isEmpty, "\(warnings)")
        // відкриваємо зібране як новий проєкт і збираємо знову — те саме (порядок ресурсів збігається з порядком компілятора)
        let q = try store.importBin(bin, name: "back")
        defer { store.delete(q) }
        let bin2 = try q.compile().0
        XCTAssertEqual(bin2, bin)
        // друге коло розпакування/збирання стабільне завжди
        let q2 = try store.importBin(bin2, name: "back2")
        defer { store.delete(q2) }
        XCTAssertEqual(try q2.compile().0, bin2)
        // перегенерація, дублювання, видалення, відкат
        let digits = p.layouts(0)[2]
        let name = p.resource(ref: digits.string("ref"))!.string("name")!
        var g = p.meta.generators[name]!; g.fontSize = 30; g.style = "condensed"
        p.edit { ElementFactory.regenerate($0, element: name, gen: g) }
        p.edit { ElementFactory.duplicate($0, layout: digits, theme: 0) }
        XCTAssertEqual(p.layouts(0).count, 9)
        p.edit { ElementFactory.delete($0, layout: p.layouts(0).last!, theme: 0) }
        XCTAssertEqual(p.layouts(0).count, 8)
        p.undo()
        XCTAssertEqual(p.layouts(0).count, 9)
        _ = try p.compile()
        // збережений на диск проєкт відкривається знову
        let r = FaceProject.load(folder: p.folder)!
        XCTAssertEqual(r.manifestBytes, p.manifestBytes)
        XCTAssertEqual(r.files, p.files)
        XCTAssertEqual(try r.compile().0, try p.compile().0)
        // стилі: копія стилю й AOD до неї не додають файлів; порядок тем — стиль, [AOD], стиль, AOD
        let files = p.files.count
        var s2 = 0, a2 = 0
        p.edit { s2 = ElementFactory.addStyle($0, copyOf: 0) }
        p.edit { a2 = ElementFactory.addAod($0, style: s2) }
        XCTAssertEqual(p.files.count, files)
        XCTAssertEqual(p.styleThemes.count, 2)
        XCTAssertEqual(p.aodTheme(forStyle: s2), a2)
        XCTAssertEqual(p.styleNumber(of: a2), 2)
        p.edit { ElementFactory.deleteStyle($0, style: s2) }
        XCTAssertEqual(p.files.count, files)          // спільні картинки лишилися
        XCTAssertEqual(p.styleThemes.count, 1)
        _ = try p.compile()
        // і через шлях із символьним посиланням (на iOS /var -> /private/var)
        let link = FileManager.default.temporaryDirectory.appendingPathComponent("link-\(UUID().uuidString)")
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: p.folder)
        defer { try? FileManager.default.removeItem(at: link) }
        let viaLink = FaceProject.load(folder: link)!
        XCTAssertEqual(Set(viaLink.files.keys), Set(p.files.keys))
    }

    func testOpenBundledFaces() throws {
        let store = ProjectStore()
        let urls = Bundle(for: FaceEditorTests.self).urls(forResourcesWithExtension: "bin", subdirectory: nil) ?? []
        XCTAssertFalse(urls.isEmpty)
        for u in urls {
            let data = try Data(contentsOf: u)
            let p = try store.importBin(data, name: u.lastPathComponent)
            let (_, boxes) = FaceRenderer(p).render(theme: 0)
            XCTAssertFalse(boxes.isEmpty, u.lastPathComponent)
            // кроки в BigWatch/WhatTime: align="center", x=106 — число має стояти по центру екрана
            for b in boxes where p.resource(ref: b.layout.string("ref"))?.string("source") == "healthStepCount" {
                XCTAssertEqual(b.rect.midX, 106, accuracy: 0.5, u.lastPathComponent)
            }
            let bin = try p.compile().0
            XCTAssertTrue(bin.count > 0)
            // після перезапуску застосунку (читання з диска) картинки на місці й збирається те саме
            let r = FaceProject.load(folder: p.folder)!
            XCTAssertEqual(Set(r.files.keys), Set(p.files.keys), u.lastPathComponent)
            XCTAssertEqual(try r.compile().0, bin, u.lastPathComponent)
            store.delete(p)
        }
    }

    /// Превʼю з ресурсів (для BandFace) і превʼю для браслета, яке редактор малює при збиранні.
    func testPreviews() throws {
        let store = ProjectStore()
        let u = try XCTUnwrap(Bundle(for: FaceEditorTests.self).url(forResource: "BigWatch_UA", withExtension: "bin"))
        let data = try Data(contentsOf: u)
        let shots = try XCTUnwrap(DispatchQueue.global().sync { FacePreviews.get(for: data) })   // малювання не на головному потоці
        XCTAssertNotNil(shots.alwaysOn)
        XCTAssertNil(shots.gif)
        let h = try XCTUnwrap(shots.main.cgImage?.height)
        XCTAssertEqual(Double(h), Double(FacePreviews.scale * 520), accuracy: 1)
        // ті самі об'єкти для всіх розділів
        XCTAssertTrue(FacePreviews.cached(for: data)?.main === shots.main)
        // анімація WhatTime — GIF до 500 КБ
        let wt = try Data(contentsOf: XCTUnwrap(Bundle(for: FaceEditorTests.self).url(forResource: "WhatTime_UA", withExtension: "bin")))
        let gif = try XCTUnwrap(DispatchQueue.global().sync { FacePreviews.get(for: wt) }?.gif)
        XCTAssertLessThan(gif.count, 500_000)
        // та сама анімація для екрана браслета
        let small = try XCTUnwrap(DispatchQueue.global().sync { FacePreviews.bandAnimation(gif) })
        XCTAssertLessThan(small.count, 200_000)
        let source = try XCTUnwrap(CGImageSourceCreateWithData(small as CFData, nil))
        XCTAssertGreaterThan(CGImageSourceGetCount(source), 1)
        XCTAssertEqual(CGImageSourceCreateImageAtIndex(source, 0, nil)?.width, 212)

        // новий циферблат: превʼю 134×328 з'являється при збиранні
        let p = store.create(name: "Preview")
        defer { store.delete(p) }
        let (root, files) = try FaceProject.unpack(try p.compile().0)
        let ref = try XCTUnwrap(root.first("Theme")?.string("preview"))
        let img = try XCTUnwrap(root.first("Resources")?.elements.first { "@" + ($0.string("name") ?? "") == ref })
        let png = try XCTUnwrap(files[img.string("src") ?? ""].flatMap { UIImage(data: $0)?.cgImage })
        XCTAssertEqual(png.width, 134)
        XCTAssertEqual(png.height, 328)

        // копія з магазину: новий ID; після зміни старе превʼю замінюється, кількість ресурсів та сама
        let c = try store.importBin(data, name: "BigWatch", asCopy: true)
        defer { store.delete(c) }
        XCTAssertNotEqual(c.root.string("id"), try FaceProject.unpack(data).0.string("id"))
        XCTAssertEqual(try c.compile().0.count > 0, true)
        let before = c.resources.elements.count
        let withoutPreview = c.themes.filter { !$0.has("preview") }.count
        c.edit { $0.theme(0)?.set("bgColor", "#102030") }
        let (root2, files2) = try FaceProject.unpack(try c.compile().0)
        // старе превʼю замінено (не додано поруч); теми без превʼю в імпортованому циферблаті лишаються без превʼю
        XCTAssertEqual(root2.first("Resources")?.elements.count, before)
        XCTAssertEqual(root2.all("Theme").filter { !$0.has("preview") }.count, withoutPreview)
        for t in root2.all("Theme") where t.has("preview") {
            let r = try XCTUnwrap(t.string("preview"))
            let e = try XCTUnwrap(root2.first("Resources")?.elements.first { "@" + ($0.string("name") ?? "") == r })
            XCTAssertEqual(e.string("format"), "indexed8")
            XCTAssertEqual(files2[e.string("src") ?? ""].flatMap { UIImage(data: $0)?.cgImage?.width }, 134)
        }
    }

    /// Кольорові варіанти: таблиці, варіанти цифр, збирання й розпакування назад.
    func testColorVariants() throws {
        let store = ProjectStore()
        let p = store.create(name: "Colors")
        defer { store.delete(p) }
        // як у старому стартовому циферблаті: згенеровані години й дата (після двох картинкових цифр BigWatch)
        p.edit { ElementFactory.addDigits($0, source: "timeHour", gen: Generator(kind: .digits, color: "#FFFFFF", fontSize: 66, weight: 800, style: "rounded"), theme: 0, center: (106, 120)) }
        p.edit { ElementFactory.addDigits($0, source: "dateDay", gen: Generator(kind: .digits, color: "#4DE1FF", fontSize: 34, weight: 700, style: "rounded"), theme: 0, center: (106, 280)) }
        p.edit { ColorVariants.enable($0, base: "#FFFFFF", first: "#FF9500") }
        XCTAssertEqual(ColorVariants.colors(p), ["#FFFFFF", "#FF9500"])
        let hours = try XCTUnwrap(p.resource(ref: p.layouts(0)[2].string("ref")))
        XCTAssertEqual(ColorVariants.availability(p, element: hours), .generator)
        p.edit { ColorVariants.set($0, element: hours, on: true) }
        XCTAssertTrue(ColorVariants.isOn(p, element: hours))
        p.edit { ColorVariants.setColors($0, style: 0, ["#FFFFFF", "#FF9500", "#30B455"]) }
        let arr = try XCTUnwrap(p.resource(ref: hours.string("ref")))
        XCTAssertEqual(ColorVariants.variants(p, of: arr).count, 2)
        // дата тут — згенеровані цифри, тож для неї варіанти теж доступні (недоступний лише текст браслета DataItemText)
        let date = try XCTUnwrap(p.resource(ref: p.layouts(0)[3].string("ref")))
        XCTAssertEqual(ColorVariants.availability(p, element: date), .generator)
        // збирання без помилок і розпакування назад з тими самими варіантами
        let bin = try p.compile().0
        let (root, files) = try FaceProject.unpack(bin)
        XCTAssertNotNil(root.string("colorGroupTable"))
        // компілятор перейменовує ресурси (ImageArray_0_3000000…), тож групуємо зібрані масиви за новим ім'ям
        let arrays = (root.first("Resources")?.elements ?? []).filter { $0.tag == "ImageArray" && $0.string("colorGroup") != nil }
        let groups = Dictionary(grouping: arrays) { $0.string("name") ?? "" }
        XCTAssertFalse(groups.isEmpty)
        var differing = 0
        for (gname, same) in groups {
            XCTAssertEqual(same.count, 3, gname)
            // у варіантах справді інші кадри, а не копія основних
            let firstFrames = same.compactMap { $0.first("Image")?.string("src").flatMap { files[$0] } }
            XCTAssertEqual(firstFrames.count, 3, gname)
            if Set(firstFrames).count == 3 { differing += 1 }
        }
        // кадри різні лише в елементів з увімкненими варіантами (години); решта несуть копії для всіх кольорів
        XCTAssertGreaterThanOrEqual(differing, 1)
        // вимкнення прибирає все
        p.edit { ColorVariants.disable($0) }
        XCTAssertTrue(ColorVariants.variants(p, of: arr).isEmpty)
        XCTAssertNil(p.root.string("colorGroupTable"))
    }

    /// У кожного стилю свій список кольорів; таблиця циферблата — їх об'єднання
    func testColorVariantsPerStyle() throws {
        let store = ProjectStore()
        let p = store.create(name: "StyleColors")
        defer { store.delete(p) }
        p.edit { ColorVariants.enable($0, base: "#FFFFFF", first: "#FF9500") }
        var s2 = 0
        p.edit { s2 = ElementFactory.addStyle($0, copyOf: nil) }
        XCTAssertEqual(ColorVariants.colors(p, style: s2), ["#FFFFFF", "#FF9500"])
        p.edit { ColorVariants.setColors($0, style: 0, ["#FFFFFF", "#FF9500", "#30B455"]) }
        XCTAssertEqual(ColorVariants.colors(p, style: 0), ["#FFFFFF", "#FF9500", "#30B455"])
        XCTAssertEqual(ColorVariants.colors(p, style: s2), ["#FFFFFF", "#FF9500"])
        XCTAssertEqual(ColorVariants.colors(p), ["#FFFFFF", "#FF9500", "#30B455"])
        // колір, який лишився лише в одного стилю, лишається в таблиці
        p.edit { ColorVariants.setColors($0, style: s2, ["#FFFFFF"]) }
        XCTAssertEqual(ColorVariants.colors(p, style: s2), ["#FFFFFF"])
        XCTAssertEqual(ColorVariants.colors(p).count, 3)
        // колір, який більше не потрібен жодному стилю, зникає з таблиці
        p.edit { ColorVariants.setColors($0, style: 0, ["#FFFFFF", "#30B455"]) }
        XCTAssertEqual(ColorVariants.colors(p), ["#FFFFFF", "#30B455"])
        XCTAssertNoThrow(try p.compile())
    }
}
