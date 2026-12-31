import SwiftUI
import UIKit
import CryptoKit
import BandFaceKit

/// Каталог магазину з сервера (catalog.json, формат 3). Запис має варіанти — окремий .bin на мову,
/// порядок дати й пристрій; телефон сам вибирає підхожий (див. StoreVariants). У варіанта — кольори
/// циферблата й стилі з превʼю для кожного кольору.
struct RemoteCatalog: Codable {
    let categories: [Category]
    let faces: [Entry]

    struct Category: Codable {
        let key: String
        let name: [String: String]
    }

    struct Entry: Codable {
        let id: String
        let version: String
        let whatsNew: [String: String]?
        let updated: String?
        let added: String?
        let name: [String: String]
        let about: [String: String]
        let kinds: [String]
        let price: String?
        let bands: [Int]
        let variants: [String: Variant]
    }

    struct Variant: Codable {
        let faceId: String
        let size: Int
        let sha256: String
        let langs: [String]
        /// Порядок дати на циферблаті: "dmy", "mdy" (США) або nil — не важливо
        let date: String?
        let bands: [Int]?
        let download: String
        let colors: [String]
        let styles: [Style]
    }

    struct Style: Codable {
        let name: String
        let colors: [String]
        let previews: [Preview]
        let anim: String?

        init(from d: Decoder) throws {
            let c = try d.container(keyedBy: CodingKeys.self)
            name = try c.decode(String.self, forKey: .name)
            colors = try c.decodeIfPresent([String].self, forKey: .colors) ?? []
            previews = try c.decode([Preview].self, forKey: .previews)
            anim = try c.decodeIfPresent(String.self, forKey: .anim)
        }
    }

    struct Preview: Codable {
        let main: String
        let aod: String?
    }
}

/// Адреса сервера магазину — у Info.plist (BandFaceStoreURL, задається в project.yml).
/// Порожня — магазин порожній.
enum StoreServer {
    static let base: URL? = {
        guard var s = Bundle.main.object(forInfoDictionaryKey: "BandFaceStoreURL") as? String else { return nil }
        s = s.trimmingCharacters(in: .whitespaces)
        while s.hasSuffix("/") { s.removeLast() }
        return s.isEmpty ? nil : URL(string: s)
    }()

