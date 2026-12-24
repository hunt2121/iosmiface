// SPDX-License-Identifier: MIT
// Аркуші редактора: додавання елемента, джерело даних, шари, фон, перегляд; редактор тексту й заміна картинки.

import SwiftUI
import PhotosUI
import FaceCompiler

// MARK: - Додати елемент

struct AddElementSheet: View {
    @ObservedObject var project: FaceProject
    let theme: Int
    var onAdded: (XNode?) -> Void
    /// Для варіанта «Змінюється сам»: без віджетів, слотів і наборів із кількох шарів
    var plainOnly = false
    @Environment(\.dismiss) private var dismiss

    enum Filter: String, CaseIterable, Identifiable { case all = "Усі", data = "Дані", gauges = "Шкали", decor = "Декор"; var id: String { rawValue } }
    @State private var filter: Filter = .all
    @State private var query = ""
    @State private var pendingKind: ElementKind?
    @State private var showSource = false
    /// Найбільша сторона картинки, яку можна додати (без стискання; більші не додаються)
    private static let maxImageSide = 2000
    @State private var showTooBig = false
    @State private var tooBigText = ""
    @State private var showPhoto = false
    @State private var showFrames = false
    /// «Значки за значенням»: після вибору джерела — вибір картинок
    @State private var valuesSource: String?
    @State private var showValuePhotos = false
    /// Картинки значків: свої фото чи намальовані шрифтом (дні тижня, місяці, AM/PM, числа)
    @State private var askValuesHow = false
    /// Для якого елемента питаємо, звідки картинки (.digits чи .values)
    @State private var howKind: ElementKind = .values
    @State private var showDigitPhotos = false
    @State private var askSet = false
    @State private var fontArtFor: XNode?
    /// Налаштування → «Тестові функції (BETA)»: елемент «Змінюється сам» (лише Band 11)
    @AppStorage("betaFeatures") private var beta = false
    @State private var showCond = false
    /// Погода: замість вибору картинок — список кодів із перемикачами
    @State private var showWeather = false

    private struct Tile: Identifiable {
        let kind: ElementKind; let caption: String; let filter: Filter; let enabled: Bool
        var preset: String? = nil
        var title: String { preset == "clock" ? loc("Годинник") : preset == "cond" ? loc("Змінюється сам") : kind.title }
        var id: String { preset ?? kind.rawValue }
    }
    private var tiles: [Tile] { plainOnly ? baseTiles.filter { $0.kind != .widget && $0.kind != .slot && $0.preset == nil } : baseTiles + (beta ? [Tile(kind: .slot, caption: "показує одне або інше за умовою · Band 11 · BETA", filter: .decor, enabled: true, preset: "cond")] : []) }
    private let baseTiles: [Tile] = [
        Tile(kind: .label, caption: "рядок картинкою", filter: .decor, enabled: true),
        Tile(kind: .digits, caption: "картинки цифр", filter: .data, enabled: true),
        Tile(kind: .values, caption: "своя картинка для кожного стану", filter: .data, enabled: true),
        Tile(kind: .pointer, caption: "три стрілки", filter: .gauges, enabled: true, preset: "clock"),
        Tile(kind: .image, caption: "PNG, фото", filter: .decor, enabled: true),
        Tile(kind: .animation, caption: "кадри, інтервал", filter: .decor, enabled: true),
        Tile(kind: .pointer, caption: "обертання", filter: .gauges, enabled: true),
        Tile(kind: .arc, caption: "шкала", filter: .gauges, enabled: true),
        Tile(kind: .line, caption: "шкала", filter: .gauges, enabled: true),
        Tile(kind: .widget, caption: "кілька шарів одним блоком", filter: .decor, enabled: true),
        Tile(kind: .slot, caption: "віджет на вибір на браслеті", filter: .decor, enabled: true),
    ]

