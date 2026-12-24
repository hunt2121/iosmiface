// SPDX-License-Identifier: MIT
// Превʼю готового .bin, намальоване з його ресурсів (а не вбудована зменшена картинка).
// Одне джерело для всього застосунку: магазин, сторінка циферблата, меню «Встановлено», вибраний файл.
// Для кожного файла один раз (за один розпак) малюються основний екран, «Завжди на екрані» і GIF анімації;
// усе в 256 кольорах, на диску — палітрові PNG і GIF, у пам'яті — ті самі UIImage для всіх розділів.

import UIKit
import ImageIO
import CryptoKit
import FaceCompiler

enum FacePreviews {
    /// Усі превʼю одного циферблата
    final class Shots {
        let main: UIImage
        /// «Завжди на екрані», якщо в циферблата є друга тема
        let alwaysOn: UIImage?
        /// Анімація основного екрана (GIF), якщо на ньому є Sprite
        let gif: Data?
        init(main: UIImage, alwaysOn: UIImage?, gif: Data?) { self.main = main; self.alwaysOn = alwaysOn; self.gif = gif }
    }

    /// Висота капсули превʼю в BandFace (FaceCapsule 96×236 pt)
    static let capsuleHeight: CGFloat = 236
    /// Масштаб екрана телефона. Задає застосунок на старті: з фонових потоків UIScreen не читаємо
    static var displayScale: CGFloat = 3
    /// Пікселів кадру на піксель браслета — рівно під капсулу у фізичних пікселях (3x: 520 → 708 px)
    static var scale: CGFloat { capsuleHeight * displayScale / 520 }
    /// Змінюється разом із рендером або розміром; файли інших версій видаляються
    private static var version: String { "r8-\(Int(displayScale))x" }

    private static let dir: URL = {
        let fm = FileManager.default
        let d = fm.urls(for: .cachesDirectory, in: .userDomainMask)[0].appendingPathComponent("FacePreviews")
        try? fm.createDirectory(at: d, withIntermediateDirectories: true)
        // старі версії превʼю більше не потрібні
        for name in (try? fm.contentsOfDirectory(atPath: d.path)) ?? [] where !name.contains("-\(version)") {
            try? fm.removeItem(at: d.appendingPathComponent(name))
        }
        return d
    }()

    /// Ті самі об'єкти для всіх розділів: картинка декодується один раз
    private static let memory: NSCache<NSString, Shots> = {
        let c = NSCache<NSString, Shots>()
        c.countLimit = 40
        return c
    }()
    /// Малювання по черзі: два розділи, що одночасно просять той самий циферблат, не малюють його двічі
    private static let queue = DispatchQueue(label: "FacePreviews", qos: .userInitiated)

    /// Усі виклики, що чекають на чергу малювання, — лише поза головним потоком (малювання довге: головний потік стояв би).
    /// Перевірено: усі виклики йдуть з Task.detached. У збірці для розробки порушення зупиняє застосунок.
    @inline(__always) private static func offMain<T>(_ work: () -> T) -> T {
        #if DEBUG
        dispatchPrecondition(condition: .notOnQueue(.main))
        #endif
        return queue.sync(execute: work)
    }

    private static func key(_ data: Data) -> String {
        SHA256.hash(data: data).prefix(12).map { String(format: "%02x", $0) }.joined() + "-" + version
    }

    /// Лише з пам'яті або диска — швидко, можна з головного потоку. nil — ще не малювали або не вдалося.
    static func cached(for data: Data) -> Shots? {
        load(key(data))
    }

    /// З кешу або малює. Викликати не з головного потоку. nil — циферблат не вдалося намалювати
    /// (тоді показуємо вбудоване у файл превʼю).
    static func get(for data: Data) -> Shots? {
        let k = key(data)
        if let s = memory.object(forKey: k as NSString) { return s }
        return offMain { () -> Shots? in
            if let s = load(k) { return s }
            if FileManager.default.fileExists(atPath: url(k, "none").path) { return nil }
            guard let s = render(data) else {
                FileManager.default.createFile(atPath: url(k, "none").path, contents: Data())
                return nil
            }
            store(s, k)
            return s
        }
    }

