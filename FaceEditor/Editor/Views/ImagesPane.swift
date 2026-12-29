// SPDX-License-Identifier: LicenseRef-BandFace
// «Зображення»: усі картинки проєкту з мініатюрами; заміна по одній (з Фото або «Файлів»),
// «Поділитися PNG». Ті самі дії — в інспекторі вибраного елемента.

import SwiftUI
import PhotosUI
import UniformTypeIdentifiers
import FaceCompiler

struct ImageRef: Identifiable, Hashable {
    let src: String
    let owner: XNode
    var id: String { src }
    static func == (a: ImageRef, b: ImageRef) -> Bool { a.src == b.src }
    func hash(into h: inout Hasher) { h.combine(src) }
}

enum ProjectImages {
    /// Усі картинки, на які посилаються ресурси (для масиву кадрів — кожен кадр окремо)
    static func all(_ p: FaceProject) -> [ImageRef] {
        var out: [ImageRef] = []
        var seen = Set<String>()
        func walk(_ owner: XNode, _ n: XNode) {
            if let s = n.string("src"), p.file(s) != nil, seen.insert(MemoryStorage.normalizedPath(s)).inserted { out.append(ImageRef(src: s, owner: owner)) }
            for c in n.elements { walk(owner, c) }
        }
        for r in p.resources.elements { walk(r, r) }
        for dim in AodDim.all(p) {
            guard let ds = p.element(of: dim)?.string("src") else { continue }
            let k = MemoryStorage.normalizedPath(ds)
            out.removeAll { MemoryStorage.normalizedPath($0.src) == k }
        }
        return out
    }

    /// Картинки елемента разом з тими, на які він посилається (фон шкали, кадри цифр…)
    static func of(_ p: FaceProject, _ res: XNode?) -> [ImageRef] {
        guard let res else { return [] }
        var names: Set<String> = [res.string("name") ?? ""]
        func refs(_ n: XNode) {
            for (k, _) in n.attrs { if let v = n.string(k), v.hasPrefix("@") { names.insert(String(v.dropFirst())) } }
            for c in n.elements { refs(c) }
        }
        refs(res)
        return all(p).filter { names.contains($0.owner.string("name") ?? "") }
    }

    static func uiImage(_ p: FaceProject, _ src: String) -> UIImage? { p.file(src).flatMap { UIImage(data: $0) } }

    /// PNG у тимчасовій теці — щоб поділитися або зберегти у «Файли»
    static func exportURL(_ p: FaceProject, _ src: String) -> URL? {
        guard let d = p.file(src) else { return nil }
        let name = (src as NSString).lastPathComponent
        let url = FileManager.default.temporaryDirectory.appendingPathComponent((name as NSString).deletingPathExtension + ".png")
        try? d.write(to: url)
        return url
    }

    /// Підігнати картинку під розмір (вписати по центру)
    static func fit(_ img: UIImage, _ w: Int, _ h: Int) -> RGBAImage {
        AssetFactory.render(w, h) { _ in
            let s = min(CGFloat(w) / img.size.width, CGFloat(h) / img.size.height)
            let sz = CGSize(width: img.size.width * s, height: img.size.height * s)
            img.draw(in: CGRect(x: (CGFloat(w) - sz.width) / 2, y: (CGFloat(h) - sz.height) / 2, width: sz.width, height: sz.height))
        }
    }

    static func replace(_ p: FaceProject, _ im: ImageRef, with img: RGBAImage) {
        let owner = im.owner, src = im.src
        p.edit { pr in
            pr.setFile(src, img.png)
            // своя картинка — параметри малювання цього ресурсу більше не діють
            pr.meta.generators.removeValue(forKey: owner.string("name") ?? "")
            ColorVariants.refresh(pr, element: owner)
        }
    }
}

/// Заміна однієї картинки: з Фото або з «Файлів»; інший розмір — запитати, чи підігнати
struct ImageReplacer: ViewModifier {
    @ObservedObject var project: FaceProject
    @Binding var target: ImageRef?
    @Binding var fromFiles: Bool
    @Binding var fromFace: Bool
    @Environment(\.otherFaces) private var faces
    @State private var photo: PhotosPickerItem?
    @State private var pending: UIImage?
    @State private var tooBig: String?