    private var center: (Int, Int) { (project.meta.device.width / 2, project.meta.device.height / 2) }

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: 16) {
                    HStack(spacing: 8) {
                        ForEach(Filter.allCases) { f in
                            Button { filter = f } label: {
                                Text(loc(f.rawValue)).font(.subheadline.weight(filter == f ? .semibold : .medium))
                                    .padding(.horizontal, 14).frame(height: 32)
                                    .foregroundStyle(filter == f ? Color.white : Color.primary)
                                    .background(Capsule().fill(filter == f ? Color.accentColor : Color.editorTile))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 3), spacing: 10) {
                        ForEach(tiles.filter { (filter == .all || $0.filter == filter) && (query.isEmpty || $0.title.localizedCaseInsensitiveContains(query) || loc($0.caption).localizedCaseInsensitiveContains(query)) }) { t in
                            Button { if t.preset == "clock" { addClock() } else if t.preset == "cond" { showCond = true } else { choose(t.kind) } } label: { tile(t) }
                                .buttonStyle(.plain)
                                // довге натискання — «Як це виглядає»
                                .contextMenu {
                                    Button { if t.preset == "clock" { addClock() } else if t.preset == "cond" { showCond = true } else { choose(t.kind) } } label: { Label("Додати", systemImage: "plus") }
                                } preview: {
                                    GalleryPreviewCard(kind: t.kind, clock: t.preset == "clock", title: t.title)
                                }
                                .accessibilityLabel(Text(t.title))
                                .accessibilityHint(Text(loc(t.caption)))
                                .disabled(!t.enabled)
                                .opacity(t.enabled ? 1 : 0.45)
                        }
                    }
                    Text("Утримуйте плитку, щоб побачити, як виглядає елемент. Далі обираєте, які дані він показує: час, дата, кроки, пульс, погода, батарея та інші. Елемент з'являється по центру — його можна перетягнути й налаштувати.")
                        .font(.footnote).foregroundStyle(.secondary)
                }
                .padding(16)
            }
            .searchable(text: $query, prompt: "Пошук елемента")
            .navigationTitle("Додати елемент")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Скасувати") { dismiss() } } }
            .sheet(isPresented: $showCond) {
                ConditionPresetSheet(onPick: { preset, rules in
                    let c = center
                    project.edit { ConditionalElement.add($0, preset: preset, rules: rules, theme: theme, center: c) }
                    showCond = false
                    finish()
                }, onCustom: { rule in
                    let c = center
                    project.edit { ConditionalElement.addCustom($0, rule: rule, theme: theme, center: c) }
                    showCond = false
                    finish()
                })
            }
            .navigationDestination(isPresented: $showSource) {
                DataSourcePicker(current: nil, onPick: { src in if let k = pendingKind { add(k, source: src) } }, keepOpen: true, kind: pendingKind)
                    .navigationDestination(isPresented: $showWeather) {
                        WeatherAddView(project: project) { on, own in
                            let c = center
                            project.edit { WeatherIcons.add($0, on: on, own: own, theme: theme, center: c) }
                            finish()
                        }
                    }
            }
        }
        .imageSource(isPresented: $showPhoto, maxCount: 1, current: project) { imgs in
            // не стискати до розміру полотна: частина картинок має виходити за нього (шестерня тощо);
            // більше за maxImageSide — не додаємо (без стискання)
            guard let rgba = rgbaImages(imgs)?.first else { return }
            project.edit { ElementFactory.addImage($0, rgba, theme: theme, center: center) }
            finish()
        }
        .imageSource(isPresented: $showFrames, maxCount: 60, current: project) { imgs in
            // кадри одного розміру — як перший, без стискання
            guard let rgba = rgbaImages(imgs), let f0 = rgba.first else { return }
            let frames = rgba.map { ElementFactory.fit($0, w: f0.w, h: f0.h) }
            project.edit { ElementFactory.addAnimation($0, frames, interval: 100, theme: theme, center: center) }
            finish()
        }
        .imageSource(isPresented: $showValuePhotos, maxCount: 30, current: project) { imgs in
            guard let src = valuesSource, let rgba = rgbaImages(imgs), !rgba.isEmpty else { return }
            let c = center
            project.edit { ElementFactory.addValues($0, source: src, images: rgba, theme: theme, center: c) }
            finish()
        }
        .imageSource(isPresented: $showDigitPhotos, maxCount: 12, current: project) { imgs in
            guard let src = valuesSource, let rgba = rgbaImages(imgs), rgba.count >= 10 else { return }
            let c = center
            // 10 цифр, далі 11-й кадр — мінус, 12-й — крапка
            project.edit { ElementFactory.addDigitImages($0, source: src, images: Array(rgba.prefix(12)), theme: theme, center: c) }
            finish()
        }
        .confirmationDialog("Картинки для елемента", isPresented: $askValuesHow, titleVisibility: .visible) {
            Button("Шрифт") { howKind == .digits ? addDigitsByFont() : addValuesByFont() }
            Button("Свої картинки") { if howKind == .digits { showDigitPhotos = true } else { showValuePhotos = true } }
            if !howSets.isEmpty {
                Button("Набір з цього циферблата") { if howSets.count == 1 { useSet(howSets[0]) } else { askSet = true } }
            }
            Button("Скасувати", role: .cancel) {}
        } message: {
            Text(howSets.isEmpty ? "Шрифт — будь-який, з кольором, обвідкою, фоном-колом. Свої картинки — з Фото." : "Шрифт — будь-який, з кольором, обвідкою, фоном-колом. Свої картинки — з Фото. Набір — ті самі картинки, що вже є, без нових файлів.")
        }
        .confirmationDialog("Набір з цього циферблата", isPresented: $askSet, titleVisibility: .visible) {
            ForEach(howSets.indices, id: \.self) { i in
                let a = howSets[i]
                let who = ImageSets.usersTitle(project, a)
                Button(who.isEmpty ? (a.string("name") ?? "") : who) { useSet(a) }
            }
            Button("Скасувати", role: .cancel) {}
        }
        .sheet(item: Binding(get: { fontArtFor.map { NodeBox(node: $0) } }, set: { fontArtFor = $0?.node })) { box in
            FontArtSheet(project: project, res: box.node, onCancel: { project.undo() })
                .onDisappear { finish() }
        }
        .alert(loc("Зображення завелике"), isPresented: $showTooBig) {
            Button("OK", role: .cancel) {}
        } message: { Text(tooBigText) }
    }

    /// Картинки → RGBA без стискання; завелика (понад maxImageSide) — повідомлення й жодна не додається
    private func rgbaImages(_ imgs: [UIImage]) -> [RGBAImage]? {
        var out: [RGBAImage] = []
        for img in imgs {
            if let m = AssetFactory.tooBigMessage(img) { tooBigText = m; showTooBig = true; return nil }
            out.append(AssetFactory.fromUIImage(img, maxSide: CGFloat(Self.maxImageSide)))
        }
        return out
    }

    private func tile(_ t: Tile) -> some View {
        VStack(spacing: 6) {
            ElementIcon(kind: t.kind).frame(height: 44)
            Text(t.title).font(.footnote.weight(.semibold)).foregroundStyle(.primary)
                .lineLimit(1).minimumScaleFactor(0.7) // однакова висота всіх плиток
            Text(loc(t.caption)).font(.caption2).foregroundStyle(.secondary).multilineTextAlignment(.center)
                // підпис до двох рядків, місце під два рядки — в усіх плитках, тож висота однакова
                .lineLimit(2, reservesSpace: true).minimumScaleFactor(0.9)
        }
        .frame(maxWidth: .infinity)
        .padding(.vertical, 12).padding(.horizontal, 6)
        .background(RoundedRectangle(cornerRadius: 16).fill(Color.editorTile))
    }

    private func choose(_ k: ElementKind) {
        switch k {
        case .image: showPhoto = true
        case .animation: showFrames = true
        case .label: addLabel()
        case .widget:
            let c = center
            project.edit { WidgetSlots.addWidget($0, theme: theme, center: c, title: loc("Віджет")) }
            finish()
        case .slot:
            let c = center
            project.edit { WidgetSlots.addSlot($0, theme: theme, center: c, firstTitle: loc("Віджет")) }
            finish()
        default: pendingKind = k; showSource = true
        }
    }

    /// Напис одразу по центру; рядок, шрифт і колір — у властивостях
    private func addLabel() {
        let c = center
        let g = Generator(kind: .label, color: "#FFFFFF", fontSize: 28, weight: 600, style: "rounded", text: loc("Напис"))
        project.edit { ElementFactory.addLabel($0, gen: g, theme: theme, center: c) }
        finish()
    }

    private func addClock() {
        let c = center
        project.edit { ElementFactory.addAnalogClock($0, theme: theme, center: c) }
        finish()
    }

    private func add(_ k: ElementKind, source: String) {
        if k == .values && source == WeatherIcons.source { showWeather = true; return }
        if k == .values || k == .digits {
            // далі — звідки картинки: шрифт, свої, набір цього циферблата
            valuesSource = source
            howKind = k
            askValuesHow = true
            return
        }
        let c = center
        project.edit { p in
            switch k {
            case .digits:
                ElementFactory.addDigits(p, source: source, gen: Generator(kind: .digits, color: "#FFFFFF", fontSize: 48, weight: 700, style: "rounded"), theme: theme, center: c)
            case .pointer:
                ElementFactory.addPointer(p, source: source, gen: Generator(kind: .pointer, color: "#FFFFFF", width: 6, length: 80), theme: theme, center: c)
            case .arc:
                ElementFactory.addArc(p, source: source, gen: Generator(kind: .arc, color: "#30B455", bgColor: "#3A3A3C", radius: 60, width: 10), theme: theme, center: c)
            case .line:
                ElementFactory.addLine(p, source: source, gen: Generator(kind: .line, color: "#0A6CF0", bgColor: "#3A3A3C", width: 8, length: 140), theme: theme, center: c)
            default: break
            }
        }
        finish()
    }

    /// Скільки картинок у значків за значенням для джерела
    private func valueCount(_ src: String) -> Int {
        let l = src.lowercased()
        return l.contains("week") ? 7 : l.contains("month") ? 12 : l.contains("ampm") ? 2 : 5
    }

    /// Набори цього циферблата, що підходять новому елементу
    private var howSets: [XNode] {
        guard let src = valuesSource else { return [] }
        return howKind == .digits ? ImageSets.forDigits(project) : ImageSets.forValues(project, count: valueCount(src))
    }

    private func addDigitsByFont() {
        guard let src = valuesSource else { return }
        let c = center
        project.edit { ElementFactory.addDigits($0, source: src, gen: Generator(kind: .digits, color: "#FFFFFF", fontSize: 48, weight: 700, style: "rounded"), theme: theme, center: c) }
        finish()
    }

    /// Новий елемент бере вже наявний набір — без нових файлів
    private func useSet(_ arr: XNode) {
        guard let src = valuesSource, let f0 = ElementFactory.firstOf(project, arr), let an = arr.string("name") else { return }
        let c = center, k = howKind
        project.edit { p in
            if k == .digits { ElementFactory.addDigitImages(p, source: src, images: [f0], theme: theme, center: c, sharedArray: an) }
            else { ElementFactory.addValues(p, source: src, images: [f0], theme: theme, center: c, sharedArray: an) }
            ElementFactory.copyGenFromSet(p, an)
        }
        finish()
    }

    /// Елемент значків з порожніми картинками → одразу «Намалювати шрифтом»; скасували — прибираємо
    private func addValuesByFont() {
        guard let src = valuesSource else { return }
        let l = src.lowercased()
        let n = l.contains("week") ? 7 : l.contains("month") ? 12 : l.contains("ampm") ? 2 : 5
        let blank = (0..<n).map { _ in RGBAImage(w: 40, h: 40, px: [UInt8](repeating: 0, count: 40 * 40 * 4)) }
        let c = center
        project.edit { ElementFactory.addValues($0, source: src, images: blank, theme: theme, center: c) }
        fontArtFor = project.topLayout(theme).flatMap { project.element(of: $0) }
    }

    private func finish() {
        onAdded(project.topLayout(theme))
        dismiss()
    }
}

