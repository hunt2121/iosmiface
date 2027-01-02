import SwiftUI
import UIKit
import BandFaceKit

/// Одне зображення на сторінці циферблата.
struct FacePreview: Identifiable {
    let id = UUID()
    let title: String
    let image: UIImage?
}

/// Варіант циферблата для перемикача на сторінці («Англійська · 12 год»)
struct StoreVariantOption: Equatable {
    let key: String
    let label: String
}

/// Циферблат у магазині з сервера — вибраним варіантом (пристрій, мова, формат часу).
/// Файл варіанта завантажується лише під час встановлення.
struct StoreFace: Identifiable {
    let id: String          // ID циферблата на браслеті (вибраного варіанта)
    let name: String
    let kinds: [String]     // назви категорій мовою інтерфейсу
    let version: String     // «1.1»; вища за встановлену — з'являється «Оновити»
    let about: String
    let price: String?      // nil — безкоштовний; інакше ID покупки App Store
    var preview: UIImage?
    var added: Date?          // коли з'явився в магазині (для сортування за датою)
    var bands: [Int] = [10]   // підтримувані моделі Smart Band
    var previews: [FacePreview] = []   // зображення на сторінці: основний екран і «Завжди на екрані»
    /// Анімація основного екрана (GIF), спільна для картки й сторінки
    var animation: Data?
    /// ID запису магазину: незмінний при зміні варіанта
    var key = ""
    /// Розмір файла варіанта з сервера
    var size = 0
    /// Варіант із сервера: звідки завантажити файл і превʼю
    var remote: RemoteCatalog.Variant?
    /// ID усіх варіантів запису на браслеті
    var allIDs: Set<String> = []
    var variantKey: String?
    var variantOptions: [StoreVariantOption] = []
    /// Ключі категорій (для фільтра)
    var kindKeys: [String] = []
    /// Коли опубліковано поточну версію
    var updated: Date?
    /// Кольори циферблата («#RRGGBB») і стилі з превʼю для кожного кольору
    var colors: [String] = []
    var styles: [StoreStyle] = []
    /// «Що нового» в поточній версії (мовою телефона)
    var whatsNew = ""
    /// Ціна з App Store («39,99 ₴»); nil — товару немає (застосунок не з App Store)
    var priceText: String?
    /// Платний і вже куплений
    var owned = false

    var storeKey: String { key.isEmpty ? id : key }
    var ids: Set<String> { allIDs.isEmpty ? [id] : allIDs }
    var isFree: Bool { price == nil }
    /// Платний і ще не куплений: на кнопці — ціна
    var needsPurchase: Bool { price != nil && !owned }
    var sizeText: String { ByteCountFormatter.string(fromByteCount: Int64(size), countStyle: .file) }
    /// «Band 10 · 11»
    var bandsText: String { ltr("Band " + bands.map(String.init).joined(separator: " · ")) }
    /// «1,2 MB · v1.1»
    var meta: String { ltr("\(sizeText) · v\(version)") }
    /// Що показати на кнопці замість «Встановити»
    var buyText: String? { needsPurchase ? (priceText ?? String(localized: "Платний")) : nil }
}

extension FaceFile {
    /// Превью з файла, один раз зменшене під капсулу на екрані (3x),
    /// щоб прокрутка й анімації не працювали з великим зображенням
    func previewImage() -> UIImage? {
        guard let cg = try? decodePreview()?.makeCGImage() else { return nil }
        let full = UIImage(cgImage: cg)
        return full.preparingThumbnail(of: CGSize(width: 330, height: 780)) ?? full
    }
}

/// Каталог магазину — з сервера (StoreRemote.swift)
enum StoreCatalog {}

/// Записи про встановлені циферблати: «ID=версія», через кому.
enum InstalledFaces {
    /// «ID=версія» через кому; старі записи — ціле число або без версії
    static func parse(_ raw: String) -> [String: String] {
        var map: [String: String] = [:]
        for part in raw.split(separator: ",") {
            let pair = part.split(separator: "=")
            if pair.count == 2 { map[String(pair[0])] = String(pair[1]) }
            else if pair.count == 1 { map[String(pair[0])] = "1" }
        }
        return map
    }

    static func encode(_ map: [String: String]) -> String {
        map.sorted { $0.key < $1.key }.map { "\($0.key)=\($0.value)" }.joined(separator: ",")
    }
}

/// Передогляд циферблата в капсулі з рамкою ззовні, як корпус браслета.
/// Той самий вигляд на вкладці «Циферблати», в магазині й на сторінці циферблата.
struct FaceCapsule: View {
    let image: UIImage?
    /// Циферблат зараз на екрані браслета — рамка зелена
    var active = false
    /// Превʼю цього циферблата зараз видно на браслеті — рамка синя
    var onBand = false
    /// Анімоване превʼю (GIF) — програється замість картинки
    var animation: Data? = nil

    var body: some View {
        ZStack {
            Capsule(style: .continuous).fill(Color.black)
            if let animation {
                FaceAnimationView(gif: animation)
            } else if let image {
                // UIImageView: програє й анімовані превʼю
                FaceImageView(image: image)
            } else {
                Image("TabWatch").resizable().scaledToFit()
                    .frame(width: 30)
                    .foregroundStyle(Color(white: 0.4))
            }
        }
        .frame(width: 96, height: 236)
        .clipShape(Capsule(style: .continuous))
        .padding(3)
        .background(Capsule(style: .continuous).fill(onBand ? FaceFrame.previewColor : active ? Color.okGreen : Color.gray.opacity(0.45)))
    }
}

/// Стан кнопки циферблата.
enum StoreAction {
    case install, update, installed, installing
}

/// Сторінка магазину. Equatable: SwiftUI перемальовує її лише при зміні даних,
/// а не при кожному оновленні головного екрана.
struct StoreView: View, Equatable {
    static func == (a: StoreView, b: StoreView) -> Bool {
        a.faces.map(\.id) == b.faces.map(\.id) && a.installed == b.installed
            && a.faces.map(\.preview).elementsEqual(b.faces.map(\.preview), by: { $0 === $1 })
            && a.faces.map { $0.animation?.count } == b.faces.map { $0.animation?.count }
            && a.installingID == b.installingID && a.busy == b.busy
            && a.progress == b.progress && a.progressText == b.progressText
            && a.activeID == b.activeID
            && a.openKey == b.openKey
    }