    func body(content: Content) -> some View {
        content
            .imageTooBigAlert($tooBig)
            .photosPicker(isPresented: Binding(get: { target != nil && !fromFiles && !fromFace }, set: { if !$0 && photo == nil && pending == nil { target = nil } }),
                          selection: $photo, matching: .images)
            .fileImporter(isPresented: Binding(get: { target != nil && fromFiles }, set: { if !$0 && pending == nil { fromFiles = false } }),
                          allowedContentTypes: [.png, .jpeg, .image]) { r in
                if case .success(let url) = r {
                    let scoped = url.startAccessingSecurityScopedResource()
                    defer { if scoped { url.stopAccessingSecurityScopedResource() } }
                    if let d = try? Data(contentsOf: url), let img = UIImage(data: d) { got(img) }
                }
                fromFiles = false
            }
            .onChange(of: photo) { it in
                guard let it else { return }
                Task { @MainActor in
                    if let d = try? await it.loadTransferable(type: Data.self), let img = UIImage(data: d) { got(img) }
                    photo = nil
                }
            }
            .sheet(isPresented: Binding(get: { target != nil && fromFace }, set: { if !$0 { fromFace = false; if pending == nil { target = nil } } })) {
                FaceImagePickerSheet(faces: faces.filter { $0 !== project }, multi: false) { imgs in
                    fromFace = false
                    if let u = imgs.first { got(u) }
                }
            }
            .confirmationDialog(sizeQuestion, isPresented: Binding(get: { pending != nil }, set: { if !$0 { pending = nil; target = nil } }), titleVisibility: .visible) {
                if let old = oldSize {
                    Button(loc("Підігнати під") + " \(old.0)×\(old.1)") { apply(fit: true) }
                }
                Button(loc("Лишити як є")) { apply(fit: false) }
                Button(loc("Скасувати"), role: .cancel) { pending = nil; target = nil }
            }
    }

    private var oldSize: (Int, Int)? {
        guard let t = target, let u = ProjectImages.uiImage(project, t.src) else { return nil }
        return (Int(u.size.width * u.scale), Int(u.size.height * u.scale))
    }

    private var sizeQuestion: String {
        guard let p = pending, let o = oldSize else { return "" }
        return String(format: loc("Нова картинка %d×%d, а стара — %d×%d."), Int(p.size.width * p.scale), Int(p.size.height * p.scale), o.0, o.1)
    }

    private func got(_ img: UIImage) {
        if let m = AssetFactory.tooBigMessage(img) { tooBig = m; target = nil; return }
        guard let o = oldSize else { apply(img, fit: false); return }
        if Int(img.size.width * img.scale) == o.0 && Int(img.size.height * img.scale) == o.1 { apply(img, fit: false) } else { pending = img }
    }

    private func apply(fit: Bool) { if let p = pending { apply(p, fit: fit) }; pending = nil }

    private func apply(_ img: UIImage, fit: Bool) {
        guard let t = target else { return }
        let rgba: RGBAImage
        if fit, let o = oldSize { rgba = ProjectImages.fit(img, o.0, o.1) }
        else { rgba = AssetFactory.fromUIImage(img, maxSide: CGFloat(AssetFactory.maxImageSide)) }
        ProjectImages.replace(project, t, with: rgba)
        target = nil
    }
}

struct ImagesList: View {
    @ObservedObject var project: FaceProject
    let theme: Int
    @Binding var selected: XNode?
    @State private var target: ImageRef?
    @State private var fromFiles = false
    @State private var fromFace = false
    @Environment(\.otherFaces) private var faces
    /// показати всі картинки, навіть коли вибрано шар
    @State private var showAll = false