/// Значок типу елемента (як на макеті).
struct ElementIcon: View {
    let kind: ElementKind
    var body: some View { icon.neverMirrored() }

    @ViewBuilder private var icon: some View {
        switch kind {
        case .text, .label: Text("Aa").font(.system(size: 20, weight: .bold))
        case .digits: Text("10 24").font(.system(size: 18, weight: .heavy)).tracking(-0.5)
        case .image: Image(systemName: "photo").font(.system(size: 24))
        case .animation: Image(systemName: "square.stack").font(.system(size: 24))
        case .pointer: Image(systemName: "clock").font(.system(size: 26))
        case .arc:
            ZStack {
                Circle().trim(from: 0.0, to: 0.75).stroke(Color(.systemGray4), style: StrokeStyle(lineWidth: 5, lineCap: .round))
                Circle().trim(from: 0.0, to: 0.4).stroke(Color.green, style: StrokeStyle(lineWidth: 5, lineCap: .round))
            }
            .rotationEffect(.degrees(135)).frame(width: 32, height: 32)
        case .line:
            ZStack(alignment: .leading) {
                Capsule().fill(Color(.systemGray4)).frame(width: 34, height: 7)
                Capsule().fill(Color.accentColor).frame(width: 22, height: 7)
            }
        case .values: Image(systemName: "square.grid.2x2").font(.system(size: 24))
        case .widget: Image(systemName: "plus.rectangle").font(.system(size: 24))
        case .slot: Image(systemName: "rectangle.dashed").font(.system(size: 24))
        case .other: Image(systemName: "square").font(.system(size: 24))
        }
    }
}