    let faces: [StoreFace]
    let installed: [String: String]
    let installingID: String?
    let busy: Bool
    let progress: Double
    let progressText: String
    let onInstall: (StoreFace) -> Void
    let onRefresh: () async -> Void
    /// Який циферблат зараз на екрані пристрою
    var activeID: String? = nil
    /// Вибрати / видалити циферблат магазину (nil — успіх, інакше текст помилки)
    var onActivate: (StoreFace) async -> String? = { _ in nil }
    var onDelete: (StoreFace) async -> String? = { _ in nil }
    /// Сторінка циферблата, яку просять відкрити ззовні (меню «Встановлені» на Головній); після відкриття — onOpened
    var openKey: String? = nil
    var onOpened: () -> Void = {}
    /// «Змінити в редакторі»: копія циферблата відкривається на вкладці «Редактор»
    var onEdit: (StoreFace) -> Void = { _ in }
    /// Інший варіант циферблата (мова, формат часу) — ключ варіанта
    var onVariant: (StoreFace, String) -> Void = { _, _ in }
    /// Категорії каталогу (ключ, назва) — у порядку з сервера
    var categories: [(String, String)] = []

    @State private var path: [String] = []
    @State private var filter = "all"
    /// Сортування на час роботи застосунку (після перезапуску знову «Спочатку нові»);
    /// reversed — протилежний до звичного напрямок
    @State private var sortKey = StoreSort.date.rawValue
    @State private var sortReversed = false
    /// Перегляди й завантаження всіх записів — для сортування й капсули на картці;
    /// одразу збережені з диска, потім свіжі з сервера (не відповів — лишаються збережені)
    @State private var stats: [String: StoreServer.FaceStats] = StoreServer.cachedStats()
    private let columns = [GridItem(.flexible(), spacing: 12), GridItem(.flexible(), spacing: 12)]


    private var shown: [StoreFace] {
        let filtered = faces.filter { f in
            switch filter {
            case "all": return true
            case "paid": return !f.isFree
            case "free": return f.isFree
            default: return f.kindKeys.contains(filter)
            }
        }
        return (StoreSort(rawValue: sortKey) ?? .date).sorted(filtered, reversed: sortReversed, stats: stats)
    }

    private func state(_ f: StoreFace) -> StoreAction {
        if busy && installingID == f.id { return .installing }
        if let v = installed[f.id] { return StoreVersions.older(v, than: f.version) ? .update : .installed }
        return .install
    }

    var body: some View {
        NavigationStack(path: $path) {
            ScrollView {
                let items = shown
                Group {
                    if items.isEmpty {
                        Text("Нічого не знайдено")
                            .foregroundStyle(.secondary)
                            .frame(maxWidth: .infinity)
                            .padding(.top, 40)
                    } else {
                        LazyVGrid(columns: columns, spacing: 12) {
                            ForEach(items) { item in
                                NavigationLink(value: item.storeKey) {
                                    card(item)
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                }
                .padding(.horizontal, 16)
                .padding(.top, 4)
                .padding(.bottom, 16)
            }
            .refreshable { await onRefresh(); await loadStats() }
            .task { await loadStats() }
            .background(Color(.systemGroupedBackground))
            // Без фільтра — «Магазин», з фільтром — його назва («Платні», «Безкоштовні», «Цифровий»…)
            .navigationTitle(filter == "all" ? String(localized: "Магазин")
                             : filterOptions.first { $0.0 == filter }?.1 ?? String(localized: "Магазин"))
            .inlineLargeTitle()
            .navigationDestination(for: String.self) { id in
                if let item = faces.first(where: { $0.storeKey == id }) {
                    StoreDetailView(item: item,
                                    state: state(item),
                                    installedVersion: installed[item.id],
                                    busy: busy,
                                    progress: progress,
                                    progressText: progressText,
                                    onInstall: onInstall,
                                    isActive: item.id == activeID,
                                    onSelect: { await onActivate(item) },
                                    onDelete: { await onDelete(item) },
                                    onEdit: { onEdit(item) },
                                    onVariant: { onVariant(item, $0) })
                }
            }
            .modifier(StoreToolbar(filter: $filter, filters: filterOptions,
                                   sortKey: $sortKey, sortReversed: $sortReversed))
            .onChange(of: openKey) { key in
                // «Відкрити сторінку» з меню на Головній: переходимо на сторінку циферблата
                guard let key else { return }
                path = [key]
                onOpened()
            }
        }
    }

    /// Числа для сортування за переглядами й завантаженнями
    private func loadStats() async {
        stats = await StoreServer.stats()
    }

    /// Пункти фільтра: (ідентифікатор, назва)
    private var filterOptions: [(String, String)] {
        [("all", String(localized: "Усі")), ("paid", String(localized: "Платні")),
         ("free", String(localized: "Безкоштовні"))] + categories.filter { c in faces.contains { $0.kindKeys.contains(c.0) } }
    }

    private func card(_ item: StoreFace) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            // від капсули до букв назви — стільки ж, скільки від верху картки до капсули (12 + 10 відступу картки)
            FaceCapsule(image: item.preview, active: item.id == activeID, animation: item.animation)
                .frame(maxWidth: .infinity)
                .padding(.top, 12)
                .padding(.bottom, Self.capsuleToName)

            VStack(alignment: .leading, spacing: 0) {
                // кольори циферблата — кружечки праворуч від назви
                HStack(spacing: 6) {
                    Text(item.name)
                        .font(.subheadline.weight(.semibold))
                        .lineLimit(1)
                    Spacer(minLength: 0)
                    ColorDots(colors: item.colors)
                }
                // розмір і версія — завжди; кількість стилів — праворуч
                HStack(spacing: 6) {
                    Text(verbatim: infoText(item))
                    Spacer(minLength: 0)
                    if item.styles.count > 1 { Text(verbatim: StoreText.styles(item.styles.count)) }
                }
                .font(.caption)
                .foregroundStyle(.secondary)
                .lineLimit(1)
            }
            .padding(.horizontal, 2)
            .padding(.bottom, 8)

            // перегляди й завантаження — під тонкою лінією, рівно посередині між нею і кнопкою; завжди
            // (ще не відкривали чи чисел немає зовсім — 0); і під час встановлення теж
            Divider().padding(.horizontal, 2)
            StoreStatsCardRow(stats: stats[item.storeKey] ?? StoreServer.FaceStats(views: 0, downloads: 0))
            FaceActionButton(state: state(item), price: item.buyText, busy: busy,
                             progress: progress, progressText: progressText) {
                onInstall(item)
            }
        }
        .padding(10)
        .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
            .fill(Color(.secondarySystemGroupedBackground)))
        .contentShape(RoundedRectangle(cornerRadius: 26, style: .continuous))
    }

    /// Відступ під капсулою до рамки рядка назви: щоб від капсули до верху великих літер назви було 22 pt —
    /// як від верху картки до капсули. Рядок назви 20 pt заввишки, текст у ньому по центру;
    /// над великими літерами в рамці тексту — ascender − capHeight
    private static let capsuleToName: CGFloat = {
        let f = UIFont.systemFont(ofSize: UIFont.preferredFont(forTextStyle: .subheadline).pointSize, weight: .semibold)
        return max(0, 22 - (f.ascender - f.capHeight))   // як у редакторі: рядок назви — заввишки з текст
    }()

    /// «1,2 MB · v1.1», для оновлення — «1,2 MB · v1.0 → 1.1»
    private func infoText(_ item: StoreFace) -> String {
        if let v = installed[item.id], StoreVersions.older(v, than: item.version) {
            return ltr("\(item.sizeText) · v\(v) → \(item.version)")
        }
        return item.meta
    }
}

/// Кнопка внизу картки: «Встановити», прогрес, «Встановлено», «Оновити».
struct FaceActionButton: View {
    let state: StoreAction
    let price: String?
    let busy: Bool
    let progress: Double
    let progressText: String
    var height: CGFloat = 36
    let action: () -> Void