    var body: some View {
        // вибрано шар — лише його картинки (з перемикачем «Показати всі»); нічого не вибрано — усі картинки циферблата
        let res = selected.flatMap { project.element(of: $0) }
        let list = (res != nil && !showAll) ? ProjectImages.of(project, res) : ProjectImages.all(project)
        List {
            if let res {
                HStack {
                    Text(verbatim: showAll ? loc("Усі картинки циферблата")
                                           : String(format: loc("Картинки шару «%@»"), ElementKind.of(res, in: project).title))
                        .font(.footnote).foregroundStyle(.secondary).lineLimit(1)
                    Spacer()
                    Button(showAll ? "Лише цього шару" : "Показати всі") { showAll.toggle() }.font(.footnote.weight(.semibold))
                }
            }
            if list.isEmpty { Text("У проєкті ще немає картинок.").font(.footnote).foregroundStyle(.secondary) }
            ForEach(list) { im in
                HStack(spacing: 12) {
                    Thumb(image: ProjectImages.uiImage(project, im.src)).frame(width: 44, height: 44)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(verbatim: im.src).font(.subheadline).lineLimit(1)
                        Text(verbatim: info(im)).font(.caption).foregroundStyle(.secondary).lineLimit(1)
                    }
                    Spacer()
                    Menu {
                        Button { fromFiles = false; fromFace = false; target = im } label: { Label("Замінити з Фото", systemImage: "photo") }
                        Button { fromFiles = true; fromFace = false; target = im } label: { Label("Замінити з Файлів", systemImage: "folder") }
                        if !faces.isEmpty { Button { fromFiles = false; fromFace = true; target = im } label: { Label("Замінити з іншого циферблата", systemImage: "square.on.square") } }
                        if let url = ProjectImages.exportURL(project, im.src) {
                            ShareLink(item: url) { Label("Поділитися PNG", systemImage: "square.and.arrow.up") }
                        }
                        Button { pick(im) } label: { Label("Вибрати шар", systemImage: "scope") }
                    } label: {
                        Image(systemName: "ellipsis.circle").font(.system(size: 20))
                    }
                }
                .contentShape(Rectangle())
                .onTapGesture { fromFiles = false; fromFace = false; target = im }
            }
        }
        .modifier(ImageReplacer(project: project, target: $target, fromFiles: $fromFiles, fromFace: $fromFace))
    }

    private func info(_ im: ImageRef) -> String {
        let d = project.file(im.src)?.count ?? 0
        let u = ProjectImages.uiImage(project, im.src)
        let size = u.map { ltr("\(Int($0.size.width * $0.scale))×\(Int($0.size.height * $0.scale))") + " · " } ?? ""
        return size + ltr("\(max(1, (d + 512) / 1024)) KB") + " · " + (im.owner.string("name") ?? im.owner.tag)
    }

    /// Шар, що показує цю картинку
    private func pick(_ im: ImageRef) {
        if let l = project.layouts(theme).last(where: { ProjectImages.of(project, project.element(of: $0)).contains(im) }) { selected = l }
    }
}

/// Мініатюра на «шаховому» тлі — видно прозорість
/// Підкладка-шахівниця під картинки: видно і білі, і чорні (така сама, як у клітинках цифр)
struct CheckerBackground: View {
    var cornerRadius: CGFloat = 6
    var body: some View {
        Canvas { ctx, size in
            let s: CGFloat = 6
            for y in stride(from: 0, to: size.height, by: s) {
                for x in stride(from: 0, to: size.width, by: s) {
                    let dark = (Int(x / s) + Int(y / s)) % 2 == 0
                    ctx.fill(Path(CGRect(x: x, y: y, width: s, height: s)), with: .color(dark ? Color(white: 0.35) : Color(white: 0.27)))
                }
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: cornerRadius))
    }
}

struct Thumb: View {
    let image: UIImage?
    /// частка клітинки, яку займає картинка (1 — на всю, 0.5 — половина)
    var imageScale: CGFloat = 1
    var body: some View {
        ZStack {
            Canvas { ctx, size in
                let s: CGFloat = 6
                for y in stride(from: 0, to: size.height, by: s) {
                    for x in stride(from: 0, to: size.width, by: s) {
                        let dark = (Int(x / s) + Int(y / s)) % 2 == 0
                        ctx.fill(Path(CGRect(x: x, y: y, width: s, height: s)), with: .color(dark ? Color(white: 0.35) : Color(white: 0.27)))
                    }
                }
            }
            if let image { Image(uiImage: image).resizable().interpolation(.high).scaledToFit().padding(2).scaleEffect(imageScale) }
        }
        .clipShape(RoundedRectangle(cornerRadius: 6))
    }
}