// MARK: - Джерело даних

struct DataSourcePicker: View {
    let current: String?
    var onPick: (String) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var query = ""
    /// вибрана група ("" — усі)
    @State private var group = ""
    /// у потоці «Додати елемент» аркуш закриває сам себе
    var keepOpen = false
    /// для якого елемента — зверху «Найчастіше»
    var kind: ElementKind? = nil

    private static let recommended: [ElementKind: [String]] = [
        .digits: ["timeHour", "timeMinute", "dateDay", "dateMonth", "healthStepCount", "healthHeartRate", "systemStatusBattery"],
        .values: ["systemStatusBattery", "weatherCurrentWeather", "dateWeek", "systemStatusBluetooth"],
        .pointer: ["timeHour", "timeMinute", "timeSecond", "systemStatusBattery"],
        .arc: ["healthStepProgress", "healthCalorieProgress", "healthStandProgress", "systemStatusBattery", "healthHeartRate"],
        .line: ["systemStatusBattery", "healthStepProgress", "healthCalorieProgress", "healthStandProgress"],
    ]

    /// Приклад значення праворуч від назви
    static func example(_ s: String) -> String {
        let v = SampleData.value(s)
        let l = s.lowercased()
        if l.contains("progress") || l.contains("battery") || l.contains("humidity") { return "\(v) %" }
        if l.contains("heartrate") { return "\(v) bpm" }
        if l.contains("temperature") { return "\(v)°" }
        if ["timeHour", "timeMinute", "timeSecond"].contains(s) { return String(format: "%02d", v) }
        return "\(v)"
    }

    @State private var showUnknown = false
    @State private var showUnsupported = false
    @State private var askUnknown = false
    /// метрика, що чекає підтвердження («не перевірено» / «не підтримується»)
    @State private var pending: Metric?

    private func pick(_ s: String) { onPick(s); if !keepOpen { dismiss() } }

    private static func groupTitle(_ g: String) -> String {
        switch g {
        case "time": return loc("Час і дата")
        case "health": return loc("Здоров'я")
        case "weather": return loc("Погода")
        case "system": return loc("Система")
        default: return loc("Застосунки")
        }
    }

    private func sectionTitle(_ c: MetricCategory, total: Int) -> String {
        switch c {
        case .supported: return loc("Підтримуються")
        case .luaOnly: return loc("Лише для Lua-циферблатів") + " (\(total))"
        case .unknown: return loc("Невідомі / експериментальні")
        default: return loc("Не підтримуються Band 10")
        }
    }

    private func statusText(_ c: MetricCategory) -> String {
        switch c {
        case .supported: return loc("підтримується")
        case .luaOnly: return loc("лише Lua")
        case .unknown: return loc("невідома")
        default: return loc("не підтримується")
        }
    }

