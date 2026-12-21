# «Змінюється сам» (BETA): як прибрати функцію

Функція: умови Band 11 (слот-умова), у налаштуваннях вимикач «Тестові функції (BETA)». Усе нове лежить в окремих файлах; у старих файлах лише короткі підключення.
Щоб видалити: сказати «видаляй умови». Це робиться окремим комітом (по платформі), решта застосунку не чіпається.

## iOS (main)
Видалити файли:
- `FaceEditor/Editor/Model/ConditionalElement.swift`, `FaceEditor/Editor/Model/CustomRule.swift`
- `FaceEditor/Editor/Views/ConditionPresetSheet.swift`, `FaceEditor/Editor/Views/CustomRuleSheet.swift`, `FaceEditor/Editor/Views/CondVariantPane.swift`
Прибрати підключення:
- `Views/Sheets.swift`: плитка «cond», `showCond`, `.sheet` з ConditionPresetSheet
- `Views/WidgetPane.swift`: гілки `isCond` у SlotPane, `condVariant` у WidgetPane
- `Views/InspectorView.swift`: назва «Змінюється сам»
- `Model/WidgetSlots.swift`: пропуск слотів-умов; `Model/FaceProject.swift`: `flattenForBand10`
- `Sources/ContentView.swift`: вимикач BETA, `SettingsTile.beta`
- `Sources/Localizable.xcstrings`: ключі функції; `LAYOUT.md`: записи файлів вище
Компілятор (можна лишити, не заважає): `BandFaceKit/Sources/FaceCompiler` (Condition, case 10, розпаковка).

## Windows (гілка windows)
Видалити файли: `BandFace/Editor/Model/ConditionalElement.cs`, `Model/CustomRule.cs`, `Views/CustomRuleWindow.cs`, `Views/CondVariantPanel.cs`
Прибрати підключення: `Editor/Views/AddGallery.cs` (cond), `EditorView.xaml.cs` (case "cond"), `Inspector.cs`, `WidgetPanel.cs` (isCond), `Model/FaceProject.cs`, `Model/WidgetSlots.cs`, `MainWindow.xaml(.cs)` (BetaSwitch), `Strings.cs` (betaRow/betaDesc), `Editor/EditorStrings.cs` (ключі cp*, cr*, kind_cond, cap_cond, about_cond).
Компілятор `windows/FaceKit` (Condition, розпаковка) можна лишити.
