// SPDX-License-Identifier: LicenseRef-BandFace
// Малює тему циферблата так, як її покаже браслет (з пробними даними), і повертає рамки шарів для вибору й перетягування.

import UIKit
import FaceCompiler

struct LayerBox {
    let layout: XNode
    let rect: CGRect
}

final class FaceRenderer {
    let p: FaceProject
    var live = false
    /// Час анімації, с: який кадр показує кожен Sprite (0 — перший кадр)
    var time: Double = 0
    /// Тимчасові позиції шарів під час перетягування (без зміни маніфесту)
    var overrides: [ObjectIdentifier: CGPoint] = [:]
    /// Лише рамки шарів, без малювання (інспектор, вирівнювання)
    private var measureOnly = false
    /// Для виміру слота повернутого числа: малювати без повороту
    private var ignoreRotation = false

    /// Кольоровий варіант циферблата: 0 — основний, далі за colorGroupTable
    var colorVariant = 0
    /// Мова, яку «має» браслет (для циферблатів на Lua): мова застосунку
    var language = Bundle.main.preferredLocalizations.first ?? "en"
    /// Значення для перегляду замість збережених у проєкті (знімки з іншим часом)
    var demo: DemoValues?
    /// Стани для знімків: Bluetooth від'єднано, низький заряд (15 %)
    var bluetoothOff = false
    var lowBattery = false
    /// Який віджет показати в слоті (назва слота → номер віджета); без запису — як у редакторі
    var slotChoice: [String: Int] = [:]

    init(_ p: FaceProject) { self.p = p }

    /// Ресурс за посиланням; для картинок — версія вибраного кольорового варіанта, якщо вона є
    func pick(_ ref: String?) -> XNode? {
        guard let base = p.resource(ref: ref) else { return nil }
        guard colorVariant > 0, base.tag == "Image" || base.tag == "ImageArray" else { return base }
        return ColorVariants.variant(p, of: base, index: colorVariant) ?? base
    }

    // MARK: Картинки

    /// Картинка проєкту; розпаковані картинки спільні для всіх рендерів проєкту (полотно, інспектор, мініатюри)
    /// і скидаються лише для змінених файлів
    func image(_ src: String?) -> CGImage? {
        guard let src else { return nil }
        let path = MemoryStorage.normalizedPath(src)
        return p.images.get(path) {
            guard let d = p.file(path), let png = PNG.decode([UInt8](d)) else { return nil }
            return RGBAImage(w: png.w, h: png.h, px: png.rgba).cgImage
        }
    }

    func frames(_ arr: XNode?) -> [CGImage] {
        guard let arr else { return [] }
        let tint = recolor(arr)
        if arr.tag == "Image" { return image(arr.string("src"), tint: tint).map { [$0] } ?? [] }
        return arr.all("Image").compactMap { image($0.string("src"), tint: tint) }
    }

    /// Перефарбування браслетом (recolorTable): колір вибраного варіанта для картинок з recolorEnable="true"
    private func recolor(_ node: XNode) -> String? {
        guard colorVariant > 0, node.string("recolorEnable") == "true", let raw = p.root.string("recolorTable") else { return nil }
        let list = raw.split(separator: ",").map { ColorVariants.normalize(String($0)) }
        return colorVariant < list.count && !list[colorVariant].isEmpty ? list[colorVariant] : nil
    }

    /// Картинка, помножена на колір (біла стає кольоровою; прозорість зберігається)
    private func image(_ src: String?, tint hex: String?) -> CGImage? {
        guard let hex else { return image(src) }
        guard let src else { return nil }
        let path = MemoryStorage.normalizedPath(src) + "#tint" + hex
        return p.images.get(path) {
            guard let d = p.file(MemoryStorage.normalizedPath(src)), let png = PNG.decode([UInt8](d)) else { return nil }
            let c = AssetFactory.color(hex)
            var r: CGFloat = 0, g: CGFloat = 0, b: CGFloat = 0, a: CGFloat = 0
            c.getRed(&r, green: &g, blue: &b, alpha: &a)
            var px = png.rgba
            var i = 0
            while i < px.count {
                px[i] = UInt8((CGFloat(px[i]) * r).rounded())
                px[i + 1] = UInt8((CGFloat(px[i + 1]) * g).rounded())
                px[i + 2] = UInt8((CGFloat(px[i + 2]) * b).rounded())
                i += 4
            }
            return RGBAImage(w: png.w, h: png.h, px: px).cgImage
        }
    }

    // MARK: Малювання

    /// Тема на полотні розміру пристрою. `layers` — лише шари з цими номерами (для перегляду з анімацією:
    /// шари під нею й над нею малюються окремо); `opaque: false` — без фону теми (прозоре полотно).
    func render(theme: Int, scale: CGFloat = 1, layers: ((Int) -> Bool)? = nil, opaque: Bool = true) -> (UIImage, [LayerBox]) {
        let dev = p.meta.device
        let size = CGSize(width: dev.width, height: dev.height)
        var boxes: [LayerBox] = []
        let fmt = UIGraphicsImageRendererFormat()
        fmt.scale = scale
        fmt.opaque = opaque
        let img = UIGraphicsImageRenderer(size: size, format: fmt).image { ctx in
            let c = ctx.cgContext
            // пікселі браслета збільшуються плавно (полотно, перегляд, превʼю в BandFace)
            c.interpolationQuality = .high
            if opaque {
                let bg = p.theme(theme)?.string("bgColor") ?? "#000000"
                c.setFillColor(AssetFactory.color(bg).cgColor)
                c.fill(CGRect(origin: .zero, size: size))
            }
            for (i, l) in p.layouts(theme).enumerated() where layers?(i) ?? true {
                let o = overrides[ObjectIdentifier(l)]
                let x = o?.x ?? CGFloat(l.int("x")), y = o?.y ?? CGFloat(l.int("y"))
                let r = draw(pick(l.string("ref")), at: CGPoint(x: x, y: y), in: c, depth: 0)
                boxes.append(LayerBox(layout: l, rect: r ?? CGRect(x: x, y: y, width: 16, height: 16)))
            }
        }
        return (img, boxes)
    }