    /// Рядок метрики; status — розділ-статус у результатах пошуку
    private func metricRow(_ m: Metric, status: String?) -> some View {
        let s = m.name
        let can = MetricsCatalog.pickable(m)
        return Button {
            if MetricsCatalog.needsWarning(m) { pending = m } else { pick(s) }
        } label: {
            HStack(spacing: 12) {
                SourceTile(source: s)
                VStack(alignment: .leading, spacing: 1) {
                    Text(SampleData.title(s)).foregroundStyle(.primary)
                    Text(verbatim: s).font(.caption2).foregroundStyle(.secondary)
                    if status != nil || m.unreliable {
                        HStack(spacing: 4) {
                            if let status { Text(verbatim: status).foregroundStyle(.secondary) }
                            if m.unreliable { Text(loc("Дані не гарантовані")).foregroundStyle(.orange) }
                        }.font(.caption2)
                    }
                }
                Spacer()
                if can {
                    Text(verbatim: Self.example(s)).font(.caption.weight(.semibold)).monospacedDigit()
                        .padding(.horizontal, 7).padding(.vertical, 2)
                        .background(RoundedRectangle(cornerRadius: 5).fill(Color.editorTile))
                }
                if s == current { Image(systemName: "checkmark").font(.body.weight(.bold)).foregroundStyle(Color.accentColor) }
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        // роздільник — від лівого краю вмісту, а не від тексту після значка
        .alignmentGuide(.listRowSeparatorLeading) { _ in 0 }
        .disabled(!can)
        .opacity(can ? 1 : 0.5)
        .accessibilityLabel(Text(SampleData.title(s)))
    }

    private func groupChip(_ id: String, _ title: String) -> some View {
        let on = id == group
        return Button { group = id } label: {
            Text(verbatim: title).font(.subheadline.weight(on ? .semibold : .regular))
                .padding(.horizontal, 12).padding(.vertical, 6)
                .foregroundStyle(on ? Color.white : Color.primary)
                .background(Capsule().fill(on ? Color.accentColor : Color.editorTile))
        }
        .buttonStyle(.plain)
    }

    var body: some View {
        let searching = !query.trimmingCharacters(in: .whitespaces).isEmpty
        let sections = MetricsCatalog.sections(query: query, showUnknown: showUnknown, showUnsupported: showUnsupported, group: group)
        List {
            // перемикачі груп
            Section {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        groupChip("", loc("Усе"))
                        ForEach(MetricsCatalog.groups, id: \.self) { g in groupChip(g, Self.groupTitle(g)) }
                    }
                    .padding(.vertical, 2)
                }
            }
            .listRowInsets(EdgeInsets(top: 6, leading: 12, bottom: 6, trailing: 12))
            // невідомі й непідтримувані сховані, поки їх не ввімкнуть
            Section {
                Toggle(loc("Показати невідомі / експериментальні"), isOn: Binding(
                    get: { showUnknown },
                    set: { on in if on { askUnknown = true } else { showUnknown = false } }))
                Toggle(loc("Показати не підтримувані Band 10"), isOn: $showUnsupported)
            }
            if group.isEmpty, !searching, let k = kind, let rec = Self.recommended[k] {
                let items = rec.compactMap { MetricsCatalog.byName($0) }.filter { $0.category == .supported }
                if !items.isEmpty { Section(loc("Найчастіше")) { ForEach(items, id: \.name) { metricRow($0, status: nil) } } }
            }
            ForEach(sections, id: \.category) { sec in
                Section {
                    // усередині розділу — за групами (час і дата, здоров'я, погода, система, застосунки)
                    ForEach(MetricsCatalog.groups, id: \.self) { g in
                        let items = sec.items.filter { $0.group == g }
                        if !items.isEmpty {
                            Text(Self.groupTitle(g)).font(.caption.weight(.semibold)).foregroundStyle(.secondary)
                                .listRowSeparator(.hidden)
                            ForEach(items, id: \.name) { metricRow($0, status: searching ? statusText(sec.category) : nil) }
                        }
                    }
                } header: {
                    Text(sectionTitle(sec.category, total: sec.total))
                }
            }
        }
        .searchable(text: $query, prompt: "Пошук")
        .navigationTitle("Що показувати")
        .navigationBarTitleDisplayMode(.inline)
        .alert(loc("Не перевірено на Band 10. Увімкнути невідомі метрики?"), isPresented: $askUnknown) {
            Button(loc("Увімкнути")) { showUnknown = true }
            Button(loc("Скасувати"), role: .cancel) {}
        }
        .alert(pending?.category == .unknown
               ? loc("Не перевірено на Band 10. Усе одно вибрати?")
               : loc("Band 10 не підтримує цю метрику: на браслеті вона може не працювати. Усе одно вибрати?"),
               isPresented: Binding(get: { pending != nil }, set: { if !$0 { pending = nil } })) {
            Button(loc("Вибрати")) { if let m = pending { pick(m.name) }; pending = nil }
            Button(loc("Скасувати"), role: .cancel) { pending = nil }
        }
    }
}

/// Плитка зі значком групи джерела
struct SourceTile: View {
    let source: String
    var body: some View {
        Image(systemName: SampleData.metricSymbol(source))
            .font(.system(size: 15, weight: .medium))
            .foregroundStyle(Color.accentColor)
            .frame(width: 30, height: 30)
            .background(RoundedRectangle(cornerRadius: 7).fill(Color.editorTile))
    }
}