    var body: some View {
        switch state {
        case .installing:
            // На сторінці циферблата (велика кнопка) смужка й текст такі самі, як на головній:
            // смужка 12 pt, текст footnote на 4 pt нижче, відступи 14 pt. У картці магазину — 8 pt і відступи 6 pt
            let large = height >= 50
            InstallProgress(progress: progress, text: progressText, large: large)
                .padding(.horizontal, large ? 14 : 6)
                .frame(height: height)
        case .installed:
            HStack(spacing: 6) {
                Image(systemName: "checkmark")
                Text("Встановлено")
            }
            .font(.subheadline.weight(.semibold))
            .foregroundStyle(.secondary)
            .frame(maxWidth: .infinity)
            .frame(height: height)
            .background(Capsule().fill(Color(.systemGroupedBackground)))
        case .update:
            Button(action: action) {
                HStack(spacing: 6) {
                    Image(systemName: "arrow.down.to.line")
                    Text("Оновити")
                }
                .font(.subheadline.weight(.semibold))
                .frame(maxWidth: .infinity)
                .frame(height: height)
                .foregroundStyle(.white)
                .background(Capsule().fill(Color.accentColor))
                .capsuleGlass(tint: Color.accentColor)
            }
            .buttonStyle(.plain)
            .disabled(busy)
        case .install:
            Button(action: action) {
                Text(price ?? String(localized: "Встановити"))
                    .font(.subheadline.weight(.semibold))
                    .frame(maxWidth: .infinity)
                    .frame(height: height)
                    .foregroundStyle(.white)
                    .background(Capsule().fill(Color.accentColor))
                    .capsuleGlass(tint: Color.accentColor)
            }
            .buttonStyle(.plain)
            .disabled(busy)
        }
    }
}

/// Сторінка циферблата: назва в панелі, кілька зображень, відомості, кнопка й опис.
struct StoreDetailView: View {
    let item: StoreFace
    let state: StoreAction
    let installedVersion: String?
    let busy: Bool
    let progress: Double
    let progressText: String
    let onInstall: (StoreFace) -> Void
    /// Циферблат зараз на екрані браслета
    var isActive = false
    /// «Вибрати» (зробити активним) і «Видалити з браслета»: nil — успіх, інакше текст помилки
    var onSelect: () async -> String? = { nil }
    var onDelete: () async -> String? = { nil }
    /// «Змінити в редакторі»
    var onEdit: () -> Void = {}
    /// Інший варіант (мова, формат часу)
    var onVariant: (String) -> Void = { _ in }

    private enum Work { case select, delete }
    @State private var working: Work?
    /// Вибрані стиль і колір (лише перегляд: на браслеті вибираються після встановлення)
    @State private var style = 0
    @State private var color = 0
    /// Перемальовує превʼю, коли вибраний стиль чи колір завантажився
    @State private var loadedLook = 0
    @State private var askDelete = false
    @State private var error: String?
    /// Показ на браслеті кнопкою вгорі сторінки
    @EnvironmentObject private var band: BandPreview
    /// Перегляди й завантаження запису (з сервера)
    @State private var stats: StoreServer.FaceStats?

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                previews

                // «Розмір · Версія · Пристрої», під лінією — завантаження й перегляди (та сама плашка)
                VStack(spacing: 0) {
                    HStack(spacing: 0) {
                        infoColumn("Розмір", item.sizeText)
                        Divider().frame(height: 34)
                        infoColumn("Версія", item.version)
                        Divider().frame(height: 34)
                        infoColumn("Пристрої", item.bandsText)
                    }
                    .padding(.vertical, 16)
                    Divider().padding(.horizontal, 8)
                    StoreStatsLine(stats: stats ?? StoreServer.FaceStats(views: 0, downloads: 0))
                        .padding(.vertical, 12)
                }
                .padding(.horizontal, 8)
                .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
                    .fill(Color(.secondarySystemGroupedBackground)))