/// Блок «Зображення» в інспекторі будь-якого елемента: усі його картинки мініатюрами (дотик — замінити або поділитися),
/// «Намалювати шрифтом…» — лише для текстових елементів (числа, написи, значки за значенням)
struct ElementImages: View {
    @ObservedObject var project: FaceProject
    let res: XNode
    var layout: XNode? = nil
    @State private var target: ImageRef?
    @State private var fromFiles = false
    @State private var fromFace = false
    @Environment(\.otherFaces) private var faces
    @State private var fontArt = false
    @State private var needAlert: String?
    @State private var tooBigMsg: String?
    @State private var showAllSrc = false

    private var canFont: Bool {
        let k = ElementKind.of(res, in: project)
        return ElementFactory.slotCount(project, res) > 0 && (k == .digits || k == .label || k == .values)
    }

    var body: some View {
        let list = { () -> [ImageRef] in
        var list = ProjectImages.of(project, res)
        // одиниця виміру — у власній клітинці під цифрами, не в сітці
        if res.tag == "DataItemImageNumber", let u = res.string("unitIcon") { list.removeAll { $0.owner.string("name") == String(u.dropFirst()) } }
        // мінус і крапка (кадри 10 і 11) — у власних клітинках під цифрами, не в сітці
        if res.tag == "DataItemImageNumber", project.meta.generators[res.string("name") ?? ""] == nil,
           let arr = project.resource(ref: res.string("ref")) {
            let own = Set(arr.all("Image").enumerated().filter { $0.offset >= 10 }.compactMap { $0.element.string("src") }.map { MemoryStorage.normalizedPath($0) })
            list.removeAll { $0.owner === arr && own.contains(MemoryStorage.normalizedPath($0.src)) }
        }
        return list
        }()
        if !list.isEmpty || canFont {
            VStack(alignment: .leading, spacing: 8) {
                Text(verbatim: loc("ЗОБРАЖЕННЯ") + (list.count > 1 ? " · \(list.count)" : "")).font(.caption.weight(.semibold)).foregroundStyle(.secondary)
                setRow
                if !list.isEmpty {
                    LazyVGrid(columns: res.tag == "DataItemImageNumber" ? Array(repeating: GridItem(.flexible(), spacing: 8), count: 5) : [GridItem(.adaptive(minimum: 50, maximum: 60), spacing: 8)], alignment: .leading, spacing: 8) {
                        ForEach(list) { im in
                            Menu {
                                Button { fromFiles = false; fromFace = false; target = im } label: { Label("Замінити з Фото", systemImage: "photo") }
                                Button { fromFiles = true; fromFace = false; target = im } label: { Label("Замінити з Файлів", systemImage: "folder") }
                                if !faces.isEmpty { Button { fromFiles = false; fromFace = true; target = im } label: { Label("Замінити з іншого циферблата", systemImage: "square.on.square") } }
                                if let url = ProjectImages.exportURL(project, im.src) {
                                    ShareLink(item: url) { Label("Поділитися PNG", systemImage: "square.and.arrow.up") }
                                }
                            } label: {
                                if res.tag == "DataItemImageNumber" {
                                    Thumb(image: ProjectImages.uiImage(project, im.src), imageScale: 0.5).frame(maxWidth: .infinity).aspectRatio(1, contentMode: .fit)
                                } else {
                                    Thumb(image: ProjectImages.uiImage(project, im.src)).frame(width: 52, height: 52)
                                }
                            }
                        }
                    }
                    if res.tag == "DataItemImageNumber" { DigitExtraCells(project: project, res: res) }
                    Text("Торкніться картинки, щоб замінити її. Усі картинки — у «Файлах»: На iPhone → BandFace → FaceProjects.")
                        .font(.caption).foregroundStyle(.secondary)
                }
                if canFont {
                    Button { fontArt = true } label: {
                        Label("Намалювати шрифтом…", systemImage: "textformat").font(.subheadline.weight(.semibold))
                            .frame(maxWidth: .infinity).frame(height: 36)
                    }
                    .buttonStyle(.bordered)
                }
            }
            .modifier(ImageReplacer(project: project, target: $target, fromFiles: $fromFiles, fromFace: $fromFace))
            .sheet(isPresented: $fontArt) { FontArtSheet(project: project, res: res) }
            .imageTooBigAlert($tooBigMsg)
            .imageSource(isPresented: $showAllSrc, maxCount: 30, current: project) { list in
                var imgs: [RGBAImage] = []
                for img in list {
                    if let m = AssetFactory.tooBigMessage(img) { tooBigMsg = m; return }
                    imgs.append(AssetFactory.fromUIImage(img, maxSide: CGFloat(AssetFactory.maxImageSide)))
                }
                replaceAllImages(imgs)
            }
            .alert(needAlert ?? "", isPresented: Binding(get: { needAlert != nil }, set: { if !$0 { needAlert = nil } })) {
                Button("OK", role: .cancel) {}
            }
        }
    }

