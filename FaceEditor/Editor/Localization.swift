// SPDX-License-Identifier: MIT
// Переклад рядків редактора. Ключі — українські тексти; переклади лежать
// у Localizable.xcstrings застосунку BandFace. В окремому тестовому застосунку перекладів немає — показується ключ.

import Foundation
import SwiftUI

/// Рядок інтерфейсу з таблиці перекладів (для текстів, що передаються як String).
func loc(_ key: String) -> String {
    NSLocalizedString(key, comment: "")
}

// MARK: - Письмо справа наліво (арабська)

/// Інтерфейс іде справа наліво: розташування екранів перевертає сама iOS
let rightToLeftUI = Locale.characterDirection(forLanguage: Bundle.main.preferredLocalizations.first ?? "en") == .rightToLeft

/// Запис, який завжди читається зліва направо («186 KB · v1.0», «212 × 520», «#C8F04A», «-5»): в арабському
/// інтерфейсі його частини інакше міняються місцями. В інших мовах рядок не змінюється.
func ltr(_ s: String) -> String { rightToLeftUI ? "\u{2066}" + s + "\u{2069}" : s }

extension View {
    /// Те, що показує справжній бік екрана браслета (полотно, превʼю, кнопки «ліворуч / праворуч»), і намальовані значки:
    /// в арабській не перевертається
    func neverMirrored() -> some View { environment(\.layoutDirection, .leftToRight) }
}

// MARK: - Кількості словами

/// «3 стилі», «5 кольорів», «12 завантажень»: форма слова за правилами мови інтерфейсу
enum CountWords {
    enum Kind { case style, color, download, view }

    /// Мова інтерфейсу: «uk», «pt-BR», «zh-Hans»
    static var lang: String { Bundle.main.preferredLocalizations.first ?? "en" }

    private static func base(_ lang: String) -> String { String(lang.prefix { $0 != "-" }) }

    /// Форма слова: 0 — одна («1 стиль»), 1 — кілька («3 стилі»), 2 — багато («5 стилів»)
    static func form(_ n: Int, _ lang: String = CountWords.lang) -> Int {
        let a = n % 10, b = n % 100
        switch base(lang) {
        case "uk", "ru":
            if a == 1 && b != 11 { return 0 }
            return (2...4).contains(a) && !(12...14).contains(b) ? 1 : 2
        case "pl":
            if n == 1 { return 0 }
            return (2...4).contains(a) && !(12...14).contains(b) ? 1 : 2
        case "cs": return n == 1 ? 0 : (2...4).contains(n) ? 1 : 2
        case "ar": return n == 1 ? 0 : (3...10).contains(b) ? 1 : 2
        case "fr", "pt": return n <= 1 ? 0 : 2
        default: return n == 1 ? 0 : 2
        }
    }

    /// Слово без числа (число — для форми)
    static func word(_ kind: Kind, _ n: Int, _ lang: String = CountWords.lang) -> String {
        let w: [String]
        switch kind {
        case .style: w = styles[base(lang)] ?? ["style", "styles", "styles"]
        case .color: w = colors[base(lang)] ?? ["color", "colors", "colors"]
        case .download: w = downloads[base(lang)] ?? ["download", "downloads", "downloads"]
        case .view: w = views[base(lang)] ?? ["view", "views", "views"]
        }
        return w[form(n, lang)]
    }

    /// Число (або вже готовий запис числа) зі словом
    static func text(_ kind: Kind, _ n: Int, number: String? = nil, _ lang: String = CountWords.lang) -> String {
        let gap = ["ja", "zh", "ko"].contains(base(lang)) ? "" : " "
        return (number ?? "\(n)") + gap + word(kind, n, lang)
    }