                // Кілька мов — вибір; за замовчуванням підібрано під телефон
                if item.variantOptions.count > 1 {
                    HStack(spacing: 0) {
                        // назва варіанта — завжди в один рядок; якщо тісно — обрізається трикрапкою лише вона
                        Text("Мова")
                            .fixedSize()
                        Spacer(minLength: 15)   // безпечний відступ до назви варіанта
                        Picker("Мова", selection: Binding(get: { item.variantKey ?? "" }, set: { onVariant($0) })) {
                            ForEach(item.variantOptions, id: \.key) { Text($0.label).tag($0.key) }
                        }
                        .pickerStyle(.menu)
                        .labelsHidden()
                        .disabled(state == .installing)
                        .lineLimit(1)
                        .truncationMode(.tail)
                    }
                    .padding(.leading, 16)
                    .padding(.trailing, 6)
                    .frame(height: 52)
                    .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
                        .fill(Color(.secondarySystemGroupedBackground)))
                }

                actions

                if let error {
                    Text(error)
                        .font(.footnote)
                        .foregroundStyle(Color.errorRed)
                        .padding(.horizontal, 4)
                }

                // «Що нового» — тим, у кого стара версія
                if state == .update && !item.whatsNew.isEmpty {
                    VStack(alignment: .leading, spacing: 6) {
                        Text("Що нового у версії \(item.version)").font(.headline)
                        Text(item.whatsNew).font(.subheadline).foregroundStyle(.secondary)
                    }
                    .padding(16)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
                        .fill(Color(.secondarySystemGroupedBackground)))
                }

                Text(item.about)
                    .font(.subheadline)
                    .foregroundStyle(.secondary)
                    .padding(.horizontal, 4)

                information

                editRow

                // Видалення — окремо внизу, далеко від основних кнопок; лише для встановленого
                if installedVersion != nil && state != .installing {
                    deleteRow
                }
            }
            .padding(EdgeInsets(top: 4, leading: 16, bottom: 16, trailing: 16))
        }
        .background(Color(.systemGroupedBackground))
        .navigationTitle(item.name)
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .navigationBarTrailing) {
                BandPreviewButton(screen: .store, title: false, blocked: busy || bandLook == nil) {
                    guard let bandLook else { return }
                    error = nil
                    band.toggle(.store, bandLook.id, image: bandLook.image) { error = $0 }
                }
            }
        }
        // відкрили сторінку: +1 перегляд, потім числа (перемикання мови — той самий запис, не рахується вдруге)
        .task(id: item.key) {
            if stats == nil { stats = StoreServer.cachedStats()[item.key] }
            await StoreServer.sendView(item.key)
            stats = await StoreServer.stats()[item.key] ?? StoreServer.FaceStats(views: 0, downloads: 0)
        }
        .alert(String(localized: "Видалити \(item.name) з пристрою?"), isPresented: $askDelete) {
            Button("Видалити", role: .destructive) { run(.delete) }
            Button("Скасувати", role: .cancel) {}
        } message: {
            Text("Встановити його знову можна з магазину.")
        }
    }

    /// Не встановлено — «Встановити»; встановлено — «✓ Встановлено» і поруч «Вибрати» або «✓ На екрані»
    @ViewBuilder private var actions: some View {
        if state == .installed {
            HStack(spacing: 10) {
                slot(Label("Встановлено", systemImage: "checkmark"))
                    .foregroundStyle(.secondary)
                if isActive {
                    slot(Label("На екрані", systemImage: "checkmark"))
                        .foregroundStyle(Color.okGreen)
                } else {
                    Button { run(.select) } label: {
                        Text("Вибрати")
                            .font(.subheadline.weight(.semibold))
                            .opacity(working == .select ? 0 : 1)
                            .overlay { if working == .select { ProgressView().tint(.white) } }
                            .frame(maxWidth: .infinity)
                            .frame(height: 52)
                            .foregroundStyle(.white)
                            .background(Capsule().fill(Color.accentColor))
                            .capsuleGlass(tint: Color.accentColor)
                    }
                    .buttonStyle(.plain)
                    .disabled(working != nil || busy)
                }
            }
        } else {
            FaceActionButton(state: state, price: item.buyText, busy: busy,
                             progress: progress, progressText: progressText, height: 52) {
                onInstall(item)
            }
        }
    }

    private func slot(_ label: some View) -> some View {
        label
            .font(.subheadline.weight(.semibold))
            .frame(maxWidth: .infinity)
            .frame(height: 52)
            .background(Capsule().fill(Color(.secondarySystemGroupedBackground)))
    }

    /// Копія циферблата в редакторі (з власним ID — оригінал на пристрої не зміниться)
    private var editRow: some View {
        Button(action: onEdit) {
            VStack(spacing: 2) {
                // значок по центру висоти великих літер тексту: зсув лише малюнка, розкладка тексту не змінюється
                HStack(spacing: 6) {
                    Image("TabEditor").resizable().scaledToFit().frame(width: 18, height: 18)
                        .offset(y: { let f = UIFont.preferredFont(forTextStyle: .body); return (f.ascender - f.capHeight / 2) - f.lineHeight / 2 }())
                    Text("Змінити в редакторі")
                }
                .font(.body.weight(.semibold))
                Text("Буде створено копію — оригінал не зміниться")
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
            .foregroundStyle(Color.accentColor)
            .frame(maxWidth: .infinity)
            .frame(height: 64)
            .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
                .fill(Color(.secondarySystemGroupedBackground)))
            .contentShape(RoundedRectangle(cornerRadius: 26, style: .continuous))
        }
        .buttonStyle(.plain)
        .disabled(state == .installing)
    }

    private var deleteRow: some View {
        Button { askDelete = true } label: {
            Text("Видалити з пристрою")
                .opacity(working == .delete ? 0 : 1)
                .overlay { if working == .delete { ProgressView() } }
                .foregroundStyle(Color.errorRed)
                .frame(maxWidth: .infinity)
                .frame(height: 52)
                .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
                    .fill(Color(.secondarySystemGroupedBackground)))
                .contentShape(RoundedRectangle(cornerRadius: 26, style: .continuous))
        }
        .buttonStyle(.plain)
        .disabled(working != nil || busy)
    }

    /// Імʼя вибраного вигляду для показу на браслеті
    private func lookID(_ main: String?) -> String {
        "store/\(item.id)/\(item.version)/\(item.variantKey ?? "")/\(style)/\(color)/\(main ?? "")"
    }

    private func run(_ work: Work) {
        guard working == nil else { return }
        working = work
        error = nil
        Task {
            let result = work == .select ? await onSelect() : await onDelete()
            working = nil
            error = result
        }
    }

    /// Є що вибирати: кілька стилів або кольорів
    private var styleColors: [String] {
        guard item.styles.indices.contains(style), !item.styles[style].colors.isEmpty else { return item.colors }
        return item.styles[style].colors
    }
    private var hasLooks: Bool { item.styles.count > 1 || styleColors.count > 1 }

    /// Превʼю вибраного стилю й кольору; на головній завантажено лише основне — решта тут, усі одразу після відкриття
    private var previews: some View {
        let look = item.look(style: style, color: color)
        let cache = StorePreviewCache.shared
        let main = style == 0 && color == 0 ? (item.preview ?? cache.image(look?.main)) : cache.image(look?.main)
        let gif = color == 0 ? (style == 0 ? item.animation : nil) ?? cache.gif(item.styles.indices.contains(style) ? item.styles[style].anim : nil) : nil
        return VStack(spacing: 18) {
            HStack(alignment: .top, spacing: 28) {
                VStack(spacing: 10) {
                    FaceCapsule(image: main, onBand: band.shown != nil && band.shown == lookID(look?.main), animation: gif)
                    Text("Звичайний").font(.footnote.weight(.medium)).foregroundStyle(.secondary)
                }
                if look?.aod != nil || (item.styles.isEmpty && item.previews.count > 1) {
                    VStack(spacing: 10) {
                        FaceCapsule(image: cache.image(look?.aod) ?? (item.previews.count > 1 ? item.previews[1].image : nil))
                        Text("Завжди на екрані").font(.footnote.weight(.medium)).foregroundStyle(.secondary)
                    }
                }
            }
            // перемальовуються лише превʼю, коли довантажились; перемикачі не створюються заново посеред анімації
            .id(loadedLook)
            // перемикач стилів, кольори й підпис — з однаковими відступами між собою;
            // без вибору стилю й кольору блоку немає зовсім (інакше під превʼю зайвий відступ)
            if hasLooks {
            LookPicker(styles: item.styles.map { $0.name }, colors: styleColors, style: Binding(get: { style }, set: { n in
                // колір лишається, якщо він є в новому стилі, інакше — основний (перший) цього стилю
                let hex = styleColors.indices.contains(color) ? styleColors[color] : nil
                let next = item.styles.indices.contains(n) && !item.styles[n].colors.isEmpty ? item.styles[n].colors : item.colors
                style = n
                color = hex.flatMap { next.firstIndex(of: $0) } ?? 0
            }), color: $color, pickerInset: 16)
                .onChange(of: style) { _ in
                    if color >= styleColors.count { color = 0 }
                }
            }
        }
        .frame(maxWidth: .infinity)
        // знизу від букв останнього рядка до краю картки — стільки ж, скільки зверху до превʼю:
        // рамка рядка тексту нижче букв на висоту виносних елементів шрифту
        .padding(.top, 22)
        .padding(.bottom, 22 + UIFont.preferredFont(forTextStyle: hasLooks ? .caption1 : .footnote).descender)
        .background(RoundedRectangle(cornerRadius: 30, style: .continuous)
            .fill(Color(.secondarySystemGroupedBackground)))
        .task(id: "\(item.variantKey ?? "")/\(style)/\(color)") {
            let look = item.look(style: style, color: color)
            let anim = color == 0 && item.styles.indices.contains(style) ? item.styles[style].anim : nil
            if await StorePreviewCache.shared.load(png: [look?.main, look?.aod].compactMap { $0 }, gif: [anim].compactMap { $0 }) {
                loadedLook += 1
            }
        }
        // інший стиль, колір чи мова — браслет одразу показує новий вигляд; встановили — кнопка вимикається
        .onChange(of: bandLook?.id) { _ in
            if let bandLook { band.update(.store, bandLook.id, image: bandLook.image) } else if installedVersion != nil { band.off(.store) }
        }
        .onDisappear { band.off(.store) }
        // одразу після відкриття сторінки — усі стилі й кольори, щоб перемикання не чекало завантаження
        .task(id: item.variantKey ?? "") {
            var png: [String] = [], gif: [String] = []
            for s in item.styles.indices {
                if let a = item.styles[s].anim { gif.append(a) }
                for c in item.styles[s].previews.indices {
                    guard let look = item.look(style: s, color: c) else { continue }
                    png.append(look.main)
                    if let a = look.aod { png.append(a) }
                }
            }
            if await StorePreviewCache.shared.load(png: png, gif: gif) {
                loadedLook += 1
            }
        }
    }

    /// Що покаже кнопка «Превʼю»: вигляд, вибраний тут. Встановлений циферблат на браслеті й так є: для нього вона недоступна
    private var bandLook: (id: String, image: UIImage)? {
        guard installedVersion == nil else { return nil }
        let look = item.look(style: style, color: color), first = style == 0 && color == 0 ? item.preview : nil
        guard let image = look == nil ? item.preview : StorePreviewCache.shared.image(look?.main) ?? first else { return nil }
        return (lookID(look?.main), image)
    }

    /// «Інформація»: плитки сумісності, вигляду, мови й дати, під ними категорії
    private var information: some View {
        StoreInfoTiles(item: item)
    }

    private func infoColumn(_ title: LocalizedStringKey, _ value: String) -> some View {
        VStack(spacing: 4) {
            Text(title)
                .font(.caption)
                .foregroundStyle(.secondary)
            Text(value)
                .font(.callout.weight(.semibold))
                .lineLimit(1)
                .minimumScaleFactor(0.7)
        }
        .frame(maxWidth: .infinity)
    }
}