/// Кнопка «Що показує»: значок групи, назва (і технічне імʼя, якщо є назва), приклад значення, стрілка
struct SourceButton: View {
    let source: String
    var action: () -> Void
    var body: some View {
        Button(action: action) {
            HStack(spacing: 12) {
                SourceTile(source: source)
                VStack(alignment: .leading, spacing: 1) {
                    Text(verbatim: SampleData.title(source)).font(.subheadline.weight(.semibold)).foregroundStyle(.primary).lineLimit(1)
                    if SampleData.title(source) != source { Text(verbatim: source).font(.caption2.monospaced()).foregroundStyle(.secondary).lineLimit(1) }
                    if MetricsCatalog.byName(source)?.unreliable == true { Text(loc("Дані не гарантовані")).font(.caption2).foregroundStyle(.orange).lineLimit(1) }
                }
                Spacer(minLength: 6)
                Text(verbatim: DataSourcePicker.example(source)).font(.caption.weight(.semibold)).monospacedDigit()
                    .padding(.horizontal, 7).padding(.vertical, 2)
                    .background(RoundedRectangle(cornerRadius: 5).fill(Color.editorTile))
                Image(systemName: "chevron.forward").font(.footnote.weight(.semibold)).foregroundStyle(.tertiary)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }
}

// MARK: - Заміна картинки

// MARK: - Шари

/// Підпис шару в списку: джерело даних, текст напису або ім'я ресурсу
func layerSubtitle(_ p: FaceProject, _ res: XNode?) -> String {
    if let s = res?.string("source") { return SampleData.title(s) }
    let name = res?.string("name") ?? ""
    if let g = p.meta.generators[name], g.kind == .label { return "«" + g.text + "»" }
    return name
}

struct LayersSheet: View {
    @ObservedObject var project: FaceProject
    let theme: Int
    @Binding var selected: XNode?
    @Environment(\.dismiss) private var dismiss
    @State private var tab = 0

    var body: some View {
        NavigationStack {
            VStack(spacing: 0) {
                Picker("", selection: $tab) {
                    Text("Шари").tag(0)
                    Text("Зображення").tag(1)
                }
                .pickerStyle(.segmented)
                .padding(.horizontal, 16).padding(.vertical, 8)
                if tab == 0 { layers } else { ImagesList(project: project, theme: theme, selected: $selected) }
            }
            .navigationTitle(tab == 0 ? loc("Шари") : loc("Зображення"))
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Готово") { dismiss() } } }
        }
    }

    private var layers: some View {
            List {
                // «Циферблат» — завжди зверху: назва, фон, кольори циферблата
                Section {
                    Button { selected = nil; dismiss() } label: {
                        HStack(spacing: 12) {
                            Image("TabWatch").renderingMode(.template).resizable().scaledToFit().frame(width: 24, height: 24).frame(width: 36).foregroundStyle(Color.accentColor)
                            VStack(alignment: .leading, spacing: 1) {
                                Text("Циферблат").foregroundStyle(.primary).fontWeight(.semibold)
                                Text("Назва, фон, кольори, файл").font(.caption).foregroundStyle(.secondary)
                            }
                            Spacer()
                            if selected == nil { Image(systemName: "checkmark").foregroundStyle(Color.accentColor) }
                        }
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .moveDisabled(true).deleteDisabled(true)
                }
                Section {
                let ls = Array(project.editableLayouts(theme).reversed())
                ForEach(Array(ls.enumerated()), id: \.offset) { _, l in
                    let res = project.element(of: l)
                    Button { selected = l; dismiss() } label: {
                        HStack(spacing: 12) {
                            ElementIcon(kind: ElementKind.of(res, in: project)).frame(width: 36).foregroundStyle(.secondary)
                            VStack(alignment: .leading, spacing: 1) {
                                Text(ElementKind.of(res, in: project).title).foregroundStyle(.primary)
                                Text(layerSubtitle(project, res)).font(.caption).foregroundStyle(.secondary)
                            }
                            Spacer()
                            if l === selected { Image(systemName: "checkmark").foregroundStyle(Color.accentColor) }
                        }
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                }
                .onMove { from, to in
                    guard let f = from.first else { return }
                    let n = ls.count
                    let moving = ls[f]
                    // список перевернутий: верхній рядок — останній шар
                    let target = n - (to > f ? to - 1 : to) - 1
                    project.edit { ElementFactory.move($0, layout: moving, theme: theme, to: target) }
                }
                .onDelete { idx in
                    for i in idx {
                        let l = ls[i]
                        if l === selected { selected = nil }
                        project.edit { ElementFactory.delete($0, layout: l, theme: theme) }
                    }
                }
                }
            }
            .environment(\.editMode, .constant(.active))
    }
}

// MARK: - Фон

struct BackgroundSheet: View {
    @ObservedObject var project: FaceProject
    let theme: Int
    /// «Вибрати на полотні» — виділити шар фону в редакторі
    var onSelect: (XNode) -> Void = { _ in }
    @Environment(\.dismiss) private var dismiss
    @State private var showPick = false

    /// Шар фонового фото (ресурс «background…») цього екрана
    private var bgLayout: XNode? {
        project.layouts(theme).first { ($0.string("ref") ?? "").dropFirst().hasPrefix("background") }
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    ColorRow(title: "Колір фону", hex: project.theme(theme)?.string("bgColor") ?? "#000000") { h in
                        project.edit { $0.theme(theme)?.set("bgColor", h) }
                    }
                }
                if let l = bgLayout {
                    let res = project.resource(ref: l.string("ref"))
                    let img = res?.string("src").flatMap { ProjectImages.uiImage(project, $0) }
                    Section {
                        HStack(spacing: 14) {
                            Group {
                                if let img { Image(uiImage: img).resizable().scaledToFill() } else { Color.black }
                            }
                            .frame(width: 40, height: 100)
                            .clipShape(Capsule())
                            .overlay(Capsule().stroke(Color(.systemGray3), lineWidth: 2))
                            VStack(alignment: .leading, spacing: 2) {
                                Text("Фонове зображення")
                                if let img {
                                    Text(verbatim: loc("Найнижчий шар") + " · " + ltr("\(Int(img.size.width * img.scale)) × \(Int(img.size.height * img.scale))"))
                                        .font(.footnote).foregroundStyle(.secondary)
                                }
                            }
                        }
                        .padding(.vertical, 4)
                        .alignmentGuide(.listRowSeparatorLeading) { _ in 0 }
                        Button { showPick = true } label: {
                            Label("Замінити…", systemImage: "arrow.triangle.2.circlepath")
                        }
                        .alignmentGuide(.listRowSeparatorLeading) { _ in 0 }
                        Button { onSelect(l); dismiss() } label: {
                            Label("Вибрати на полотні", systemImage: "arrow.up.and.down.and.arrow.left.and.right")
                        }
                        .alignmentGuide(.listRowSeparatorLeading) { _ in 0 }
                        Button(role: .destructive) {
                            project.edit { ElementFactory.delete($0, layout: l, theme: theme) }
                        } label: {
                            Label("Видалити", systemImage: "trash")
                        }
                        .alignmentGuide(.listRowSeparatorLeading) { _ in 0 }
                    } footer: {
                        Text("Фото закриває весь екран і стає найнижчим шаром. Його можна рухати й масштабувати — частини за межами екрана обрізаються лише під час збирання.")
                    }
                } else {
                    Section {
                        Button { showPick = true } label: {
                            Label("Фонове зображення", systemImage: "photo")
                        }
                    } footer: {
                        Text("Фото закриває весь екран і стає найнижчим шаром. Його можна рухати й масштабувати — частини за межами екрана обрізаються лише під час збирання.")
                    }
                }
            }
            .navigationTitle("Фон")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Готово") { dismiss() } } }
        }
        .imageSource(isPresented: $showPick, maxCount: 1, current: project) { imgs in
            guard let img = imgs.first else { return }
            Task { @MainActor in
                let dev = project.meta.device
                // зменшена так, щоб закрити весь екран, але ціла (не обрізана) і по центру — її можна рухати;
                // те, що за межами екрана, обрізається лише під час збирання
                let s = max(CGFloat(dev.width) / img.size.width, CGFloat(dev.height) / img.size.height)
                let w = max(dev.width, Int((img.size.width * s).rounded(.up))), h = max(dev.height, Int((img.size.height * s).rounded(.up)))
                let rgba = AssetFactory.render(w, h) { _ in img.draw(in: CGRect(x: 0, y: 0, width: w, height: h)) }
                let old = bgLayout
                project.edit { p in
                    // «Замінити…» — нове фото на місці старого, а не другим шаром
                    if let old { ElementFactory.delete(p, layout: old, theme: theme) }
                    let name = ElementFactory.addImageResource(p, rgba, base: "background")
                    guard let th = p.theme(theme) else { return }
                    let l = XNode("Layout")
                    l.set("ref", "@" + name).set("x", int: (dev.width - w) / 2).set("y", int: (dev.height - h) / 2)
                    let first = th.kids.firstIndex { $0.tag == "Layout" } ?? th.kids.count
                    th.kids.insert(l, at: first)
                }
                dismiss()
            }
        }
    }
}

// MARK: - Перегляд

struct PreviewView: View {
    @ObservedObject var project: FaceProject
    let theme: Int
    /// Кольоровий варіант, вибраний на полотні
    let variant: Int
    /// Показ на браслеті; `off` — редактор без BandFace, перемикача немає
    @ObservedObject var band: BandPreviewState
    @Environment(\.dismiss) private var dismiss
    @Environment(\.displayScale) private var displayScale
    @State private var renderer: FaceRenderer?
    @State private var sprites: [SpriteLayer] = []
    @State private var bandID = "editor-" + UUID().uuidString