    // MARK: Код на Lua

    /// Екран, який малює код циферблата. Малюється в пікселях браслета, як і картинки, далі збільшується разом з ними.
    private func drawLua(_ res: XNode, _ o: CGPoint, _ c: CGContext) -> CGRect? {
        guard Self.isLua(res) else { return nil }
        let size = CGSize(width: p.meta.device.width, height: p.meta.device.height)
        let r = CGRect(origin: o, size: size)
        if measureOnly { return r }
        let out = runLua(res)
        if let out, !out.items.isEmpty {
            // живий час дає щоразу новий вигляд: його не зберігаємо
            let img = live ? luaImage(out.items, size) : p.images.get("#lua" + out.key) { luaImage(out.items, size) }
            if let img { put(img, r, c) }
        } else if let img = luaFallback(res) { put(img, r, c) }
        return r
    }

    static func isLua(_ res: XNode) -> Bool { res.string("filename")?.hasSuffix(".lua") == true }

    private func runLua(_ res: XNode, sample: [String: Int] = [:]) -> (items: [LuaPreview.Item], key: String)? {
        LuaPreview.run(MemoryStorage.normalizedPath(res.string("filename") ?? ""), files: p.files, width: p.meta.device.width, height: p.meta.device.height,
                       color: colorVariant, language: language) { sample[$0] ?? value(res: $0) }
    }