/// Сортування магазину (порядок у меню). Звичний напрямок: дата — спочатку нові,
/// перегляди й завантаження — спочатку більше (числа з сервера; при рівних — новіші вище).
enum StoreSort: String, CaseIterable {
    case date, views, downloads

    var title: String {
        switch self {
        case .date: return String(localized: "Дата")
        case .views: return String(localized: "Перегляди")
        case .downloads: return String(localized: "Завантаження")
        }
    }

    func direction(reversed: Bool) -> String {
        switch self {
        case .date: return reversed ? String(localized: "Спочатку старі") : String(localized: "Спочатку нові")
        case .views: return reversed ? String(localized: "Менше переглядів") : String(localized: "Більше переглядів")
        case .downloads: return reversed ? String(localized: "Менше завантажень") : String(localized: "Більше завантажень")
        }
    }

    func sorted(_ faces: [StoreFace], reversed: Bool, stats: [String: StoreServer.FaceStats]) -> [StoreFace] {
        let byDate = faces.sorted { ($0.added ?? .distantPast) > ($1.added ?? .distantPast) }
        let result: [StoreFace]
        switch self {
        case .date:
            result = byDate
        case .views, .downloads:
            func count(_ f: StoreFace) -> Int {
                guard let s = stats[f.storeKey] else { return 0 }
                return self == .views ? s.views : s.downloads
            }
            // стабільне сортування поверх дати: при рівних числах новіші лишаються вище
            result = byDate.enumerated().sorted { a, b in
                let (x, y) = (count(a.element), count(b.element))
                return x != y ? x > y : a.offset < b.offset
            }.map(\.element)
        }
        return reversed ? result.reversed() : result
    }
}