    // MARK: Набір картинок

    /// Вибір іншого набору цього циферблата, «Окремі картинки», «Замінити всі…»
    @ViewBuilder private var setRow: some View {
        let arr = ImageSets.setOf(project, res)
        let both = layout != nil && ImageSets.layoutCount(project, res) > 1
        if arr != nil || both {
            VStack(alignment: .leading, spacing: 8) {
                if let arr {
                    let sets = setsFor(arr)
                    if sets.count > 1 {
                        Menu {
                            ForEach(sets.indices, id: \.self) { i in
                                let a = sets[i]
                                Button {
                                    if a !== arr { project.edit { ImageSets.use($0, res, a) } }
                                } label: {
                                    let who = ImageSets.usersTitle(project, a)
                                    Label(who.isEmpty ? (a.string("name") ?? "") : who, systemImage: a === arr ? "checkmark" : "square.stack")
                                }
                            }
                        } label: {
                            HStack(spacing: 8) {
                                Text("Набір").font(.subheadline).foregroundStyle(.primary)
                                Spacer()
                                setPreview(arr)
                                Image(systemName: "chevron.up.chevron.down").font(.caption).foregroundStyle(.secondary)
                            }
                            .padding(.horizontal, 12).frame(height: 44)
                            .background(RoundedRectangle(cornerRadius: 10).fill(Color.editorTile))
                        }
                    }
                    let others = ImageSets.usersTitle(project, arr, except: layout)
                    if !others.isEmpty {
                        Text(String(format: loc("Спільні картинки: також у %@. Зміни картинок діють і там."), others))
                            .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                    } else if both {
                        Text("Елемент показано на обох екранах — картинки спільні.").font(.caption).foregroundStyle(.secondary)
                    }
                } else {
                    Text("Елемент показано на обох екранах — картинки спільні.").font(.caption).foregroundStyle(.secondary)
                }
                HStack(spacing: 8) {
                    if let l = layout, ImageSets.isShared(project, res) {
                        Button { project.edit { ImageSets.detach($0, layout: l) } } label: {
                            Text("Окремі картинки").font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 36)
                        }
                        .buttonStyle(.bordered)
                    }
                    if arr != nil {
                        Button {
                            // нові картинки — з Фото, Файлів (за назвою файла: 0.png … 9.png) або іншого циферблата
                            showAllSrc = true
                        } label: {
                            Text("Замінити всі…").font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 36)
                        }
                        .buttonStyle(.bordered)
                    }
                }
            }
        }
    }

    private func setsFor(_ arr: XNode) -> [XNode] {
        var s = ImageSets.all(project).filter { ImageSets.fits(project, res, $0) }
        if !s.contains(where: { $0 === arr }) { s.insert(arr, at: 0) }
        return s
    }

    private func setPreview(_ arr: XNode) -> some View {
        HStack(spacing: 2) {
            ForEach(Array(arr.all("Image").prefix(4).enumerated()), id: \.offset) { _, im in
                if let s = im.string("src"), let u = ProjectImages.uiImage(project, s) {
                    Image(uiImage: u).resizable().interpolation(.high).scaledToFit().frame(height: 22)
                }
            }
        }
        .padding(.horizontal, 3).padding(.vertical, 2)
        .frame(width: 90, alignment: .leading)
        .background(CheckerBackground(cornerRadius: 5))
        .clipped()
    }

    /// Нові файли на весь набір: для числа — 10 цифр, для інших — стільки ж, скільки картинок зараз
    private func replaceAllImages(_ imgs: [RGBAImage]) {
        guard !imgs.isEmpty, let arr = ImageSets.setOf(project, res) else { return }
        let need = res.tag == "DataItemImageNumber" ? 10 : ImageSets.count(arr)
        if res.tag == "DataItemImageValues" && imgs.count != need {
            // інша кількість значків — новий набір лише для цього елемента
            project.edit { ElementFactory.replaceValueImages($0, element: res, images: imgs) }
            return
        }
        if imgs.count < need { needAlert = String(format: loc("Потрібно %d картинок, вибрано %d."), need, imgs.count); return }
        // число: 10 цифр, далі 11-й кадр — мінус, 12-й — крапка
        project.edit { ImageSets.replaceAll($0, arr, res.tag == "DataItemImageNumber" ? Array(imgs.prefix(12)) : imgs) }
    }
}

