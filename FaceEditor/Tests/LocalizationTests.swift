// SPDX-License-Identifier: LicenseRef-BandFace
// Повнота перекладів: кожен ключ Localizable.xcstrings має uk/en/ru, значення не порожні, плейсхолдери збігаються.
// Ключі, яких нема в коді, виводяться у звіті (не провал: частину ключів код складає з частин).

import XCTest

final class LocalizationTests: XCTestCase {
    private var repo: URL { URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent() }

    private func strings() throws -> [String: [String: Any]] {
        let url = repo.appendingPathComponent("Sources/Localizable.xcstrings")
        let json = try JSONSerialization.jsonObject(with: Data(contentsOf: url)) as? [String: Any]
        return try XCTUnwrap(json?["strings"] as? [String: [String: Any]])
    }

    /// Усі значення мови (для множинних форм — кожна форма)
    private func values(_ entry: [String: Any], _ lang: String) -> [String] {
        guard let loc = (entry["localizations"] as? [String: Any])?[lang] as? [String: Any] else { return [] }
        if let u = loc["stringUnit"] as? [String: Any] { return [(u["value"] as? String) ?? ""] }
        var out: [String] = []
        for (_, forms) in (loc["variations"] as? [String: Any]) ?? [:] {
            for (_, f) in (forms as? [String: Any]) ?? [:] {
                out.append((((f as? [String: Any])?["stringUnit"] as? [String: Any])?["value"] as? String) ?? "")
            }
        }
        return out
    }

    private func placeholders(_ s: String) -> [String] {
        let re = try! NSRegularExpression(pattern: "%(?:\\d+\\$)?(?:lld|ld|lu|d|@|f|\\.\\d+f|u)")
        // позиційні «%1$@» і звичайні «%@» — той самий тип: порівнюємо лише типи
        return re.matches(in: s, range: NSRange(s.startIndex..., in: s)).map {
            String(s[Range($0.range, in: s)!]).replacingOccurrences(of: "\\d+\\$", with: "", options: .regularExpression)
        }.sorted()
    }

    func testEveryKeyHasAllLanguagesAndMatchingPlaceholders() throws {
        let all = try strings()
        XCTAssertGreaterThan(all.count, 500)
        for (key, entry) in all.sorted(by: { $0.key < $1.key }) {
            let keyPlaceholders = placeholders(key)
            for lang in ["uk", "en", "ru", "ja", "fr", "de", "pl", "zh-Hans", "es", "pt-BR", "it", "tr", "ko", "vi", "id", "cs", "ar"] {
                let vs = values(entry, lang)
                XCTAssertFalse(vs.isEmpty, "нема перекладу \(lang): \(key)")
                for v in vs {
                    XCTAssertFalse(v.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty, "порожнє значення \(lang): \(key)")
                    // у множинних формах «%lld» може бути відсутній у деяких формах (слова без числа), тож їх не перевіряємо
                    if vs.count == 1 { XCTAssertEqual(placeholders(v), keyPlaceholders, "плейсхолдери \(lang) не збігаються з ключем: \(key)") }
                }
            }
        }
    }

    /// Ключі, яких не видно в коді (шукаємо найдовший фрагмент ключа без плейсхолдерів у сирцях)
    func testReportKeysMissingFromCode() throws {
        let all = try strings()
        var code = ""
        for dir in ["Sources", "FaceEditor", "BandFaceKit/Sources"] {
            let base = repo.appendingPathComponent(dir)
            guard let en = FileManager.default.enumerator(at: base, includingPropertiesForKeys: nil) else { continue }
            for case let f as URL in en where f.pathExtension == "swift" && !f.path.contains("/Tests/") {
                code += (try? String(contentsOf: f, encoding: .utf8)) ?? ""
            }
        }
        let code2 = code.replacingOccurrences(of: "\\n", with: "\n")
        let split = try NSRegularExpression(pattern: "%(?:\\d+\\$)?(?:lld|ld|lu|d|@|f|\\.\\d+f|u|%)")
        var unused: [String] = []
        for key in all.keys.sorted() {
            let ns = key as NSString
            var frags: [String] = [], last = 0
            for m in split.matches(in: key, range: NSRange(location: 0, length: ns.length)) {
                frags.append(ns.substring(with: NSRange(location: last, length: m.range.location - last))); last = m.range.location + m.range.length
            }
            frags.append(ns.substring(from: last))
            guard let longest = frags.filter({ $0.trimmingCharacters(in: .whitespaces).count >= 3 }).max(by: { $0.count < $1.count }) else { continue }
            if !code.contains(longest) && !code2.contains(longest) { unused.append(key) }
        }
        let report = "Ключі перекладу, яких нема в коді (\(unused.count)):\n" + unused.joined(separator: "\n")
        print(report)
        let att = XCTAttachment(string: report); att.lifetime = .keepAlways; add(att)
    }

    /// Кількості словами: форми для мов із різними правилами
    func testCountWords() {
        XCTAssertEqual(CountWords.text(.style, 1, "uk"), "1 стиль")
        XCTAssertEqual(CountWords.text(.style, 3, "uk"), "3 стилі")
        XCTAssertEqual(CountWords.text(.style, 12, "uk"), "12 стилів")
        XCTAssertEqual(CountWords.text(.style, 21, "en"), "21 styles")
        XCTAssertEqual(CountWords.text(.color, 22, "pl"), "22 kolory")
        XCTAssertEqual(CountWords.text(.color, 21, "pl"), "21 kolorów")
        XCTAssertEqual(CountWords.text(.color, 5, "cs"), "5 barev")
        XCTAssertEqual(CountWords.text(.color, 3, "ja"), "3色")
        XCTAssertEqual(CountWords.text(.style, 2, "zh-Hans"), "2种样式")
        XCTAssertEqual(CountWords.text(.view, 1000, number: "1.2k", "pt-BR"), "1.2k visitas")
    }
}