/// Кнопка категорій і сортування на UIKit-меню. SwiftUI-меню не вміє водночас системну галочку й підпис
/// (рядок із галочкою втрачає підпис, а рядок із підписом показує галочку як велику іконку) і не оновлює
/// відкрите меню. UIMenu вміє все: заголовок секції «Категорія», галочку + підпис з напрямком,
/// пункти сортування, після яких меню лишається відкритим і одразу показує новий стан.
private struct FilterSortMenuButton: UIViewRepresentable {
    let filters: [(String, String)]
    @Binding var filter: String
    @Binding var sortKey: String
    @Binding var sortReversed: Bool

    func makeUIView(context: Context) -> UIButton {
        let button = UIButton(type: .system)
        button.showsMenuAsPrimaryAction = true
        button.setContentHuggingPriority(.required, for: .horizontal)
        configure(button)
        return button
    }

    func updateUIView(_ button: UIButton, context: Context) {
        configure(button)
    }

    private func configure(_ button: UIButton) {
        let active = filter != "all"
        let config = UIImage.SymbolConfiguration(textStyle: .body, scale: .large)
            .applying(UIImage.SymbolConfiguration(weight: .medium))
        button.setImage(UIImage(systemName: active ? "line.3.horizontal.decrease.circle.fill"
                                                   : "line.3.horizontal.decrease", withConfiguration: config),
                        for: .normal)
        button.tintColor = active ? .tintColor : .label
        let menu = makeMenu()
        button.menu = menu
        // Якщо меню відкрите (пункти сортування його не закривають) — показуємо новий стан одразу
        button.contextMenuInteraction?.updateVisibleMenu { _ in menu }
    }

    private func makeMenu() -> UIMenu {
        let categories = filters.map { item in
            UIAction(title: item.1, state: item.0 == filter ? .on : .off) { _ in filter = item.0 }
        }
        let sorts = StoreSort.allCases.map { sort -> UIAction in
            let selected = sort.rawValue == sortKey
            // Напрямок — лише під вибраним пунктом
            let subtitle = selected ? sort.direction(reversed: sortReversed) : nil
            let action = UIAction(title: sort.title, subtitle: subtitle, attributes: [.keepsMenuPresented],
                                  state: selected ? .on : .off) { _ in
                if selected { sortReversed.toggle() } else { sortKey = sort.rawValue; sortReversed = false }
            }
            return action
        }
        return UIMenu(children: [
            UIMenu(title: String(localized: "Категорія"), options: .displayInline, children: categories),
            UIMenu(title: String(localized: "Сортувати"), options: .displayInline, children: sorts)
        ])
    }
}

/// Панель магазину: кнопка фільтра й сортування (меню «Встановлені» тепер на Головній).
private struct StoreToolbar: ViewModifier {
    @Binding var filter: String
    let filters: [(String, String)]
    @Binding var sortKey: String
    @Binding var sortReversed: Bool

    func body(content: Content) -> some View {
        content.toolbar {
            // фільтр — праворуч поруч із меню «Встановлено»: ліворуч великий заголовок (у рядку кнопок),
            // а кнопка зліва ховалась у меню «…»
            ToolbarItem(placement: .navigationBarTrailing) {
                FilterSortMenuButton(filters: filters, filter: $filter,
                                     sortKey: $sortKey, sortReversed: $sortReversed)
                    .frame(width: 32, height: 32)
                    .accessibilityLabel(Text("Фільтр"))
            }
        }
    }
}

/// Меню «Встановлені» (системне): швидка дія «Оновити», циферблати з магазину й інші на пристрої
/// (у кожного підменю з діями), сам пристрій. Живе на Головній.
struct InstalledMenu: View {
    /// «Останній раз був заряджений 3 дні тому» (українські форми: 1 день, 2–4 дні, 5+ днів)
    static func lastChargeText(_ date: Date?) -> String {
        guard let date else { return String(localized: "Дата останньої зарядки невідома") }
        let days = Calendar.current.dateComponents([.day], from: Calendar.current.startOfDay(for: date),
                                                   to: Calendar.current.startOfDay(for: Date())).day ?? 0
        if days <= 0 { return String(localized: "Останній раз був заряджений сьогодні") }
        if days == 1 { return String(localized: "Останній раз був заряджений учора") }
        let word: String
        switch CountWords.form(days) {
        case 0: word = String(localized: "день")
        case 1: word = String(localized: "дні")
        default: word = String(localized: "днів")
        }
        return String(localized: "Останній раз був заряджений \(days) \(word) тому")
    }