    private static let dir: URL = {
        let d = FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask)[0].appendingPathComponent("Store")
        try? FileManager.default.createDirectory(at: d, withIntermediateDirectories: true)
        return d
    }()
    /// Файл каталогу для моделі браслета (nil — модель невідома, повний каталог)
    private static func catalogFile(_ band: Int?) -> URL {
        dir.appendingPathComponent(band.map { "catalog-v3-b\($0).json" } ?? "catalog-v3.json")
    }
    private static let catalogFileNames: Set<String> = ["catalog-v3.json", "catalog-v3-b10.json", "catalog-v3-b11.json"]

    /// Останній завантажений каталог для цієї моделі — для запуску без мережі й миттєвого перемикання браслета
    static func cachedCatalog(band: Int? = nil) -> RemoteCatalog? {
        guard base != nil, let d = try? Data(contentsOf: catalogFile(band)) else { return nil }
        return try? JSONDecoder().decode(RemoteCatalog.self, from: d)
    }

    /// Каталог лише для моделі браслета (сервер віддає лише потрібні); nil — усе
    static func fetchCatalog(band: Int? = nil) async throws -> RemoteCatalog {
        guard let base else { throw URLError(.badURL) }
        var comps = URLComponents(url: base.appendingPathComponent("catalog.json"), resolvingAgainstBaseURL: false)!
        if let band { comps.queryItems = [URLQueryItem(name: "band", value: String(band))] }
        var r = URLRequest(url: comps.url!)
        r.cachePolicy = .reloadRevalidatingCacheData
        let (data, response) = try await URLSession.shared.data(for: r)
        guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw URLError(.badServerResponse) }
        let catalog = try JSONDecoder().decode(RemoteCatalog.self, from: data)
        try? data.write(to: catalogFile(band), options: .atomic)
        prune(catalog)
        return catalog
    }

    /// Перегляди й завантаження запису (усі мови разом)
    struct FaceStats: Decodable, Equatable {
        let views: Int
        let downloads: Int
    }
    private struct StatsResponse: Decodable { let stats: [String: FaceStats] }

    /// Відкрили картку циферблата: +1 перегляд на сервері (без відповіді, помилки не важливі)
    static func sendView(_ key: String) async {
        guard let base, !key.isEmpty else { return }
        var r = URLRequest(url: base.appendingPathComponent("view").appendingPathComponent(key))
        r.httpMethod = "POST"
        _ = try? await URLSession.shared.data(for: r)
    }

    /// Останні отримані числа — на диску, щоб без мережі показувати хоч застарілі
    private static var statsFile: URL { dir.appendingPathComponent("stats.json") }

    /// Числа з диска (порожньо, якщо ще жодного разу не отримали)
    static func cachedStats() -> [String: FaceStats] {
        guard let data = try? Data(contentsOf: statsFile),
              let r = try? JSONDecoder().decode(StatsResponse.self, from: data) else { return [:] }
        return r.stats
    }

    /// Свіжі числа всіх записів (і зберігаємо на диск); сервер не відповів — останні збережені
    static func stats() async -> [String: FaceStats] {
        guard let base, let r = try? await URLSession.shared.data(from: base.appendingPathComponent("stats.json")),
              (r.1 as? HTTPURLResponse)?.statusCode == 200,
              let fresh = try? JSONDecoder().decode(StatsResponse.self, from: r.0) else { return cachedStats() }
        try? r.0.write(to: statsFile, options: .atomic)
        return fresh.stats
    }

    private static func local(_ path: String) -> URL { dir.appendingPathComponent(path.replacingOccurrences(of: "/", with: "_")) }

    /// Превʼю за шляхом з каталогу («b/<відбиток>.png»). Шлях — відбиток вмісту, тож файл ніколи не змінюється:
    /// кеш на диску назавжди, а зміна превʼю на сервері — це новий шлях
    static func file(_ path: String) async -> Data? {
        let url = local(path)
        if let d = try? Data(contentsOf: url) { return d }
        guard let base, let r = try? await URLSession.shared.data(from: base.appendingPathComponent(path)),
              (r.1 as? HTTPURLResponse)?.statusCode == 200 else { return nil }
        try? r.0.write(to: url, options: .atomic)
        return r.0
    }

    /// Прибирає з кешу превʼю, на які новий каталог уже не посилається
    private static func prune(_ catalog: RemoteCatalog) {
        var keep: Set<String> = catalogFileNames.union(["stats.json"])
        for e in catalog.faces {
            for v in e.variants.values {
                for s in v.styles {
                    if let a = s.anim { keep.insert(local(a).lastPathComponent) }
                    for p in s.previews {
                        keep.insert(local(p.main).lastPathComponent)
                        if let a = p.aod { keep.insert(local(a).lastPathComponent) }
                    }
                }
            }
        }
        let fm = FileManager.default
        for name in (try? fm.contentsOfDirectory(atPath: dir.path)) ?? [] where !keep.contains(name) {
            try? fm.removeItem(at: dir.appendingPathComponent(name))
        }
    }

    /// Файл варіанта для встановлення (платного — з ID покупки App Store):
    /// перевіряються розмір, sha256 і ID на браслеті
    static func download(_ v: RemoteCatalog.Variant, transaction: String? = nil) async throws -> FaceFile {
        guard let base, let url = URL(string: v.download, relativeTo: base.appendingPathComponent("/")) else {
            throw URLError(.badURL)
        }
        var r = URLRequest(url: url)
        if let transaction {
            r.httpMethod = "POST"
            r.setValue("application/json", forHTTPHeaderField: "Content-Type")
            r.httpBody = try JSONEncoder().encode(["transaction": transaction])
        }
        let (data, response) = try await URLSession.shared.data(for: r)
        let status = (response as? HTTPURLResponse)?.statusCode ?? 0
        if status == 402 { throw StoreError(String(localized: "Покупку не підтверджено")) }
        if status == 503 && transaction != nil { throw StoreError(String(localized: "Покупки в магазині поки не налаштовано")) }
        guard status == 200 else { throw StoreError(String(localized: "Не вдалося завантажити циферблат (\(status))")) }
        let hash = SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
        guard data.count == v.size, hash == v.sha256 else {
            throw StoreError(String(localized: "Файл циферблата пошкоджено під час завантаження"))
        }
        let face = try FaceFile(data: data)
        guard face.id == v.faceId else { throw StoreError(String(localized: "Файл циферблата пошкоджено під час завантаження")) }
        return face
    }
}

struct StoreError: LocalizedError {
    let text: String
    init(_ text: String) { self.text = text }
    var errorDescription: String? { text }
}