// MARK: - «Як це виглядає» для галереї «Додати елемент»

enum GalleryPreview {
    private static func art(_ w: Int, _ h: Int, _ a: String, _ b: String) -> RGBAImage {
        AssetFactory.render(w, h) { ctx in
            let path = UIBezierPath(roundedRect: CGRect(x: 0, y: 0, width: w, height: h), cornerRadius: 14).cgPath
            ctx.addPath(path); ctx.clip()
            if let g = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [AssetFactory.color(a).cgColor, AssetFactory.color(b).cgColor] as CFArray, locations: [0, 1]) {
                ctx.drawLinearGradient(g, start: .zero, end: CGPoint(x: w, y: h), options: [])
            }
        }
    }

    /// Тимчасовий циферблат з одним елементом у центрі
    static func image(_ kind: ElementKind, clock: Bool) -> UIImage? {
        let root = XNode("Watchface")
        root.set("id", "1").set("name", "preview")
        root.add("Resources")
        root.add("Theme").set("type", "normal").set("name", "").set("bgColor", "#000000")
        let p = FaceProject(id: "gallery", folder: FileManager.default.temporaryDirectory.appendingPathComponent("gallery-preview"), root: root, files: [:], meta: ProjectMeta())
        let c = (p.meta.device.width / 2, p.meta.device.height / 2)
        switch kind {
        case .digits: ElementFactory.addDigits(p, source: "timeHour", gen: Generator(kind: .digits, color: "#FFFFFF", fontSize: 48, weight: 700, style: "rounded"), theme: 0, center: c)
        case .label:
            var g = Generator(kind: .label, color: "#FFFFFF", fontSize: 28, weight: 600, style: "rounded"); g.text = loc("Напис")
            ElementFactory.addLabel(p, gen: g, theme: 0, center: c)
        case .values: ElementFactory.addValues(p, source: "systemStatusBattery", images: ["#FF453A", "#FFD60A", "#30D158"].map { art(56, 56, $0, $0) }, theme: 0, center: c)
        case .pointer:
            if clock { ElementFactory.addAnalogClock(p, theme: 0, center: c) }
            else { var g = Generator(kind: .pointer, color: "#FFFFFF"); g.width = 6; g.length = 80; ElementFactory.addPointer(p, source: "timeSecond", gen: g, theme: 0, center: c) }
        case .arc: var g = Generator(kind: .arc, color: "#30D158"); g.radius = 60; g.width = 10; ElementFactory.addArc(p, source: "healthStepProgress", gen: g, theme: 0, center: c)
        case .line: var g = Generator(kind: .line, color: "#0A84FF"); g.width = 8; g.length = 140; ElementFactory.addLine(p, source: "systemStatusBattery", gen: g, theme: 0, center: c)
        case .image: ElementFactory.addImage(p, art(120, 90, "#5E8BFF", "#B05EFF"), theme: 0, center: c)
        case .animation: ElementFactory.addAnimation(p, [art(90, 90, "#FF9500", "#FF375F")], interval: 100, theme: 0, center: c)
        default: return nil
        }
        return FaceRenderer(p).render(theme: 0, scale: 2).0
    }

    static func about(_ kind: ElementKind, clock: Bool) -> String {
        switch kind {
        case .digits: return loc("Кожна цифра — окрема картинка, намальована вибраним шрифтом. Після додавання можна змінити шрифт, розмір і колір.")
        case .values: return loc("Показує одну з ваших картинок залежно від значення: заряду, погоди, дня тижня.")
        case .pointer: return clock ? loc("Три стрілки й крапка в центрі одним натисканням.") : loc("Стрілка повертається за значенням.")
        case .arc: return loc("Дуга заповнюється за значенням. Кінці можна тягнути на полотні.")
        case .line: return loc("Смуга заповнюється за значенням. Можна повернути під будь-яким кутом.")
        case .label: return loc("Рядок малюється в картинку, тож працює будь-який шрифт, і ваш теж.")
        case .image: return loc("PNG або фото. Потім його можна замінити в «Шари → Зображення».")
        case .animation: return loc("Кілька картинок стають кадрами.")
        default: return ""
        }
    }
}