    // MARK: Кеш

    private static func url(_ k: String, _ part: String) -> URL { dir.appendingPathComponent("\(k)-\(part)") }

    private static func load(_ k: String) -> Shots? {
        if let s = memory.object(forKey: k as NSString) { return s }
        // повний набір (основний, AOD, анімація) — лише якщо його малювали з .bin; мініатюра редактора — не повний
        guard FileManager.default.fileExists(atPath: url(k, "full").path) else { return nil }
        guard let d = try? Data(contentsOf: url(k, "main.png")), let main = UIImage(data: d, scale: 1) else { return nil }
        let aod = (try? Data(contentsOf: url(k, "aod.png"))).flatMap { UIImage(data: $0, scale: 1) }
        let gif = try? Data(contentsOf: url(k, "anim.gif"))
        let s = Shots(main: main, alwaysOn: aod, gif: gif)
        memory.setObject(s, forKey: k as NSString)
        return s
    }

    private static func store(_ s: Shots, _ k: String) {
        memory.setObject(s, forKey: k as NSString)
    }

    // MARK: Малювання

    /// Один розпак: основний екран, AOD і анімація. Картинки зберігаються як палітрові PNG (256 кольорів).
    private static func render(_ data: Data) -> Shots? {
        guard let unpacked = try? FaceProject.unpack(data) else { return nil }
        let (root, files) = unpacked
        let tmp = FileManager.default.temporaryDirectory.appendingPathComponent("preview-\(UUID().uuidString)")
        let project = FaceProject(id: tmp.lastPathComponent, folder: tmp, root: root, files: files, meta: ProjectMeta())
        // порожня основна тема — превʼю не довіряємо
        guard !project.layouts(0).isEmpty else { return nil }
        let renderer = FaceRenderer(project)
        let k = key(data)

        func png(_ theme: Int, _ part: String) -> UIImage? {
            guard let px = pixels(renderer, theme) else { return nil }
            let (idx, pal) = GIFEncoder.indexed(px.rgba)
            let d = Data(PNG.encodeIndexed(px.w, px.h, idx, palette: pal))
            try? d.write(to: url(k, part))
            return UIImage(data: d, scale: 1)
        }
        guard let main = png(0, "main.png") else { return nil }
        let aod = project.aodTheme(forStyle: 0).flatMap { project.layouts($0).isEmpty ? nil : png($0, "aod.png") }
        let gif = animation(project, renderer)
        if let gif { try? gif.write(to: url(k, "anim.gif")) }
        else { FileManager.default.createFile(atPath: url(k, "noanim").path, contents: Data()) }
        FileManager.default.createFile(atPath: url(k, "full").path, contents: Data())
        return Shots(main: main, alwaysOn: aod, gif: gif)
    }

    // MARK: Стилі й кольори файла

    /// Що можна переглянути у файлі: стилі (звичайні теми, по порядку) і кольори; nil — вибирати нічого
    struct Looks {
        /// Назви стилів (порожня — без назви) і номери їхніх тем у файлі
        let styles: [(name: String, theme: Int)]
        /// «#RRGGBB»; колір 0 — основний
        let colors: [String]
        /// Кольори кожного стилю (як у `styles`); основний — перший, решта — підмножина `colors`
        let styleColors: [[String]]
    }

    private static var looksProject: (key: String, project: FaceProject, renderer: FaceRenderer)?

    private static func lookProject(_ data: Data) -> (FaceProject, FaceRenderer)? {
        let k = key(data)
        if let c = looksProject, c.key == k { return (c.project, c.renderer) }
        guard let unpacked = try? FaceProject.unpack(data) else { return nil }
        let (root, files) = unpacked
        let tmp = FileManager.default.temporaryDirectory.appendingPathComponent("looks-\(UUID().uuidString)")
        let project = FaceProject(id: tmp.lastPathComponent, folder: tmp, root: root, files: files, meta: ProjectMeta())
        let renderer = FaceRenderer(project)
        looksProject = (k, project, renderer)
        return (project, renderer)
    }