    /// Анімація на темі: шари між анімаціями малюються раз на секунду (живий час), а сама анімація —
    /// кадрами з циферблата в UIImageView (без перемальовування всього екрана 16 разів на секунду)
    struct SpriteLayer {
        let index: Int
        let x: CGFloat, y: CGFloat
        let frames: [UIImage]
        let duration: Double
        let repeats: Int
    }

    private var hasBand: Bool { band !== BandPreviewState.off }
    private var showsOnBand: Bool { hasBand && band.enabled && band.inEditor }

    var body: some View {
        GeometryReader { geo in
            let dev = project.meta.device
            // місце під перемикач (52) і відступ до нього (30); підказка під ним заходить у нижню системну смугу
            let hint = hasBand && !band.enabled
            let below: CGFloat = hasBand ? 82 + (hint ? max(0, 60 - 2 * geo.safeAreaInsets.bottom) : 0) : 0
            // рівно під фізичні пікселі капсули на весь екран
            let fit = min((geo.size.width - 80) / CGFloat(dev.width), (geo.size.height - (hasBand ? 41 : 80) - below) / CGFloat(dev.height))
            ZStack {
                Color.black.ignoresSafeArea()
                VStack(spacing: 30) {
                    TimelineView(.periodic(from: Date(), by: 1)) { _ in
                        face(fit)
                            .frame(width: CGFloat(dev.width) * fit, height: CGFloat(dev.height) * fit)
                            .clipped()
                            .faceCapsule(onBand: band.shown == bandID)
                    }
                    if hasBand { bandToggle(hint: hint) }
                }
            }
        }
        .background(Color.black.ignoresSafeArea())
        .onAppear {
            let r = FaceRenderer(project)
            r.colorVariant = variant
            r.live = true
            renderer = r
            sprites = project.layouts(theme).enumerated().compactMap { i, l in
                guard let res = project.resource(ref: l.string("ref")), res.tag == "Sprite" else { return nil }
                let frames = r.frames(r.pick(res.string("ref"))).map { UIImage(cgImage: $0) }
                guard frames.count > 1 else { return nil }
                let ms = Double(max(16, Int(res.int("interval", 100))))
                return SpriteLayer(index: i, x: CGFloat(l.int("x")), y: CGFloat(l.int("y")), frames: frames,
                                   duration: ms * Double(frames.count) / 1000, repeats: Int(res.int("repeatCount")))
            }
        }
        // на браслет іде одна картинка — така, якою циферблат є зараз; малюється лише тут, коли показ увімкнено
        .task(id: showsOnBand) {
            guard showsOnBand else { band.hide(bandID); return }
            let r = FaceRenderer(project)
            r.colorVariant = variant
            r.live = true
            let face = project, look = theme, color = variant
            var animation: (@Sendable () -> Data?)?
            if FacePreviews.isAnimated(face, theme: look) { animation = { FacePreviews.bandAnimation(face, theme: look, variant: color) } }
            band.show(bandID, image: r.render(theme: theme).0, keep: false, animation: animation)
        }
        .onDisappear { band.hide(bandID) }
        .onTapGesture { dismiss() }
        .accessibilityLabel("Попередній перегляд. Торкніться, щоб закрити.")
    }