/// Попередній перегляд плитки (довге натискання)
struct GalleryPreviewCard: View {
    let kind: ElementKind
    let clock: Bool
    let title: String
    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("Як це виглядає").font(.caption.weight(.semibold)).foregroundStyle(.secondary)
            HStack(alignment: .top, spacing: 14) {
                if let img = GalleryPreview.image(kind, clock: clock) {
                    Image(uiImage: img).resizable().scaledToFit().frame(height: 220).clipShape(Capsule())
                        .overlay(Capsule().stroke(Color.gray, lineWidth: 3))
                }
                VStack(alignment: .leading, spacing: 6) {
                    Text(verbatim: title).font(.headline)
                    Text(verbatim: GalleryPreview.about(kind, clock: clock)).font(.footnote).foregroundStyle(.secondary)
                }
            }
        }
        .padding(16)
        .frame(width: 320)
    }
}

// MARK: - Клітинки числа: мінус, крапка, одиниця виміру, іконка ліворуч

// MARK: - Клітинки числа: мінус, крапка, одиниця виміру, іконка ліворуч
// Порожні місця під картинки; торкання — те саме меню джерела (З Фото / З Файлів / З іншого циферблата).

struct DigitExtraCells: View {
    @ObservedObject var project: FaceProject
    let res: XNode
    @State private var slot: Slot?
    @State private var showPick = false
    @State private var tooBig: String?
    @State private var rowWidth: CGFloat = 340

    private enum Slot { case minus, dot, unit, left }

    private var name: String { res.string("name") ?? "" }
    private var hasGen: Bool { project.meta.generators[name] != nil }
    private var extras: DigitExtras { project.meta.extras[name] ?? DigitExtras() }
    /// Кадр набору (10 — мінус, 11 — крапка); прозорий кадр-заповнювач вважається порожнім
    private func signImage(_ i: Int) -> RGBAImage? {
        let frames = project.resource(ref: res.string("ref"))?.all("Image") ?? []
        guard i < frames.count, let img = LeftIcon.decodeImage(project, frames[i].string("src")) else { return nil }
        return stride(from: 3, to: img.px.count, by: 4).contains { img.px[$0] != 0 } ? img : nil
    }