    /// Стилі й кольори вибраного файла (не з головного потоку)
    static func looks(for data: Data) -> Looks? {
        offMain { () -> Looks? in
            guard let project = lookProject(data)?.0 else { return nil }
            // стилі — ті самі, що в редакторі (styleThemes: без AOD, старі файли теж); порожні не показуємо
            let styles = project.styleThemes.filter { !project.layouts($0).isEmpty }.map { (project.theme($0)?.string("name") ?? "", $0) }
            let colors = ColorVariants.colors(project)
            guard styles.count > 1 || colors.count > 1 else { return nil }
            return Looks(styles: styles.map { (name: $0.0, theme: $0.1) }, colors: colors,
                         styleColors: styles.map { ColorVariants.colors(project, style: $0.1) })
        }
    }

    private static let lookImages = NSCache<NSString, UIImage>()

    /// Основний екран вибраного стилю (номер теми) у вибраному кольорі — під капсулу (не з головного потоку)
    static func look(for data: Data, theme: Int, color: Int) -> UIImage? {
        let k = "\(key(data))-\(theme)-\(color)" as NSString
        if let i = lookImages.object(forKey: k) { return i }
        return offMain { () -> UIImage? in
            guard let renderer = lookProject(data)?.1 else { return nil }
            renderer.colorVariant = color
            defer { renderer.colorVariant = 0 }
            guard let px = pixels(renderer, theme) else { return nil }
            let (idx, pal) = GIFEncoder.indexed(px.rgba)
            guard let img = UIImage(data: Data(PNG.encodeIndexed(px.w, px.h, idx, palette: pal)), scale: 1) else { return nil }
            lookImages.setObject(img, forKey: k)
            return img
        }
    }

    /// Кадр теми у RGBA рівно під капсулу
    private static func pixels(_ r: FaceRenderer, _ theme: Int, scale: CGFloat = FacePreviews.scale) -> (rgba: [UInt8], w: Int, h: Int)? {
        guard let cg = r.render(theme: theme, scale: scale).0.cgImage else { return nil }
        return pixels(cg, cg.width, cg.height)
    }

    private static func pixels(_ cg: CGImage, _ w: Int, _ h: Int) -> (rgba: [UInt8], w: Int, h: Int)? {
        var px = [UInt8](repeating: 0, count: w * h * 4)
        let ok = px.withUnsafeMutableBytes { p -> Bool in
            guard let ctx = CGContext(data: p.baseAddress, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4,
                                      space: CGColorSpaceCreateDeviceRGB(),
                                      bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return false }
            ctx.interpolationQuality = .high
            ctx.draw(cg, in: CGRect(x: 0, y: 0, width: w, height: h))
            return true
        }
        return ok ? (px, w, h) : nil
    }

    /// GIF основного екрана, якщо на ньому є Sprite: кадри з кроком інтервалу першої анімації (не більше 120)
    private static func animation(_ project: FaceProject, _ renderer: FaceRenderer) -> Data? {
        guard let a = frames(project, renderer, theme: 0, scale: scale) else { return nil }
        return GIFEncoder.encode(a.frames, width: a.w, height: a.h, cycleMs: a.cycle)
    }

    private static func frames(_ project: FaceProject, _ renderer: FaceRenderer, theme: Int, scale: CGFloat)
        -> (frames: [GIFEncoder.Frame], w: Int, h: Int, cycle: Int)? {
        let sprites = project.layouts(theme).compactMap { project.resource(ref: $0.string("ref")) }.filter { $0.tag == "Sprite" }
        guard let first = sprites.first else { return nil }
        let count = sprites.map { renderer.frames(project.resource(ref: $0.string("ref"))).count }.max() ?? 0
        guard count > 1 else { return nil }
        let step = max(1, Int(first.int("interval", 100)))   // крок Sprite, мс
        // Усі кадри Sprite по порядку (не більше 120: довші проріджуються кроком stride, цикл лишається повним).
        // GIF не вміє затримку менше 20 мс, тому справжній цикл (кадри × interval) дописується в файл, а показ масштабує час.
        let stride = (count + 119) / 120
        let ms = step * stride
        let cycle = count * step
        var frames: [GIFEncoder.Frame] = []
        var w = 0, h = 0
        for i in 0..<((count + stride - 1) / stride) {
            renderer.time = (Double(i * stride) + 0.5) * Double(step) / 1000
            guard let px = pixels(renderer, theme, scale: scale) else { return nil }
            w = px.w; h = px.h
            frames.append(GIFEncoder.Frame(rgba: px.rgba, durationMs: ms))
        }
        renderer.time = 0
        return (frames, w, h, cycle)
    }