    let onRefresh: () -> Void
    let menuFaces: [StoreFace]
    let activeID: String?
    let onOpen: (StoreFace) -> Void
    let onSelect: (BandFace) -> Void
    let onDeleteRequest: (BandFace) -> Void
    let otherFaces: [BandFace]
    let deviceName: String
    let deviceInfo: BandInfo

    var body: some View {
        Menu {
            // Швидка дія — один рядок угорі меню (значок праворуч малює система)
            Section {
                // окремий рядок: англійською тут «Refresh», а на кнопках оновлення версії «Update»
                Button { onRefresh() } label: { Label("Оновити (меню)", systemImage: "arrow.clockwise") }
            }

            // Циферблати з магазину
            Section("Встановлено") {
                if menuFaces.isEmpty {
                    Text("Циферблатів з магазину на пристрої немає")
                }
                ForEach(menuFaces) { item in
                    let face = BandFace(id: item.id, name: item.name,
                                        isActive: item.id == activeID, canDelete: true)
                    Menu {
                        Button { onOpen(item) } label: {
                            Label("Відкрити сторінку", systemImage: "arrow.up.forward.app")
                        }
                        if !face.isActive {
                            Button { onSelect(face) } label: {
                                Label("Вибрати", systemImage: "checkmark.circle")
                            }
                        }
                        Button(role: .destructive) { onDeleteRequest(face) } label: {
                            Label("Видалити з пристрою", systemImage: "trash")
                        }
                    } label: {
                        Text(item.name)
                        Text(verbatim: item.meta)
                        Image(uiImage: MenuThumb.image(key: item.id, preview: item.preview, active: face.isActive))
                            .renderingMode(.original)
                    }
                }
            }

            // Інші циферблати на пристрої (з Mi Fitness і вбудований)
            if !otherFaces.isEmpty {
                Section("Інші на пристрої") {
                    ForEach(otherFaces) { face in
                        Menu {
                            if !face.isActive {
                                Button { onSelect(face) } label: {
                                    Label("Вибрати", systemImage: "checkmark.circle")
                                }
                            }
                            if face.canDelete {
                                Button(role: .destructive) { onDeleteRequest(face) } label: {
                                    Label("Видалити з пристрою", systemImage: "trash")
                                }
                            }
                        } label: {
                            Text(face.name)
                            Text(verbatim: face.note)
                            Image(uiImage: face.id == BandFace.standardID
                                  ? MenuThumb.image(key: "standard", preview: UIImage(named: "StandardFace"), active: face.isActive)
                                  : MenuThumb.image(key: "other:" + face.id, preview: FaceThumbCache.image(for: face.id), active: face.isActive))
                                .renderingMode(.original)
                        }
                    }
                }
            }

            // Пристрій: назва й іконка, під ними заряд або «Заряджається»; у підменю — остання зарядка
            Section {
                Menu {
                    Text(Self.lastChargeText(deviceInfo.lastCharge))
                } label: {
                    Text(verbatim: deviceName)
                    if deviceInfo.charging == true {
                        Text("Заряджається")
                    } else if let battery = deviceInfo.battery {
                        Text("Заряд \(battery)%")
                    }
                    Image("TabWatch")
                }
            }
        } label: {
            Image("IconInstalled")
                .resizable()
                .frame(width: 23, height: 23)
        }
        .accessibilityLabel(Text("Встановлені"))
    }
}

/// Кнопка «Превʼю» вгорі екрана: показує вибраний циферблат на браслеті, поки її не натиснуть знову.
/// На Головній — з написом (поки сторінку не прокручено), на сторінці циферблата — лише значок.
struct BandPreviewButton: View {
    let screen: BandPreview.Screen
    let title: Bool
    /// Стоїть в одній скляній кнопці з «Встановлені» (Головну прокручено, iOS 26)
    var joined = false
    /// Показувати нічого: циферблата немає, він уже встановлений або саме щось ставиться
    let blocked: Bool
    let action: () -> Void
    @EnvironmentObject private var band: BandPreview

    private var on: Bool { band.screen == screen }
    private static var word: String { String(localized: "Превʼю (кнопка)") }

    /// Напис є лише там, де він не заважає назві екрана (на збільшеному екрані iPhone місця може не бути)
    private static var wordFits: Bool {
        func width(_ text: String, _ font: UIFont) -> CGFloat { (text as NSString).size(withAttributes: [.font: font]).width }
        let heading = width(String(localized: "Головна"), .systemFont(ofSize: 34, weight: .bold))
        let button = 16 + 12.5 + 7 + width(word, .systemFont(ofSize: 17, weight: .semibold)) + 16
        // поля екрана, «Встановлені» 44, проміжки між кнопками й до назви
        return 16 + heading + 12 + button + 10 + 44 + 16 <= UIScreen.main.bounds.width
    }

    var body: some View {
        // суцільно синя кнопка відокремилася б від сусідньої, тому в спільній — синій кружок під значком
        // у спільній — окрема гілка: система бачить заміну кнопки й плавно склеює її із сусідньою, навіть коли превʼю вимкнене
        if shared { button } else if on { button.glassProminentStyle() } else { button }
    }

    private var shared: Bool { if #available(iOS 26, *) { return joined } else { return false } }

    private var button: some View {
        Button(action: action) {
            if title && Self.wordFits {
                HStack(spacing: 7) {
                    icon(width: 12.5, height: 24)
                    Text(Self.word).font(.system(size: 17, weight: .semibold)).lineLimit(1).fixedSize()
                }
            } else if on && shared {
                icon(width: 23, height: 24).foregroundStyle(.white)
                    .background { Circle().fill(Color.accentColor).frame(width: 36, height: 36) }
            } else {
                icon(width: 23, height: 24)
            }
        }
        .disabled(!on && (blocked || !band.linked || band.installing))
        .accessibilityLabel(Text(Self.word))
        .accessibilityAddTraits(on ? .isSelected : [])
    }

    /// Поки на браслет ставиться міні-застосунок, на місці значка крутиться коло
    private func icon(width: CGFloat, height: CGFloat) -> some View {
        Image("IconBandPreview").resizable().scaledToFit()
            .opacity(on && band.installing ? 0 : 1)
            .frame(width: width, height: height)
            .overlay { if on && band.installing { ProgressView().controlSize(.small).tint(.white) } }
    }
}

/// Чи прокручено сторінку від верху (iOS 18+). Два пороги, щоб стан не перемикався туди-сюди, коли панель міняє висоту
struct ScrolledDown: ViewModifier {
    @Binding var isOn: Bool