    var body: some View {
        // усі чотири клітинки фіксовані й показуються завжди; перемикачі лише вмикають і вимикають показ одиниці й іконки
        let showUnitCell = !hasGen
        let unitRef = res.string("unitIcon") ?? (extras.unitRes.isEmpty ? nil : "@" + extras.unitRes)
        // один ряд у стилі цифр: мінус і крапка — як клітинка цифри, одиниця й іконка — по півтори клітинки
        // ширина клітинки цифри в сітці з 5 колонок; третій ряд займає всю ширину тієї ж висоти
        let d = max(40, (rowWidth - 32) / 5)
        let u = max(60, (rowWidth - 24 - 2 * d) / 2)
        VStack(alignment: .leading, spacing: 8) {
        // ширину рядка міряємо по контейнеру, а не по вмісту
        Color.clear.frame(maxWidth: .infinity).frame(height: 0)
            .background(GeometryReader { g in
                Color.clear.onAppear { rowWidth = g.size.width }.onChange(of: g.size.width) { rowWidth = $0 }
            })
        HStack(spacing: 8) {
            if !hasGen { cell(.minus, title: "мінус", image: signImage(10), mark: "−", width: d, height: d) }
            if !hasGen { cell(.dot, title: "крапка", image: signImage(11), mark: "·", width: d, height: d) }
            if showUnitCell { cell(.unit, title: "одиниця виміру", image: unitImage(unitRef), mark: "+", width: u, height: d) }
            cell(.left, title: "іконка ліворуч", image: LeftIcon.image(project, res), mark: "+", width: u, height: d)
        }
        if !hasGen {
            // підказки одразу видно, а не лише після натискання
            VStack(alignment: .leading, spacing: 1) {
                Text(verbatim: loc("Мінус і крапка необов’язкові; цифри 0–9 обов’язкові."))
                Text(verbatim: loc("Одиниця — після цифр, іконка — ліворуч. Розмір будь-який."))
            }
            .font(.system(size: 11)).foregroundStyle(.secondary)
        }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .imageTooBigAlert($tooBig)
        .imageSource(isPresented: $showPick, maxCount: 1, current: project) { imgs in
            guard let img = imgs.first, let s = slot else { return }
            Task { @MainActor in
                if let m = AssetFactory.tooBigMessage(img) { tooBig = m; return }
                let rgba = AssetFactory.fromUIImage(img, maxSide: CGFloat(AssetFactory.maxImageSide))
                project.edit { p in
                    switch s {
                    case .minus: DigitSigns.set(p, res, index: 10, image: rgba)
                    case .dot: DigitSigns.set(p, res, index: 11, image: rgba)
                    case .unit: ElementFactory.setUnitImage(p, element: res, image: rgba)
                    case .left: LeftIcon.setImage(p, res, rgba)
                    }
                }
            }
        }
    }

    private func unitImage(_ ref: String?) -> RGBAImage? {
        guard let ref, ref.count > 1, let r = project.resource(named: String(ref.dropFirst())) else { return nil }
        return LeftIcon.decodeImage(project, r.string("src"))
    }

    @ViewBuilder private func cell(_ s: Slot, title: String, image: RGBAImage?, mark: String, width: CGFloat, height: CGFloat) -> some View {
        Menu {
            Button { slot = s; showPick = true } label: {
                Label { Text(verbatim: loc(image == nil ? "Додати картинку…" : "Замінити…")) } icon: { Image(systemName: "photo") }
            }
            if s == .left, image != nil {
                Button(role: .destructive) { project.edit { LeftIcon.removeIcon($0, res) } } label: { Label("Прибрати", systemImage: "trash") }
            }
            if s == .minus || s == .dot, image != nil {
                Button(role: .destructive) { project.edit { DigitSigns.remove($0, res, index: s == .minus ? 10 : 11) } } label: { Label("Прибрати", systemImage: "trash") }
            }
            if s == .unit, image != nil {
                Button(role: .destructive) { project.edit { ElementFactory.removeUnitImage($0, element: res) } } label: { Label("Прибрати", systemImage: "trash") }
            }
        } label: {
            ZStack(alignment: .bottom) {
                Thumb(image: image.flatMap { $0.cgImage }.map { UIImage(cgImage: $0) }, imageScale: 0.5)
                    .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(style: StrokeStyle(lineWidth: 1.2, dash: [4])).foregroundStyle(Color.secondary))
                if image == nil {
                    Text(mark).font(.title3.weight(.semibold)).foregroundStyle(Color.accentColor).frame(maxHeight: .infinity).padding(.bottom, 12)
                }
                if image == nil {
                    // підпис лише в порожній клітинці; заповнена — картинка по центру
                    Text(verbatim: loc(title)).font(.system(size: 9)).foregroundStyle(Color(white: 0.75)).lineLimit(1).minimumScaleFactor(0.6)
                        .padding(.bottom, 3).padding(.horizontal, 2)
                }
            }
            .frame(width: width, height: height)
        }
    }
}