    // MARK: Анімація для екрана браслета (212×520, 32 кольори)

    static let bandSize = (w: 212, h: 520)

    /// Чи є на темі анімація (з головного потоку: лише дивиться в опис)
    static func isAnimated(_ project: FaceProject, theme: Int) -> Bool {
        project.layouts(theme).contains { project.resource(ref: $0.string("ref"))?.tag == "Sprite" }
    }

    /// З уже готової анімації застосунку (капсула на Головній чи в магазині). Не з головного потоку
    static func bandAnimation(_ gif: Data) -> Data? {
        guard let src = CGImageSourceCreateWithData(gif as CFData, [kCGImageSourceShouldCache: false] as CFDictionary) else { return nil }
        let count = CGImageSourceGetCount(src)
        guard count > 1 else { return nil }
        var delays: [Double] = [], frames: [GIFEncoder.Frame] = []
        for i in 0..<count {
            let g = (CGImageSourceCopyPropertiesAtIndex(src, i, nil) as? [CFString: Any])?[kCGImagePropertyGIFDictionary] as? [CFString: Any]
            delays.append(max(0.01, (g?[kCGImagePropertyGIFUnclampedDelayTime] as? Double) ?? (g?[kCGImagePropertyGIFDelayTime] as? Double) ?? 0.1))
        }
        // справжня швидкість записана у файлі окремо (див. GIFEncoder.encode)
        let total = delays.reduce(0, +) * 1000
        let speed = GIFEncoder.cycleMs(in: gif).map { Double($0) / total } ?? 1
        for i in 0..<count {
            let ok = autoreleasepool { () -> Bool in
                guard let cg = CGImageSourceCreateImageAtIndex(src, i, nil), let px = pixels(cg, bandSize.w, bandSize.h) else { return false }
                frames.append(GIFEncoder.Frame(rgba: px.rgba, durationMs: max(1, Int((delays[i] * 1000 * speed).rounded()))))
                return true
            }
            guard ok else { return nil }
        }
        return GIFEncoder.encodeForBand(frames, width: bandSize.w, height: bandSize.h)
    }

    /// Проєкт, відкритий у перегляді редактора: ті самі кадри, одразу в розмірі браслета. Не з головного потоку
    static func bandAnimation(_ project: FaceProject, theme: Int, variant: Int) -> Data? {
        let renderer = FaceRenderer(project)
        renderer.colorVariant = variant
        let scale = CGFloat(bandSize.h) / CGFloat(project.meta.device.height)
        guard let a = frames(project, renderer, theme: theme, scale: scale) else { return nil }
        return GIFEncoder.encodeForBand(a.frames, width: a.w, height: a.h)
    }

    // MARK: Мініатюри проєктів редактора

    private static let thumbs: NSCache<NSString, UIImage> = {
        let c = NSCache<NSString, UIImage>()
        c.countLimit = 60
        return c
    }()

    /// Ключ превʼю для вмісту .bin
    static func dataKey(_ data: Data) -> String { key(data) }

    /// Ключ проєкту: поки проєкт не змінювали — ключ .bin, з якого його відкрито (ті самі файли, що в магазині);
    /// після змін — власний, що змінюється з кожною зміною
    static func key(_ p: FaceProject) -> String {
        if !p.meta.edited, let s = p.meta.sourceKey { return s }
        return "p-\(p.id)-\(Int(p.meta.modified.timeIntervalSince1970 * 1000))-\(version)"
    }