/// Версії циферблата: «1.0», «1.10» (порівняння за числами: 1.10 > 1.9)
enum StoreVersions {
    static func older(_ a: String, than b: String) -> Bool {
        let x = a.split(separator: ".").map { Int($0) ?? 0 }, y = b.split(separator: ".").map { Int($0) ?? 0 }
        for i in 0..<max(x.count, y.count) {
            let d = (i < x.count ? x[i] : 0) - (i < y.count ? y[i] : 0)
            if d != 0 { return d < 0 }
        }
        return false
    }
}

/// Вибір варіанта: спершу пристрій, потім мова телефона (перша в налаштуваннях або задана для BandFace), потім друга.
/// Англійська або мови, яких у циферблаті немає, — англійська з тим порядком дати, що на телефоні
/// (місяць перед днем — «США»); якщо англійська одна, вона для всіх. Формат часу циферблати перемикають самі
enum StoreVariants {
    /// Мови телефона в порядку налаштувань, без регіонів: ["uk", "en"]
    static var phoneLanguages: [String] {
        var out: [String] = []
        for id in Locale.preferredLanguages where !out.contains(base(id)) { out.append(base(id)) }
        return out
    }

    /// Мова без регіону; норвезька — завжди «nb»
    private static func base(_ id: String) -> String {
        let code = String(id.prefix { $0 != "-" && $0 != "_" }).lowercased()
        return code == "no" || code == "nn" ? "nb" : code
    }

    /// Мови з регіональною формою попереду, якщо вона має власні циферблати й описи:
    /// португальська Португалії — ["pt-PT", "pt"], традиційна китайська — ["zh-Hant", "zh"]
    private static func withRegions(_ langs: [String]) -> [String] {
        langs.flatMap { code -> [String] in
            let parts = (Locale.preferredLanguages.first { base($0) == code } ?? "").split { $0 == "-" || $0 == "_" }.dropFirst()
            if code == "pt", !parts.isEmpty, !parts.contains("BR") { return ["pt-PT", code] }
            if code == "zh", parts.contains(where: { ["Hant", "TW", "HK", "MO"].contains($0) }) { return ["zh-Hant", code] }
            return [code]
        }
    }

    /// Порядок дати на телефоні: "mdy" (місяць перед днем, як у США) або "dmy". За короткою датою з налаштувань;
    /// якщо вона починається з року (Швеція, Канада) — за датою словами («26 грудня» чи «December 26»)
    static var phoneDate: String {
        let short = DateFormatter()
        short.locale = .current
        short.dateStyle = .short
        short.timeStyle = .none
        var f = short.dateFormat ?? ""
        if let y = f.firstIndex(of: "y"), let m = f.firstIndex(of: "M"), y < m {
            f = DateFormatter.dateFormat(fromTemplate: "dMMMM", options: 0, locale: .current) ?? ""
        }
        guard let m = f.firstIndex(of: "M"), let d = f.firstIndex(of: "d") else { return "dmy" }
        return m < d ? "mdy" : "dmy"
    }

    /// Варіанти для моделі Smart Band: лише ті, що її підтримують (без запасного «будь-який»).
    /// Модель невідома (nil) — усі варіанти
    static func forBand(_ variants: [String: RemoteCatalog.Variant], _ band: Int?, faceBands: [Int] = [10]) -> [String: RemoteCatalog.Variant] {
        guard let band else { return variants }
        return variants.filter { ($0.value.bands ?? faceBands).contains(band) }
    }

    /// Примітка до варіанта для нового користувача: для яких браслетів файл («B10», «B11», «B10 · B11»)
    static func bandNote(_ v: RemoteCatalog.Variant, faceBands: [Int]) -> String {
        (v.bands ?? faceBands).sorted().map { "B\($0)" }.joined(separator: " · ")
    }

    /// Мова циферблата: перша мова правил варіанта; немає — з ключа
    static func lang(_ key: String, _ v: RemoteCatalog.Variant) -> String { v.langs.first ?? String(key.prefix(2)) }

    static func choose(_ all: [String: RemoteCatalog.Variant], band: Int?, faceBands: [Int] = [10]) -> String? {
        // невідома модель: беремо варіанти для Band 10, якщо є, інакше будь-які
        var variants = forBand(all, band, faceBands: faceBands)
        if band == nil { let b10 = forBand(all, 10, faceBands: faceBands); if !b10.isEmpty { variants = b10 } }
        let keys = variants.keys.sorted()
        let english = phoneDate == "mdy" ? ["en-US", "en"] : ["en", "en-US"]
        // перша мова телефона, друга, англійська; англійська — завжди з порядком дати
        let order: [String] = withRegions(Array(phoneLanguages.prefix(2)) + ["en"]).flatMap { $0 == "en" ? english : [$0] }
        for g in order {
            if let key = keys.first(where: { group($0, variants[$0]!) == g }) { return key }
            // є лише інший регіон цієї мови
            if g != "en", let key = keys.first(where: { base(group($0, variants[$0]!)) == g }) { return key }
        }
        return keys.first
    }