    private static let styles: [String: [String]] = [
        "uk": ["стиль", "стилі", "стилів"], "ru": ["стиль", "стиля", "стилей"],
        "ja": ["スタイル", "スタイル", "スタイル"], "fr": ["style", "styles", "styles"],
        "de": ["Stil", "Stile", "Stile"], "pl": ["styl", "style", "stylów"],
        "zh": ["种样式", "种样式", "种样式"], "es": ["estilo", "estilos", "estilos"],
        "pt": ["estilo", "estilos", "estilos"], "it": ["stile", "stili", "stili"],
        "tr": ["stil", "stil", "stil"], "ko": ["개 스타일", "개 스타일", "개 스타일"],
        "vi": ["kiểu", "kiểu", "kiểu"], "id": ["gaya", "gaya", "gaya"],
        "cs": ["styl", "styly", "stylů"], "ar": ["نمط", "أنماط", "نمط"],
    ]
    private static let colors: [String: [String]] = [
        "uk": ["колір", "кольори", "кольорів"], "ru": ["цвет", "цвета", "цветов"],
        "ja": ["色", "色", "色"], "fr": ["couleur", "couleurs", "couleurs"],
        "de": ["Farbe", "Farben", "Farben"], "pl": ["kolor", "kolory", "kolorów"],
        "zh": ["种颜色", "种颜色", "种颜色"], "es": ["color", "colores", "colores"],
        "pt": ["cor", "cores", "cores"], "it": ["colore", "colori", "colori"],
        "tr": ["renk", "renk", "renk"], "ko": ["개 색상", "개 색상", "개 색상"],
        "vi": ["màu", "màu", "màu"], "id": ["warna", "warna", "warna"],
        "cs": ["barva", "barvy", "barev"], "ar": ["لون", "ألوان", "لون"],
    ]
    private static let downloads: [String: [String]] = [
        "uk": ["завантаження", "завантаження", "завантажень"], "ru": ["загрузка", "загрузки", "загрузок"],
        "ja": ["回ダウンロード", "回ダウンロード", "回ダウンロード"], "fr": ["téléch.", "téléch.", "téléch."],
        "de": ["Download", "Downloads", "Downloads"], "pl": ["pobranie", "pobrania", "pobrań"],
        "zh": ["次下载", "次下载", "次下载"], "es": ["descarga", "descargas", "descargas"],
        "pt": ["download", "downloads", "downloads"], "it": ["download", "download", "download"],
        "tr": ["indirme", "indirme", "indirme"], "ko": ["회 다운로드", "회 다운로드", "회 다운로드"],
        "vi": ["lượt tải", "lượt tải", "lượt tải"], "id": ["unduhan", "unduhan", "unduhan"],
        "cs": ["stažení", "stažení", "stažení"], "ar": ["تنزيل", "تنزيلات", "تنزيل"],
    ]
    private static let views: [String: [String]] = [
        "uk": ["перегляд", "перегляди", "переглядів"], "ru": ["просмотр", "просмотра", "просмотров"],
        "ja": ["回閲覧", "回閲覧", "回閲覧"], "fr": ["vue", "vues", "vues"],
        "de": ["Aufruf", "Aufrufe", "Aufrufe"], "pl": ["odsłona", "odsłony", "odsłon"],
        "zh": ["次浏览", "次浏览", "次浏览"], "es": ["vista", "vistas", "vistas"],
        "pt": ["visita", "visitas", "visitas"], "it": ["visita", "visite", "visite"],
        "tr": ["görüntüleme", "görüntüleme", "görüntüleme"], "ko": ["회 조회", "회 조회", "회 조회"],
        "vi": ["lượt xem", "lượt xem", "lượt xem"], "id": ["tayangan", "tayangan", "tayangan"],
        "cs": ["zobrazení", "zobrazení", "zobrazení"], "ar": ["مشاهدة", "مشاهدات", "مشاهدة"],
    ]
}

// MARK: - Встановлення з редактора

/// Дія «Встановити на пристрій»: її дає BandFace (передає зібраний .bin і назву).
/// В окремому застосунку редактора її немає — пункт меню не показується.
struct FaceInstallAction {
    /// стан встановлення з редактора — для прогресу під карткою циферблата, як у магазині
    let status: EditorInstallStatus
    let run: (Data, String) -> Void
    /// оновити список циферблатів на пристрої (потягнути вниз, як у магазині)
    var refresh: () async -> Void = {}
    /// модель підключеного браслета (10 або 11); nil — невідома. Циферблат, що збирається по-різному, встановлюється у версії для цього браслета
    var band: Int? = nil
    /// показ циферблата на екрані браслета під час перегляду
    var preview: BandPreviewState? = nil
    func callAsFunction(_ data: Data, _ name: String) { run(data, name) }
}

/// Превʼю циферблата на екрані браслета: стан для екранів. Сам показ робить BandFace (підклас `BandPreview`)
@MainActor
class BandPreviewState: ObservableObject {
    /// Немає з чим працювати: редактор без BandFace
    static let off = BandPreviewState()

    /// Увімкнено в меню на Головній: наш застосунок стоїть на браслеті
    @Published var enabled = false
    /// Перемикач у перегляді редактора; діє лише разом з `enabled`
    @Published var inEditor = true
    /// Яке превʼю браслет зараз показує (nil — жодного)
    @Published var shown: String?

    /// `keep` — браслет і телефон зберігають картинку на наступні рази
    /// `animation` — GIF цього ж вигляду, вже в розмірі браслета (рахується у фоні); nil — циферблат без анімації
    func show(_ id: String, image: UIImage, keep: Bool, animation: (@Sendable () -> Data?)? = nil) {}
    func hide(_ id: String) {}
    func setInEditor(_ on: Bool) { inEditor = on }
}

/// Що зараз встановлюється з редактора і які циферблати вже є на браслеті
final class EditorInstallStatus: ObservableObject {
    /// id проєкту, який встановлюється
    @Published private(set) var current: String?
    @Published var progress: Double = 0
    @Published var text = ""
    /// id циферблата, який зараз на екрані браслета (nil — невідомо або пристрій не підключено)
    @Published var activeID: String?
    /// id циферблатів, які зараз є на браслеті (зі списку браслета й щойно встановлені)
    @Published var onBand: Set<String> = []

    func begin(_ id: String, modified: Date) {
        current = id; progress = 0
        text = String(localized: "Старт…")
    }
    func succeeded() {
        current = nil
    }
    func failed() { current = nil }
}

private struct FaceInstallActionKey: EnvironmentKey {
    static let defaultValue: FaceInstallAction? = nil
}

extension EnvironmentValues {
    var faceInstall: FaceInstallAction? {
        get { self[FaceInstallActionKey.self] }
        set { self[FaceInstallActionKey.self] = newValue }
    }
}