    /// Зібраний із проєкту .bin отримує вже намальовані превʼю проєкту (вкладка «Циферблати» не малює їх удруге)
    static func alias(_ data: Data, from p: FaceProject) {
        let src = key(p), dst = key(data)
        guard src != dst else { return }
        let fm = FileManager.default
        for part in ["main.png", "anim.gif"] where fm.fileExists(atPath: url(src, part).path) && !fm.fileExists(atPath: url(dst, part).path) {
            try? fm.copyItem(at: url(src, part), to: url(dst, part))
        }
    }

    /// Мініатюра з пам'яті або диска (миттєво; nil — ще не малювали)
    static func cachedThumbnail(_ p: FaceProject) -> UIImage? {
        let k = key(p)
        if let t = thumbs.object(forKey: k as NSString) { return t }
        guard let d = try? Data(contentsOf: url(k, "main.png")), let t = UIImage(data: d, scale: 1) else { return nil }
        thumbs.setObject(t, forKey: k as NSString)
        return t
    }

    /// Мініатюра проєкту під капсулу (256 кольорів). Малюється заново лише після зміни проєкту.
    /// Можна не з головного потоку.
    static func thumbnail(_ p: FaceProject) -> UIImage? {
        if let t = cachedThumbnail(p) { return t }
        let k = key(p)
        return offMain { () -> UIImage? in
            if let t = cachedThumbnail(p) { return t }
            dropOld(p)
            guard let px = pixels(FaceRenderer(p), 0) else { return nil }
            let (idx, pal) = GIFEncoder.indexed(px.rgba)
            let d = Data(PNG.encodeIndexed(px.w, px.h, idx, palette: pal))
            try? d.write(to: url(k, "main.png"))
            guard let t = UIImage(data: d, scale: 1) else { return nil }
            thumbs.setObject(t, forKey: k as NSString)
            return t
        }
    }

    /// Анімація проєкту (GIF), якщо на основному екрані є Sprite; nil — анімації немає
    static func projectGIF(_ p: FaceProject) -> Data? {
        let k = key(p)
        if let d = try? Data(contentsOf: url(k, "anim.gif")) { return d }
        if FileManager.default.fileExists(atPath: url(k, "noanim").path) { return nil }
        return offMain { () -> Data? in
            if let d = try? Data(contentsOf: url(k, "anim.gif")) { return d }
            let gif = animation(p, FaceRenderer(p))
            if let gif { try? gif.write(to: url(k, "anim.gif")) }
            else { FileManager.default.createFile(atPath: url(k, "noanim").path, contents: Data()) }
            return gif
        }
    }

    /// Файли попередніх версій цього проєкту більше не потрібні
    private static func dropOld(_ p: FaceProject) {
        let prefix = "p-\(p.id)-", current = key(p)
        guard current.hasPrefix("p-") else { return }   // спільний ключ із .bin — нічого власного ще немає
        for name in (try? FileManager.default.contentsOfDirectory(atPath: dir.path)) ?? []
        where name.hasPrefix(prefix) && !name.hasPrefix(current) {
            try? FileManager.default.removeItem(at: dir.appendingPathComponent(name))
        }
    }
}


/// Розмір готового .bin для карток списку: рахується повним збиранням (довго), тож пам'ятається між запусками.
/// Ключ — FacePreviews.key(проєкт): змінюється зі змінами проєкту; ревізія компілятора міняє ім'я сховища.
@MainActor
enum FaceSizes {
    private static let name = "faceSizes.c3"
    private static var cache: [String: Int] = (UserDefaults.standard.dictionary(forKey: name) as? [String: Int]) ?? [:]

    static func get(_ key: String) -> Int? { cache[key] }

    static func set(_ key: String, _ size: Int) {
        cache[key] = size
        if cache.count > 400 { cache = Dictionary(uniqueKeysWithValues: Array(cache.suffix(300))) }   // старі версії проєктів не копимо
        UserDefaults.standard.set(cache, forKey: name)
    }
}