    /// Мови циферблата на Lua з кількома мовами в одному файлі: ті з `codes`, якими він виглядає інакше, ніж англійською
    /// (порівнюються всі дні тижня, місяці, стани погоди й AM/PM: від мови може залежати будь-який елемент), і сама англійська. Порожньо — мова на вигляд не впливає
    func luaLanguages(_ codes: [String]) -> [String] {
        let screens = p.themes.indices.flatMap { p.layouts($0) }.compactMap { p.resource(ref: $0.string("ref")) }.filter { $0.tag == "File" && Self.isLua($0) }
        // у кожному знімку все інше: 21 стан погоди разом із 7 днями й 12 місяцями
        let weather = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 13, 14, 15, 16, 18, 19, 20, 29, 53, 99]
        func looks(_ code: String, _ n: Int) -> [String?] {
            language = code
            let sample = ["dateWeek": n % 7, "dateMonth": n % 12 + 1, "weatherCurrentWeather": weather[n], "miscIsPM": n % 2, "miscIs24H": 0]
            return screens.map { runLua($0, sample: sample)?.key }
        }
        let was = language
        defer { language = was }
        // без читання мови браслета мова одна: далі не перевіряємо
        guard !screens.isEmpty, p.files.contains(where: { $0.key.hasSuffix(".lua") && $0.value.range(of: Data("persist".utf8)) != nil }) else { return [] }
        let english = weather.indices.map { looks("en", $0) }
        let own = codes.filter { c in c != "en" && weather.indices.contains { looks(c, $0) != english[$0] } }
        return own.isEmpty ? [] : ["en"] + own
    }

    /// Код не вдалося показати, а крім нього в стилі нічого немає: готова картинка стилю з файла
    private func luaFallback(_ res: XNode) -> CGImage? {
        let ref = "@" + (res.string("name") ?? "")
        guard let n = p.themes.indices.first(where: { p.layouts($0).contains { $0.string("ref") == ref } }),
              p.layouts(n).allSatisfy({ p.resource(ref: $0.string("ref"))?.tag == "File" }) else { return nil }
        return image(p.resource(ref: p.theme(n)?.string("preview"))?.string("src"))
    }

    private func luaImage(_ items: [LuaPreview.Item], _ size: CGSize) -> CGImage? {
        let fmt = UIGraphicsImageRendererFormat()
        fmt.scale = 1
        fmt.opaque = false
        func color(_ v: Int, _ opa: Int) -> CGColor {
            UIColor(red: CGFloat(v >> 16 & 255) / 255, green: CGFloat(v >> 8 & 255) / 255, blue: CGFloat(v & 255) / 255, alpha: CGFloat(opa) / 255).cgColor
        }
        func path(_ r: CGRect, _ radius: Int) -> CGPath {
            let k = max(0, min(CGFloat(radius), min(r.width, r.height) / 2))
            return CGPath(roundedRect: r, cornerWidth: k, cornerHeight: k, transform: nil)
        }
        return UIGraphicsImageRenderer(size: size, format: fmt).image { ctx in
            let c = ctx.cgContext
            c.interpolationQuality = .high
            for item in items {
                switch item {
                case .clip(let x, let y, let w, let h, let radius):
                    c.saveGState()
                    let r = CGRect(x: x, y: y, width: max(0, w), height: max(0, h))
                    if radius > 0, w > 0, h > 0 { c.addPath(path(r, radius)); c.clip() } else { c.clip(to: r) }
                case .end: c.restoreGState()
                case .box(let b) where b.w > 0 && b.h > 0:
                    let r = CGRect(x: b.x, y: b.y, width: b.w, height: b.h)
                    if b.opa > 0 { c.setFillColor(color(b.color, b.opa)); c.addPath(path(r, b.radius)); c.fillPath() }
                    if b.border > 0, b.borderOpa > 0 {
                        c.setFillColor(color(b.borderColor, b.borderOpa))
                        c.addPath(path(r, b.radius))
                        let inner = r.insetBy(dx: CGFloat(b.border), dy: CGFloat(b.border))
                        if !inner.isNull, inner.width > 0, inner.height > 0 { c.addPath(path(inner, b.radius - b.border)) }
                        c.fillPath(using: .evenOdd)
                    }
                case .image(let i):
                    guard i.opa > 0, i.zoom > 0, let img = image(i.path) else { continue }
                    let r = CGRect(x: 0, y: 0, width: img.width, height: img.height)
                    c.saveGState()
                    c.translateBy(x: CGFloat(i.x + i.pivotX), y: CGFloat(i.y + i.pivotY))
                    if i.angle != 0 { c.rotate(by: CGFloat(i.angle) / 10 * .pi / 180) }
                    if i.zoom != 256 { c.scaleBy(x: CGFloat(i.zoom) / 256, y: CGFloat(i.zoom) / 256) }
                    c.translateBy(x: CGFloat(-i.pivotX), y: CGFloat(-i.pivotY))
                    if i.tintOpa > 0 {
                        c.setAlpha(CGFloat(i.opa) / 255)
                        c.beginTransparencyLayer(in: r, auxiliaryInfo: nil)
                        UIImage(cgImage: img).draw(in: r)
                        c.setBlendMode(.sourceAtop)
                        c.setFillColor(color(i.tint, i.tintOpa)); c.fill(r)
                        c.endTransparencyLayer()
                    } else { UIImage(cgImage: img).draw(in: r, blendMode: .normal, alpha: CGFloat(i.opa) / 255) }
                    c.restoreGState()
                case .label(let l):
                    let text = l.text as NSString
                    let attrs: [NSAttributedString.Key: Any] = [.font: Self.font(l.weight, size: CGFloat(l.size)), .foregroundColor: UIColor(cgColor: color(l.color, l.opa))]
                    let s = text.size(withAttributes: attrs)
                    text.draw(at: CGPoint(x: CGFloat(l.x) - s.width * CGFloat(l.alignX) / 2, y: CGFloat(l.y) - s.height * CGFloat(l.alignY) / 2), withAttributes: attrs)
                default: break
                }
            }
        }.cgImage
    }

    private func put(_ img: CGImage, _ r: CGRect, _ c: CGContext) {
        guard !measureOnly else { return }
        UIImage(cgImage: img).draw(in: r)
    }

    /// Рамки шарів теми без малювання — для інспектора й вирівнювання (у рази швидше за render)
    func boxes(theme: Int) -> [LayerBox] {
        measureOnly = true
        defer { measureOnly = false }
        guard let ctx = CGContext(data: nil, width: 1, height: 1, bitsPerComponent: 8, bytesPerRow: 4,
                                  space: CGColorSpaceCreateDeviceRGB(),
                                  bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return [] }
        UIGraphicsPushContext(ctx)
        defer { UIGraphicsPopContext() }
        return p.layouts(theme).map { l in
            let o = overrides[ObjectIdentifier(l)]
            let x = o?.x ?? CGFloat(l.int("x")), y = o?.y ?? CGFloat(l.int("y"))
            let r = draw(pick(l.string("ref")), at: CGPoint(x: x, y: y), in: ctx, depth: 0)
            return LayerBox(layout: l, rect: r ?? CGRect(x: x, y: y, width: 16, height: 16))
        }
    }

    /// Чи є видимі пікселі шару біля точки (у пікселях браслета). Для вибору дотиком: прозорі ділянки рамки
    /// (середина кільця дуги, поля картинки) не перекривають шари під ними.
    func opaque(_ l: XNode, near pt: CGPoint, radius: Int = 5) -> Bool {
        let n = radius * 2 + 1
        guard let ctx = CGContext(data: nil, width: n, height: n, bitsPerComponent: 8, bytesPerRow: n * 4,
                                  space: CGColorSpaceCreateDeviceRGB(),
                                  bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return true }
        // координати UIKit (0 — угорі), точка — в середині маленького полотна
        ctx.translateBy(x: 0, y: CGFloat(n)); ctx.scaleBy(x: 1, y: -1)
        ctx.translateBy(x: CGFloat(radius) - pt.x, y: CGFloat(radius) - pt.y)
        UIGraphicsPushContext(ctx)
        let o = overrides[ObjectIdentifier(l)]
        let x = o?.x ?? CGFloat(l.int("x")), y = o?.y ?? CGFloat(l.int("y"))
        draw(pick(l.string("ref")), at: CGPoint(x: x, y: y), in: ctx, depth: 0)
        UIGraphicsPopContext()
        guard let data = ctx.data else { return true }
        let px = data.bindMemory(to: UInt8.self, capacity: n * n * 4)
        for i in 0..<(n * n) where px[i * 4 + 3] > 24 { return true }
        return false
    }

    private func value(_ res: XNode) -> Int { value(res: res.string("source") ?? "") }

    /// Малює ресурс; повертає рамку.
    @discardableResult
    func draw(_ res: XNode?, at o: CGPoint, in c: CGContext, depth: Int) -> CGRect? {
        guard let res, depth < 6 else { return nil }
        // «Показувати: Та сама одиниця»: браслет ховає елемент, якщо одиниця його джерела не збігається з налаштуванням
        // (у превʼю одиниця температури — °C, тож ховаються джерела °F; перевірено на браслеті)
        if res.string("renderRule") == "hideWhenUnitMismatch", (res.string("source") ?? "").contains("Fahrenheit") { return nil }
        switch res.tag {
        case "Image":
            guard let img = image(res.string("src")) else { return nil }
            let r = CGRect(x: o.x, y: o.y, width: CGFloat(img.width), height: CGFloat(img.height))
            put(img, r, c); return r
        case "ImageArray":
            guard let img = frames(res).first else { return nil }
            let r = CGRect(x: o.x, y: o.y, width: CGFloat(img.width), height: CGFloat(img.height))
            put(img, r, c); return r
        case "Sprite":
            let fr = frames(pick(res.string("ref")))
            guard !fr.isEmpty else { return nil }
            let img = fr[Self.spriteFrame(res, count: fr.count, time: time)]
            let r = CGRect(x: o.x, y: o.y, width: CGFloat(img.width), height: CGFloat(img.height))
            put(img, r, c); return r
        case "File": return drawLua(res, o, c)
        case "DataItemImageNumber": return drawNumber(res, o, c)
        case "DataItemImageValues":
            let fr = frames(pick(res.string("ref")))
            guard !fr.isEmpty else { return nil }
            let params = res.all("Param").map { Int($0.int("value")) }
            let v = value(res)
            var idx = 0
            // без порогів (Param) браслет бере картинку за номером: значення 3 — картинка 3
            if params.isEmpty { idx = max(0, v) }
            for (i, t) in params.enumerated() where v >= t { idx = i }
            let img = fr[min(idx, fr.count - 1)]
            let r = CGRect(x: o.x, y: o.y, width: CGFloat(img.width), height: CGFloat(img.height))
            put(img, r, c); return r
        case "DataItemPointer": return drawPointer(res, o, c)
        case "DataItemArcProgressBar": return drawArc(res, o, c)
        case "DataItemLineProgressBar": return drawLine(res, o, c)
        case "DataItemText": return drawText(res, o, c)
        case "Widget":
            var u = CGRect.null
            let items = res.all("Item")
            let offs = widgetOffsets(res, in: c, depth: depth)
            // браслет обрізає вміст рядка/колонки межами віджета вздовж головної осі (поперек — ні)
            let dir = res.string("flex_direction")
            let clipMain = (dir == "row" || dir == "column") && res.has("w") && res.has("h")
            if clipMain {
                c.saveGState()
                let big: CGFloat = 10000
                let w = CGFloat(res.int("w")), h = CGFloat(res.int("h"))
                c.clip(to: dir == "row" ? CGRect(x: o.x, y: o.y - big, width: w, height: 2 * big + h)
                                        : CGRect(x: o.x - big, y: o.y, width: 2 * big + w, height: h))
            }
            for (i, it) in items.enumerated() {
                let pt = CGPoint(x: o.x + offs[i].x, y: o.y + offs[i].y)
                if let r = draw(pick(it.string("ref")), at: pt, in: c, depth: depth + 1) { u = u.union(r) }
            }
            if clipMain { c.restoreGState() }
            if res.has("w"), res.has("h") { u = CGRect(x: o.x, y: o.y, width: CGFloat(res.int("w")), height: CGFloat(res.int("h"))) }
            return u.isNull ? nil : u
        case "Slot":
            // у редакторі показуємо вибраний віджет слота (типово — перший)
            let items = res.all("Item")
            guard !items.isEmpty else { return nil }
            let it = items[min(max(0, slotChoice[res.string("name") ?? ""] ?? WidgetSlots.shown(p, res)), items.count - 1)]
            return draw(pick(it.string("ref")), at: o, in: c, depth: depth + 1)
        default: return nil
        }
    }

    /// Зсуви елементів віджета від його лівого верхнього кута. Без flex_direction — x/y елементів;
    /// з flex_direction (row/column) — один за одним з проміжком gap, вирівнювання justify_content / align_items.
    func widgetOffsets(_ w: XNode, in c: CGContext? = nil, depth: Int = 0) -> [CGPoint] {
        let items = w.all("Item")
        let dir = w.string("flex_direction")
        guard dir == "row" || dir == "column" else { return items.map { CGPoint(x: CGFloat($0.int("x")), y: CGFloat($0.int("y"))) } }
        let row = dir == "row"
        let gap = CGFloat(w.int("gap"))
        let was = measureOnly
        measureOnly = true
        var ctx = c
        if ctx == nil {
            ctx = CGContext(data: nil, width: 1, height: 1, bitsPerComponent: 8, bytesPerRow: 4,
                            space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)
        }
        var rects: [CGRect] = []
        if let ctx {
            if c == nil { UIGraphicsPushContext(ctx) }
            rects = items.map { it in
                let res = pick(it.string("ref"))
                if let res, res.tag == "DataItemImageNumber", Int(res.int("rotation")) % 360 != 0 {
                    // як браслет: повернуте число займає в ряду/колонці власний слот, а саме малюється з поворотом навколо його лівого верхнього кута
                    let wasIgn = ignoreRotation
                    ignoreRotation = true
                    let base = draw(res, at: .zero, in: ctx, depth: depth + 1) ?? .zero
                    ignoreRotation = wasIgn
                    let fw = CGFloat(frames(pick(res.string("ref"))).first?.width ?? 0)
                    let (sw, sh) = Self.rotatedSlot(width: base.width, height: base.height, digitWidth: fw, degrees: Int(res.int("rotation")))
                    return CGRect(x: 0, y: 0, width: sw, height: sh)
                }
                let bb = draw(res, at: .zero, in: ctx, depth: depth + 1) ?? .zero
                // як браслет (фото Band 10 і Band 11, test-flex-complex): у рядку/колонці слот числа має його справжню ширину, а точка прив'язки
                // стоїть на лівому краї слота, тож число з align center/right малюється лівіше слота (центр/правий край числа — на лівому краї слота)
                if let res, res.tag == "DataItemImageNumber" { return CGRect(x: 0, y: bb.minY, width: bb.width, height: bb.height) }
                return bb
            }
            if c == nil { UIGraphicsPopContext() }
        }
        measureOnly = was
        let main = rects.reduce(0) { $0 + (row ? $1.width : $1.height) } + gap * CGFloat(max(0, rects.count - 1))
        let cross = rects.map { row ? $0.height : $0.width }.max() ?? 0
        let W = w.has("w") ? CGFloat(w.int("w")) : (row ? main : cross)
        let H = w.has("h") ? CGFloat(w.int("h")) : (row ? cross : main)
        let box = row ? W : H, boxCross = row ? H : W
        let jc = w.string("justify_content") ?? "flex-start", ai = w.string("align_items") ?? "flex-start"
        // як на браслеті: align_content ставить усю групу (ширина = найширший елемент), align_items — елементи в групі
        let ac = w.string("align_content") ?? "flex-start"
        let groupOff: CGFloat = (ac == "center" || ac == "flex-end" || ac == "end" || ac == "right")
            ? (ac == "center" ? (boxCross - cross) / 2 : boxCross - cross) : 0
        var pos: CGFloat = jc == "center" ? (box - main) / 2 : jc == "flex-end" ? box - main : 0
        var out: [CGPoint] = []
        for r in rects {
            let len = row ? r.width : r.height, th = row ? r.height : r.width
            let cc: CGFloat = groupOff + (ai == "center" ? (cross - th) / 2 : (ai == "flex-end" || ai == "end" || ai == "right") ? cross - th : 0)
            out.append(row ? CGPoint(x: pos - r.minX, y: cc - r.minY) : CGPoint(x: cc - r.minX, y: pos - r.minY))
            pos += len + gap
        }
        return out
    }

    /// Слот повернутого числа в рядку/колонці на браслеті (виміряно на Band 10, test-flex4): 0°–15° як є; до 45° вужчий на ~6;
    /// 90°: ширина ≈ цифри, висота = довжина числа; 180° і 270°: ширина ≈ цифри, висота = висота числа; між ними — лінійно
    static func rotatedSlot(width w: CGFloat, height h: CGFloat, digitWidth fw: CGFloat, degrees: Int) -> (CGFloat, CGFloat) {
        let a = CGFloat(((degrees % 360) + 360) % 360)
        func lerp(_ x: CGFloat, _ y: CGFloat, _ t: CGFloat) -> CGFloat { x + (y - x) * t }
        let fw = fw > 0 ? fw : w
        switch a {
        case ..<15: return (w, h)
        case ..<45: return (lerp(w, w - 6, (a - 15) / 30), h)
        case ..<90: let t = (a - 45) / 45; return (lerp(w - 6, fw, t), lerp(h, w, t))
        case ..<180: let t = (a - 90) / 90; return (fw, lerp(w, h, t))
        case ..<270: return (fw, h)
        default: let t = (a - 270) / 90; return (lerp(fw, w, t), h)
        }
    }

    /// Рамка видимих пікселів ресурсу (від точки 0,0): прозорі краї картинок не враховуються
    func visibleBounds(_ res: XNode?) -> CGRect? {
        guard let res, let b = measure(res), b.width >= 1, b.height >= 1, b.width < 4000, b.height < 4000 else { return nil }
        let w = Int(b.width.rounded(.up)), h = Int(b.height.rounded(.up))
        let f = UIGraphicsImageRendererFormat(); f.scale = 1; f.opaque = false
        let img = UIGraphicsImageRenderer(size: CGSize(width: w, height: h), format: f).image { ctx in
            draw(res, at: CGPoint(x: -b.minX, y: -b.minY), in: ctx.cgContext, depth: 0)
        }
        guard let cg = img.cgImage,
              let ctx = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4,
                                  space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue),
              let data = ctx.data else { return b }
        ctx.draw(cg, in: CGRect(x: 0, y: 0, width: w, height: h))
        let px = data.bindMemory(to: UInt8.self, capacity: w * h * 4)
        var minX = w, maxX = -1, minY = h, maxY = -1
        for y in 0..<h { for x in 0..<w where px[(y * w + x) * 4 + 3] > 12 {
            if x < minX { minX = x }; if x > maxX { maxX = x }; if y < minY { minY = y }; if y > maxY { maxY = y }
        } }
        guard maxX >= 0 else { return b }
        return CGRect(x: b.minX + CGFloat(minX), y: b.minY + CGFloat(minY), width: CGFloat(maxX - minX + 1), height: CGFloat(maxY - minY + 1))
    }

    /// Рамка ресурсу без малювання (від точки 0,0)
    func measure(_ res: XNode?) -> CGRect? {
        let was = measureOnly
        measureOnly = true
        defer { measureOnly = was }
        guard let ctx = CGContext(data: nil, width: 1, height: 1, bitsPerComponent: 8, bytesPerRow: 4,
                                  space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        UIGraphicsPushContext(ctx)
        defer { UIGraphicsPopContext() }
        return draw(res, at: .zero, in: ctx, depth: 0)
    }

    /// Кадр анімації: interval мс на кадр; repeatCount 0 — без кінця, інакше після повторів лишається останній
    static func spriteFrame(_ res: XNode, count: Int, time: Double) -> Int {
        let step = Int(time * 1000) / max(1, Int(res.int("interval", 100)))
        let repeats = Int(res.int("repeatCount"))
        if repeats > 0, step >= count * repeats { return count - 1 }
        return step % count
    }

    private func fraction(_ res: XNode) -> CGFloat {
        let v = CGFloat(value(res))
        let start = res.has("valueStartSource") ? 0 : CGFloat(res.int("valueStart"))
        let range = res.has("valueRangeSource") ? 100 : CGFloat(res.int("valueRange"))
        guard range != 0 else { return 0 }
        return min(max((v - start) / range, 0), 1)
    }

    private func drawNumber(_ res: XNode, _ o: CGPoint, _ c: CGContext) -> CGRect? {
        let fr = frames(pick(res.string("ref")))
        // кадрів може бути менше за 10: так роблять перемикачі стану (2 кадри для «не турбувати», Bluetooth)
        guard !fr.isEmpty else { return nil }
        let total = Int(res.int("totalDigits"))
        // від'ємне число: перед цифрами — кадр 10 набору (мінус), якщо він є; як на браслеті
        let neg = value(res) < 0 && fr.count > 10
        // дробова частина: прошивка форматує значення як справжнє число (4.941 км при 2 знаках → «4.94»),
        // кадр 11 — крапка, і вона займає клітинку, тому totalDigits рахує й її
        let dec = Int(res.int("decimalDigits"))
        let hasDot = dec > 0 && fr.count > 11
        let real = Double(abs(value(res))) / SampleData.divisor(res.string("source") ?? "")
        var s = hasDot ? String(format: "%.\(dec)f", (real * pow(10, Double(dec)) + 1e-9).rounded(.down) / pow(10, Double(dec))) : String(Int(real))
        // trailingZero вимкнено і дробова частина вся з нулів: браслет показує лише ціле, без крапки й нулів (перевірено на браслеті)
        if hasDot, !res.bool("trailingZero"), let dot = s.firstIndex(of: "."), s[s.index(after: dot)...].allSatisfy({ $0 == "0" }) { s = String(s[..<dot]) }
        if res.bool("leadingZero"), total > 0, s.count < total { s = String(repeating: "0", count: total - s.count) + s }
        if total > 0, s.count > total { s = String(s.suffix(total)) }
        let dotShift = CGFloat(Int8(truncatingIfNeeded: Int(res.int("decimalOffsetX"))))
        let space = CGFloat(Int8(truncatingIfNeeded: Int(res.int("space"))))
        let fw = CGFloat(fr[0].width), fh = CGFloat(fr[0].height)
        let unit = image(pick(res.string("unitIcon"))?.string("src"))
        let cells = s.count + (neg ? 1 : 0)
        var contentW = CGFloat(cells) * fw + CGFloat(max(0, cells - 1)) * space
        if let u = unit { contentW += CGFloat(u.width) }
        // x макета — точка прив'язки, як на браслеті: left — лівий край числа, center — його середина,
        // right — правий край (у BigWatch кроки: align="center", x=106 — середина екрана 212).
        var x = o.x
        switch res.string("align") {
        case "right", "flex-end": x = o.x - contentW
        case "center": x = o.x - contentW / 2
        default: break
        }
        let r = CGRect(x: x, y: o.y, width: contentW, height: fh)
        // поворот: за годинниковою, навколо точки макета (x, y) — точки прив'язки (left: лівий край, center: середина,
        // right: правий край), як на браслеті (перевірено фото Band 10: left/center/right × 45/90/180/270)
        let rot = ignoreRotation ? 0 : CGFloat(res.int("rotation"))
        c.saveGState()
        defer { c.restoreGState() }
        if rot != 0 { c.translateBy(x: o.x, y: o.y); c.rotate(by: rot * .pi / 180); c.translateBy(x: -o.x, y: -o.y) }
        if neg { put(fr[10], CGRect(x: x, y: o.y, width: fw, height: fh), c); x += fw + space }
        for ch in s {
            if ch == "." { put(fr[11], CGRect(x: x + dotShift, y: o.y, width: fw, height: fh), c); x += fw + space; continue }
            let d = ch.wholeNumberValue ?? 0
            if d < fr.count { put(fr[d], CGRect(x: x, y: o.y, width: fw, height: fh), c) }
            x += fw + space
        }
        if let u = unit {
            let ur = CGRect(x: x - space, y: o.y, width: CGFloat(u.width), height: CGFloat(u.height))
            put(u, ur, c)
            return rotatedBounds(r.union(ur), about: o, degrees: rot)
        }
        return rotatedBounds(r, about: o, degrees: rot)
    }

    /// Рамка виділення повернутого елемента: обмежувальний прямокутник його кутів після повороту навколо точки макета
    private func rotatedBounds(_ r: CGRect, about p: CGPoint, degrees: CGFloat) -> CGRect {
        guard degrees != 0 else { return r }
        let a: CGFloat = degrees * .pi / 180
        let cs: CGFloat = cos(a), sn: CGFloat = sin(a)
        let corners: [CGPoint] = [CGPoint(x: r.minX, y: r.minY), CGPoint(x: r.maxX, y: r.minY),
                                  CGPoint(x: r.maxX, y: r.maxY), CGPoint(x: r.minX, y: r.maxY)]
        var x0 = CGFloat.greatestFiniteMagnitude, y0 = CGFloat.greatestFiniteMagnitude
        var x1 = -CGFloat.greatestFiniteMagnitude, y1 = -CGFloat.greatestFiniteMagnitude
        for c in corners {
            let dx: CGFloat = c.x - p.x, dy: CGFloat = c.y - p.y
            let nx: CGFloat = p.x + dx * cs - dy * sn
            let ny: CGFloat = p.y + dx * sn + dy * cs
            x0 = min(x0, nx); y0 = min(y0, ny); x1 = max(x1, nx); y1 = max(y1, ny)
        }
        return CGRect(x: x0, y: y0, width: x1 - x0, height: y1 - y0)
    }

    private func drawPointer(_ res: XNode, _ o: CGPoint, _ c: CGContext) -> CGRect? {
        guard let img = frames(pick(res.string("ref"))).first else { return nil }
        let px = CGFloat(res.int("pivotX")), py = CGFloat(res.int("pivotY"))
        let a = CGFloat(res.int("angleStart")) + CGFloat(res.int("angleRange")) * fraction(res)
        c.saveGState()
        c.translateBy(x: o.x + px, y: o.y + py)
        c.rotate(by: a * .pi / 180)
        put(img, CGRect(x: -px, y: -py, width: CGFloat(img.width), height: CGFloat(img.height)), c)
        c.restoreGState()
        // рамка — коло, яке описує стрілка
        let rad = max(hypot(px, py), hypot(CGFloat(img.width) - px, CGFloat(img.height) - py))
        return CGRect(x: o.x + px - rad, y: o.y + py - rad, width: rad * 2, height: rad * 2)
    }

    private func drawArc(_ res: XNode, _ o: CGPoint, _ c: CGContext) -> CGRect? {
        var u = CGRect.null
        if let bg = image(pick(res.string("bg"))?.string("src")) {
            let r = CGRect(x: o.x, y: o.y, width: CGFloat(bg.width), height: CGFloat(bg.height)); put(bg, r, c); u = r
        }
        guard let fg = frames(pick(res.string("ref"))).first else { return u.isNull ? nil : u }
        let r = CGRect(x: o.x, y: o.y, width: CGFloat(fg.width), height: CGFloat(fg.height))
        let cx = o.x + CGFloat(res.int("pivotX")), cy = o.y + CGFloat(res.int("pivotY"))
        let rad = CGFloat(res.int("barRadius")) + CGFloat(res.int("barWidth"))
        let a0 = CGFloat(res.int("angleStart")), span = CGFloat(res.int("angleRange")) * fraction(res)
        // круглі кінці: як на браслеті (endingStyle=round) — і на початку, і на кінці заповнення півколо
        // радіусом у пів товщини. Сектор + два кола; працює й для повного кільця, де в картинці кінців немає.
        let br = CGFloat(res.int("barRadius")), hw = CGFloat(res.int("barWidth")) / 2
        let round = res.string("endingStyle") != "normal" && hw > 0
        // 0° — угорі, за годинниковою стрілкою
        if abs(span) > 0.01 {
            let path = UIBezierPath()
            path.move(to: CGPoint(x: cx, y: cy))
            path.addArc(withCenter: CGPoint(x: cx, y: cy), radius: rad + 4, startAngle: (a0 - 90) * .pi / 180,
                        endAngle: (a0 + span - 90) * .pi / 180, clockwise: span >= 0)
            path.close()
            c.saveGState(); c.addPath(path.cgPath); c.clip(); put(fg, r, c); c.restoreGState()
            // кожне коло — окремим вирізом (обʼєднання шляхів могло б «вирізати» перетин через напрям обходу)
            if round {
                for deg in [a0, a0 + span] {
                    let t = deg * .pi / 180
                    let p = CGPoint(x: cx + br * sin(t), y: cy - br * cos(t))
                    c.saveGState(); c.addEllipse(in: CGRect(x: p.x - hw, y: p.y - hw, width: hw * 2, height: hw * 2)); c.clip(); put(fg, r, c); c.restoreGState()
                }
            }
        }
        // крапка-індикатор на кінці заповнення
        if let ind = image(pick(res.string("indicatorImage"))?.string("src")) {
            let ir = CGFloat(res.has("indicatorRadius") ? res.int("indicatorRadius") : res.int("barRadius"))
            let a = (a0 + span) * .pi / 180
            let ix = cx + ir * sin(a), iy = cy - ir * cos(a)
            put(ind, CGRect(x: ix - CGFloat(ind.width) / 2, y: iy - CGFloat(ind.height) / 2, width: CGFloat(ind.width), height: CGFloat(ind.height)), c)
        }
        return u.union(r)
    }

    private func drawLine(_ res: XNode, _ o: CGPoint, _ c: CGContext) -> CGRect? {
        var u = CGRect.null
        if let bg = image(pick(res.string("bg"))?.string("src")) {
            let r = CGRect(x: o.x, y: o.y, width: CGFloat(bg.width), height: CGFloat(bg.height)); put(bg, r, c); u = r
        }
        guard let fg = frames(pick(res.string("ref"))).first else { return u.isNull ? nil : u }
        let r = CGRect(x: o.x, y: o.y, width: CGFloat(fg.width), height: CGFloat(fg.height))
        let f = fraction(res)
        let sx = CGFloat(res.int("startX")), ex = CGFloat(res.int("endX")), sy = CGFloat(res.int("startY")), ey = CGFloat(res.int("endY"))
        let len = hypot(ex - sx, ey - sy)
        guard f > 0, len > 0 else { return u.union(r) }
        // заповнення до точки start + (end − start)·f; межа — перпендикуляр до лінії (будь-який кут), заокруглений початок цілий
        let ux = (ex - sx) / len, uy = (ey - sy) / len, nx = -uy, ny = ux, big: CGFloat = 2000, t = len * CGFloat(f)
        func q(_ a: CGFloat, _ b: CGFloat) -> CGPoint { CGPoint(x: o.x + sx + ux * a + nx * b, y: o.y + sy + uy * a + ny * b) }
        c.saveGState()
        c.addLines(between: [q(-big, -big), q(t, -big), q(t, big), q(-big, big)])
        c.closePath(); c.clip(); put(fg, r, c); c.restoreGState()
        return u.union(r)
    }

    /// Значення джерела для тексту: числове — число, рядкове (назва містить «String») — назва дня чи місяця англійською, як на браслеті
    private func textValue(_ src: String) -> String {
        guard src.contains("String") else { return String(value(res: src)) }
        let f = DateFormatter(); f.locale = Locale(identifier: "en_US_POSIX")
        let cal = Calendar(identifier: .gregorian), now = Date()
        var t: String
        if src.contains("Week") {
            let names: [String] = src.contains("Full") ? f.weekdaySymbols : f.shortWeekdaySymbols
            t = names[cal.component(.weekday, from: now) - 1]
        } else if src.contains("Month") {
            let names: [String] = src.contains("Full") ? f.monthSymbols : f.shortMonthSymbols
            t = names[cal.component(.month, from: now) - 1]
        } else { return src }
        if src.contains("Upper") { t = t.uppercased() } else if src.contains("Lower") { t = t.lowercased() }
        return t
    }

    private func drawText(_ res: XNode, _ o: CGPoint, _ c: CGContext) -> CGRect? {
        var s = res.string("string") ?? ""
        for src in res.all("Content").compactMap({ $0.string("source") }) {
            let rs = s.range(of: "%s"), rd = s.range(of: "%d")
            let first: Range<String.Index>? = (rs != nil && rd != nil) ? (rs!.lowerBound < rd!.lowerBound ? rs : rd) : (rs ?? rd)
            if let r = first { s.replaceSubrange(r, with: textValue(src)) }
        }
        let arc = (res.string("style") ?? "normal") != "normal"
        let h0 = CGFloat(max(res.int("h"), 1))
        var size = res.has("fontSize") ? CGFloat(max(res.int("fontSize"), 1)) : max(10, h0 * 0.8)
        // браслет малює лише ті ваги, що в нього є; збережена вага файла не змінюється (BandFontRules, BAND_TESTS.md)
        let eff = BandFontRules.effective(fontId: res.string("fontId"), weight: res.string("fontWeight"))
        if eff.broken { size = 18 }
        let font = Self.font(eff.weight, size: size)
        let color = AssetFactory.color(res.string("color") ?? "#FFFFFF").withAlphaComponent(CGFloat(res.int("opacity", 100)) / 100)
        let kern = CGFloat(res.int("letterSpace"))
        if arc { return drawArcText(s, res, o, c, font: font, color: color, kern: kern) }
        let w = CGFloat(max(res.int("w"), 1)), h = h0
        let para = NSMutableParagraphStyle()
        let aligns: [String: NSTextAlignment] = ["center": .center, "right": .right]
        para.alignment = aligns[res.string("align") ?? ""] ?? .left
        let wrap = res.string("longMode") == "wrap"
        para.lineBreakMode = wrap ? .byWordWrapping : .byClipping
        para.lineSpacing = CGFloat(res.int("lineSpace"))
        let attrs: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: color, .paragraphStyle: para, .kern: kern]
        let r = CGRect(x: o.x, y: o.y, width: w, height: h)
        guard !measureOnly else { return r }
        let str = NSAttributedString(string: s, attributes: attrs)
        let opts: NSStringDrawingOptions = wrap ? [.usesLineFragmentOrigin] : [.usesLineFragmentOrigin, .truncatesLastVisibleLine]
        let bound = CGSize(width: wrap ? w : 10_000, height: 1000)
        let tb = str.boundingRect(with: bound, options: [.usesLineFragmentOrigin], context: nil)
        c.saveGState()
        // поворот навколо лівого верхнього кута поля, як у документації й як числа на браслеті
        let rot = CGFloat(res.int("rotation"))
        if rot != 0 { c.translateBy(x: r.minX, y: r.minY); c.rotate(by: rot * .pi / 180); c.translateBy(x: -r.minX, y: -r.minY) }
        c.clip(to: r)
        var dx: CGFloat = 0
        if !wrap {
            // рядок без переносу: вирівнювання вручну, бо поле ширше за ширину малювання
            switch para.alignment { case .center: dx = (w - tb.width) / 2; case .right: dx = w - tb.width; default: dx = 0 }
        }
        str.draw(with: CGRect(x: r.minX + (wrap ? 0 : dx), y: r.minY + max(0, (h - tb.height) / 2),
                              width: wrap ? w : tb.width + 2, height: max(h, tb.height)), options: opts, context: nil)
        c.restoreGState()
        return r
    }

    /// Текст дугою: коло радіуса radius, рамка — квадрат 2r від точки макета; кут 0° — угорі, за годинниковою
    private func drawArcText(_ s: String, _ res: XNode, _ o: CGPoint, _ c: CGContext, font: UIFont, color: UIColor, kern: CGFloat) -> CGRect? {
        let r = CGFloat(max(res.int("radius"), 1))
        let box = CGRect(x: o.x, y: o.y, width: r * 2, height: r * 2)
        guard !measureOnly, !s.isEmpty else { return box }
        let cx = box.midX, cy = box.midY
        let attrs: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: color]
        let widths = s.map { (String($0) as NSString).size(withAttributes: attrs).width + kern }
        let total = widths.reduce(0, +)
        // радіус середньої лінії тексту залежно від verticalAlign
        let va = res.string("verticalAlign") ?? "top"
        let mid: CGFloat = va == "center" ? r - font.lineHeight / 2 : va == "bottom" ? r - font.lineHeight : r
        let rr = max(1, va == "top" ? r - font.ascender : mid)
        let a0 = CGFloat(res.int("startAngle")), span = CGFloat(res.int("span"))
        let textAngle = total / rr * 180 / .pi
        var a: CGFloat
        switch res.string("align") ?? "center" {
        case "left": a = a0
        case "right": a = a0 + span - textAngle
        default: a = a0 + (span - textAngle) / 2
        }
        for (ch, w) in zip(s, widths) {
            let half = w / 2 / rr * 180 / .pi
            let ang = (a + half) * .pi / 180
            c.saveGState()
            c.translateBy(x: cx + rr * sin(ang), y: cy - rr * cos(ang))
            c.rotate(by: ang)
            (String(ch) as NSString).draw(at: CGPoint(x: -(w - kern) / 2, y: -font.ascender), withAttributes: attrs)
            c.restoreGState()
            a += w / rr * 180 / .pi
        }
        return box
    }

    /// Системний шрифт потрібної насиченості (браслет малює текст своїм шрифтом — на полотні наближено)
    static func font(_ weight: String?, size: CGFloat) -> UIFont {
        let key = (weight ?? "regular").lowercased()
        let weights: [String: UIFont.Weight] = ["thin": .thin, "extralight": .ultraLight, "light": .light, "regular": .regular,
                                                "normal": .regular, "medium": .medium, "semibold": .semibold, "demibold": .bold,
                                                "bold": .bold, "heavy": .heavy]
        return UIFont.systemFont(ofSize: size, weight: weights[key] ?? .regular)
    }

    private func value(res src: String) -> Int {
        let l = src.lowercased()
        if bluetoothOff, l.contains("bluetooth") { return 0 }
        if lowBattery, l.contains("battery") { return 15 }
        return SampleData.value(src, live: live, demo: demo ?? p.meta.demo)
    }
}