    /// Пункт вибору: мова; англійська з датою місяць/день — окремий пункт «en-US» («Англійська (США)»)
    static func group(_ key: String, _ v: RemoteCatalog.Variant) -> String {
        let l = lang(key, v)
        return l == "en" && v.date == "mdy" ? "en-US" : l
    }

    static func groupName(_ g: String) -> String {
        g == "en-US" ? languageName("en") + " (" + String(localized: "США") + ")" : languageName(g)
    }

    /// «Українська»; регіональна — з уточненням: «Португальська (Португалія)»
    static func languageName(_ code: String) -> String {
        let name = (code.contains("-") ? Locale.current.localizedString(forIdentifier: code)
                                       : Locale.current.localizedString(forLanguageCode: code)) ?? code
        return name.prefix(1).uppercased() + name.dropFirst()
    }

    /// Текст мовою телефона, інакше першою мовою варіанта, інакше англійською чи українською
    static func text(_ dict: [String: String], variant: RemoteCatalog.Variant?) -> String {
        var order = withRegions(phoneLanguages) + (variant?.langs ?? []) + ["en", "uk"]
        // англійська США (дата місяць/день) — свій опис «en-US», якщо автор його написав; стоїть перед звичайною англійською
        if variant?.date == "mdy", variant?.langs.contains("en") == true, let i = order.firstIndex(of: "en") { order.insert("en-US", at: i) }
        for l in order { if let s = dict[l], !s.isEmpty { return s } }
        return dict.values.first { !$0.isEmpty } ?? ""
    }
}

/// Превʼю з сервера в пам'яті: ті самі об'єкти для картки, сторінки й меню
@MainActor
final class StorePreviewCache {
    static let shared = StorePreviewCache()
    private(set) var images: [String: UIImage] = [:]
    private(set) var gifs: [String: Data] = [:]

    func image(_ path: String?) -> UIImage? { path.flatMap { images[$0] } }
    func gif(_ path: String?) -> Data? { path.flatMap { gifs[$0] } }

    /// Завантажує відсутні (з диска або сервера); true — щось додалося
    func load(png: [String], gif: [String]) async -> Bool {
        let pngs = Array(Set(png.filter { images[$0] == nil }))
        let anims = Array(Set(gif.filter { gifs[$0] == nil }))
        guard !pngs.isEmpty || !anims.isEmpty else { return false }
        let loaded = await withTaskGroup(of: (String, Data?).self) { group -> [(String, Data?)] in
            for p in pngs + anims { group.addTask { (p, await StoreServer.file(p)) } }
            var out: [(String, Data?)] = []
            for await r in group { out.append(r) }
            return out
        }
        var added = false
        for (path, data) in loaded {
            guard let data else { continue }
            if anims.contains(path) { gifs[path] = data; added = true }
            else if let img = UIImage(data: data, scale: 1) { images[path] = img; added = true }
        }
        return added
    }

    /// На головній — лише основне превʼю й анімація основного стилю вибраних варіантів
    func loadGrid(_ faces: [StoreFace]) async -> Bool {
        await load(png: faces.compactMap { $0.look(style: 0, color: 0)?.main },
                   gif: faces.compactMap { $0.styles.first?.anim })
    }
}

/// Стиль варіанта: назва з файла, превʼю для кожного кольору, анімація основного кольору
struct StoreStyle: Equatable {
    let name: String
    /// Кольори цього стилю (перший — основний вигляд); перемикач кольорів показує саме їх
    let colors: [String]
    let previews: [(main: String, aod: String?)]
    let anim: String?

    static func == (a: StoreStyle, b: StoreStyle) -> Bool {
        a.name == b.name && a.colors == b.colors && a.anim == b.anim && a.previews.map(\.main) == b.previews.map(\.main)
    }
}

extension StoreFace {
    /// Шляхи превʼю стилю й кольору
    func look(style: Int, color: Int) -> (main: String, aod: String?)? {
        guard styles.indices.contains(style) else { return nil }
        let p = styles[style].previews
        return p.indices.contains(color) ? p[color] : p.first
    }
}