    func body(content: Content) -> some View {
        if #available(iOS 18, *) {
            content.onScrollGeometryChange(for: Int.self) { geo in
                let y = geo.contentOffset.y + geo.contentInsets.top
                return y < 2 ? 0 : (y > 10 ? 2 : 1)
            } action: { _, place in
                guard place != 1, isOn != (place == 2) else { return }
                withAnimation(.easeInOut(duration: 0.2)) { isOn = place == 2 }
            }
        } else {
            content
        }
    }
}

/// Циферблат на пристрої для меню «Встановлено» (з магазину чи ні)
struct BandFace: Identifiable, Equatable {
    let id: String
    let name: String
    let isActive: Bool
    let canDelete: Bool
    /// Другий рядок у меню: «Mi Fitness» або «Вбудований»
    var note: String = "Mi Fitness"

    /// Стандартний циферблат Smart Band 10 (є на браслеті завжди, видалити не можна)
    static let standardID = "120917353510"
}

private enum MenuThumb {
    private static var cache: [String: UIImage] = [:]

    /// Капсула в квадраті 30×30; в активного — зелений кружечок із галочкою в куті
    static func image(key id: String, preview: UIImage?, active: Bool = false) -> UIImage {
        // превʼю може змінитися (намальоване з ресурсів замість вбудованого) — воно теж у ключі
        let key = id + (active ? ":a" : "") + (preview.map { ":\(ObjectIdentifier($0).hashValue)" } ?? "")
        if let cached = cache[key] { return cached }
        let side: CGFloat = 30
        let capsule = CGRect(x: (side - 13) / 2, y: 0, width: 13, height: side)
        let format = UIGraphicsImageRendererFormat()
        format.scale = 3
        let image = UIGraphicsImageRenderer(size: CGSize(width: side, height: side), format: format).image { ctx in
            let cg = ctx.cgContext
            cg.saveGState()
            let path = UIBezierPath(roundedRect: capsule, cornerRadius: capsule.width / 2)
            UIColor.black.setFill()
            path.fill()
            path.addClip()
            if let preview {
                let scale = max(capsule.width / preview.size.width, capsule.height / preview.size.height)
                let size = CGSize(width: preview.size.width * scale, height: preview.size.height * scale)
                preview.draw(in: CGRect(x: capsule.midX - size.width / 2, y: capsule.midY - size.height / 2,
                                        width: size.width, height: size.height))
            } else {
                // Заглушка без превʼю: темно-сіра капсула з простим годинником (коло й дві стрілки)
                UIColor(white: 28 / 255, alpha: 1).setFill()
                path.fill()
                let c = CGPoint(x: capsule.midX, y: capsule.midY), r: CGFloat = 13 / 3
                cg.setLineCap(.round)
                cg.setStrokeColor(UIColor(white: 150 / 255, alpha: 1).cgColor)
                cg.setLineWidth(1.6 / 3)
                cg.strokeEllipse(in: CGRect(x: c.x - r, y: c.y - r, width: r * 2, height: r * 2))
                cg.setStrokeColor(UIColor(white: 200 / 255, alpha: 1).cgColor)
                cg.setLineWidth(1.8 / 3)
                // одна лінія: стрілки зʼєднані в центрі без розриву, кінці круглі
                cg.setLineJoin(.round)
                cg.move(to: CGPoint(x: c.x, y: c.y - 9 / 3))
                cg.addLine(to: c)
                cg.addLine(to: CGPoint(x: c.x + 6 / 3, y: c.y + 3 / 3))
                cg.strokePath()
                // маленька точка в центрі
                cg.setFillColor(UIColor(white: 200 / 255, alpha: 1).cgColor)
                cg.fillEllipse(in: CGRect(x: c.x - 1.2 / 3, y: c.y - 1.2 / 3, width: 2.4 / 3, height: 2.4 / 3))
            }
            cg.restoreGState()
            // Обведення в 1 фізичний піксель усередині капсули — як у плиток налаштувань
            // (біле, прозорість 40 % згори → 22 % знизу); активний позначає лише галочка
            let line: CGFloat = 1 / format.scale
            let border = UIBezierPath(roundedRect: capsule.insetBy(dx: line / 2, dy: line / 2),
                                      cornerRadius: (capsule.width - line) / 2)
            cg.saveGState()
            cg.setLineWidth(line)
            cg.addPath(border.cgPath)
            cg.replacePathWithStrokedPath()
            cg.clip()
            let colors = [UIColor.white.withAlphaComponent(0.4).cgColor,
                          UIColor.white.withAlphaComponent(0.22).cgColor] as CFArray
            if let gradient = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: colors, locations: [0, 1]) {
                cg.drawLinearGradient(gradient, start: CGPoint(x: 0, y: capsule.minY),
                                      end: CGPoint(x: 0, y: capsule.maxY), options: [])
            }
            cg.restoreGState()
            if active {
                let badge = CGRect(x: side - 13, y: side - 13, width: 12, height: 12)
                // Тонший проміжок між галочкою й капсулою
                UIColor.systemBackground.setFill()
                UIBezierPath(ovalIn: badge.insetBy(dx: -0.5, dy: -0.5)).fill()
                UIColor(Color.okGreen).setFill()
                UIBezierPath(ovalIn: badge).fill()
                let check = UIBezierPath()
                check.move(to: CGPoint(x: badge.minX + 3.2, y: badge.midY + 0.2))
                check.addLine(to: CGPoint(x: badge.minX + 5.3, y: badge.midY + 2.2))
                check.addLine(to: CGPoint(x: badge.maxX - 2.9, y: badge.minY + 3.6))
                check.lineWidth = 1.6
                check.lineCapStyle = .round
                check.lineJoinStyle = .round
                UIColor.white.setStroke()
                check.stroke()
            }
        }.withRenderingMode(.alwaysOriginal)
        cache[key] = image
        return image
    }
}