    /// Циферблат шарами: статичні частини між анімаціями й самі анімації
    private func face(_ fit: CGFloat) -> some View {
        let r = renderer ?? {
            let r = FaceRenderer(project)
            r.colorVariant = variant
            r.live = true
            return r
        }()
        let scale = max(1, fit * displayScale), count = project.layouts(theme).count
        let still = (0...sprites.count).map { n -> UIImage? in
            let from = n == 0 ? 0 : sprites[n - 1].index + 1
            let to = n == sprites.count ? count : sprites[n].index
            // найнижча частина — завжди: у ній тло циферблата
            guard n == 0 || from < to else { return nil }
            return r.render(theme: theme, scale: scale, layers: { $0 >= from && $0 < to }, opaque: n == 0).0
        }
        return ZStack(alignment: .topLeading) {
            ForEach(still.indices, id: \.self) { n in
                if let image = still[n] { Image(uiImage: image).resizable() }
                if n < sprites.count {
                    let s = sprites[n]
                    SpriteFramesView(frames: s.frames, duration: s.duration, repeats: s.repeats)
                        .frame(width: (s.frames.first?.size.width ?? 0) * fit, height: (s.frames.first?.size.height ?? 0) * fit)
                        .offset(x: s.x * fit, y: s.y * fit)
                }
            }
        }
        .neverMirrored()
    }

    /// Показ на браслеті; поки вимкнено на Головній — неактивний, з підказкою
    private func bandToggle(hint: Bool) -> some View {
        Toggle(isOn: Binding(get: { band.enabled && band.inEditor }, set: { band.setInEditor($0) })) {
            Text(loc("Показувати на пристрої")).foregroundStyle(.white)
        }
        .disabled(!band.enabled)
        .opacity(band.enabled ? 1 : 0.45)
        .padding(.leading, 20)
        .padding(.trailing, 14)
        .frame(height: 52)
        .background(Capsule().fill(Color(white: 0.11)))
        // дотик до самого рядка перегляд не закриває
        .contentShape(Capsule())
        .onTapGesture {}
        .overlay(alignment: .top) {
            if hint {
                Text(loc("Спершу ввімкніть «Показувати превʼю» в меню на Головній"))
                    .font(.footnote)
                    .foregroundStyle(Color(white: 0.6))
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
                    .offset(y: 65)
            }
        }
        .padding(.horizontal, 36)
    }
}

/// Кадри анімації (UIImageView: програє сама, без перемальовування SwiftUI)
struct SpriteFramesView: UIViewRepresentable {
    let frames: [UIImage]
    let duration: Double
    let repeats: Int

    func makeUIView(context: Context) -> UIImageView {
        let v = UIImageView()
        v.contentMode = .scaleToFill
        v.layer.magnificationFilter = .linear
        v.animationImages = frames
        v.animationDuration = duration
        v.animationRepeatCount = max(0, repeats)
        v.image = repeats > 0 ? frames.last : frames.first
        v.startAnimating()
        return v
    }

    func updateUIView(_ v: UIImageView, context: Context) {}
}
