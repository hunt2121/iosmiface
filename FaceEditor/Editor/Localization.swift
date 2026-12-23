// SPDX-License-Identifier: MIT
// Переклад рядків редактора. Ключі — українські тексти; переклади англійською й російською лежать
// у Localizable.xcstrings застосунку BandFace. В окремому тестовому застосунку перекладів немає — показується ключ.

import Foundation
import SwiftUI

/// Рядок інтерфейсу з таблиці перекладів (для текстів, що передаються як String).
func loc(_ key: String) -> String {
    NSLocalizedString(key, comment: "")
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
    func show(_ id: String, image: UIImage, keep: Bool) {}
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