extension StoreCatalog {
    /// Записи з сервера, кожен — вибраним варіантом: ручний вибір (override), інакше автоматичний (пристрій, мова, порядок дати).
    /// onBand — для меню браслета: кожен варіант, що на ньому встановлено
    @MainActor
    static func faces(_ catalog: RemoteCatalog, installed: [String: String], overrides: [String: String], band: Int?,
                      prices: [String: String], owned: Set<String>, onBand: Bool = false) -> [StoreFace] {
        let day = DateFormatter()
        day.locale = Locale(identifier: "en_US_POSIX")
        day.timeZone = TimeZone(identifier: "UTC")
        day.dateFormat = "yyyy-MM-dd"
        let kinds = Dictionary(catalog.categories.map { ($0.key, StoreVariants.text($0.name, variant: nil)) }, uniquingKeysWith: { a, _ in a })
        let cache = StorePreviewCache.shared
        /// Запис вибраним варіантом
        func make(_ e: RemoteCatalog.Entry, _ key: String) -> StoreFace? {
            guard let v = e.variants[key] else { return nil }
            var item = StoreFace(id: v.faceId, name: StoreVariants.text(e.name, variant: v),
                                 kinds: e.kinds.compactMap { kinds[$0] }, version: e.version,
                                 about: StoreVariants.text(e.about, variant: v), price: e.price, preview: nil)
            item.kindKeys = e.kinds
            item.key = e.id
            item.size = v.size
            item.remote = v
            item.allIDs = Set(e.variants.values.map(\.faceId))
            item.added = (e.added ?? e.updated).flatMap { day.date(from: String($0.prefix(10))) }
            item.updated = e.updated.flatMap { day.date(from: String($0.prefix(10))) }
            item.bands = e.bands
            item.variantKey = key
            item.colors = v.colors
            item.styles = v.styles.map { s in StoreStyle(name: s.name, colors: s.colors, previews: s.previews.map { ($0.main, $0.aod) }, anim: s.anim) }
            item.whatsNew = e.whatsNew.map { StoreVariants.text($0, variant: v) } ?? ""
            if let p = e.price {
                item.priceText = prices[p]
                item.owned = owned.contains(p)
            }
            // один пункт на мову
            let options = StoreVariants.forBand(e.variants, band, faceBands: e.bands)
            let groups = Dictionary(grouping: options.keys) { StoreVariants.group($0, options[$0]!) }
            let current = StoreVariants.group(key, v)
            item.variantOptions = groups.keys.sorted { a, b in
                // спершу мова телефона, далі за назвою
                let la = StoreVariants.phoneLanguages.contains(String(a.prefix(2))), lb = StoreVariants.phoneLanguages.contains(String(b.prefix(2)))
                return la != lb ? la : StoreVariants.groupName(a) < StoreVariants.groupName(b)
            }.map { lang in
                let optKey = lang == current ? key : groups[lang]!.min()!
                // позначки B10/B11 лише для нового користувача (модель невідома)
                let note = band == nil ? " · " + StoreVariants.bandNote(options[optKey] ?? v, faceBands: e.bands) : ""
                return StoreVariantOption(key: optKey, label: StoreVariants.groupName(lang) + note)
            }
            let main = item.look(style: 0, color: 0)
            item.preview = cache.image(main?.main)
            item.animation = cache.gif(item.styles.first?.anim)
            item.previews = [FacePreview(title: String(localized: "Звичайний"), image: item.preview)]
            if let a = main?.aod {
                item.previews.append(FacePreview(title: String(localized: "Завжди на екрані"), image: cache.image(a)))
            }
            return item
        }
        return catalog.faces.flatMap { e -> [StoreFace] in
            if onBand {
                // файл із кількома мовами — один циферблат: показуємо його мовою телефона
                let same = Dictionary(grouping: e.variants.keys.filter { installed[e.variants[$0]!.faceId] != nil }) { e.variants[$0]!.faceId }
                return same.values.compactMap { keys in
                    keys.count == 1 ? keys[0] : StoreVariants.choose(e.variants.filter { keys.contains($0.key) }, band: band, faceBands: e.bands) ?? keys.min()
                }.sorted().compactMap { make(e, $0) }
            }
            // відома модель: чужих циферблатів не показуємо взагалі
            if let band, !e.bands.contains(band) || StoreVariants.forBand(e.variants, band, faceBands: e.bands).isEmpty { return [] }
            let manual = overrides[e.id].flatMap { e.variants[$0] != nil ? $0 : nil }
            guard let key = manual ?? StoreVariants.choose(e.variants, band: band, faceBands: e.bands) else { return [] }
            return make(e, key).map { [$0] } ?? []
        }
    }
}
