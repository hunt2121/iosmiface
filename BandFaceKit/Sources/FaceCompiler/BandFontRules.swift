// Ваги тексту браслета (DataItemText), які Band 10 реально розрізняє.
// Перевірено на браслеті 12.12.2026 (test-fonts-all, BAND_TESTS.md).

public enum BandFontRules {
    /// Ваги, які варто пропонувати при виборі: у `misans` справжніх накреслень два (звичайне й demibold),
    /// `misanslatin` і `notosans` ваг не розрізняють.
    public static func workingWeights(fontId: String?) -> [String] {
        switch (fontId ?? "misans").lowercased() {
        case "misans": return ["regular", "demibold"]
        case "misanslatin", "notosans": return ["regular"]
        default: return FaceCatalog.fontWeights
        }
    }

    /// Як браслет насправді малює вагу. `broken`: `misans` + `semibold` — браслет губить шрифт
    /// (малий розмір ≈18 px, кирилиця порожніми рамками). Збережена вага файла при цьому не змінюється.
    public static func effective(fontId: String?, weight: String?) -> (weight: String, broken: Bool) {
        let w = (weight ?? "regular").lowercased()
        switch (fontId ?? "misans").lowercased() {
        case "misans":
            if w == "demibold" { return ("demibold", false) }
            if w == "semibold" { return ("regular", true) }
            return ("regular", false)
        case "misanslatin", "notosans": return ("regular", false)
        default: return (w, false)
        }
    }
}
