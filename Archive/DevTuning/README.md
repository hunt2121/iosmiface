# Налаштування експериментальних режимів протоколу (UI не підключено)

`DevTuningView.swift` — секція з режимами A–D і кнопкою «Копіювати підсумковий рядок». Не в збірці.

Щоб підключити (потрібен 🔓 для `Sources/ContentView.swift` і згода автора додати файл у `LAYOUT.md`):
1. Перенести `DevTuningView.swift` у `Sources/`, додати в `LAYOUT.md` (`layout_lock.py --update`).
2. У `ContentView.swift`, у `logSection` після `Toggle("Режим розробника", ...)`:
   `if verboseLog { DevTuningSection() }`  (Form-секція, лише коли ввімкнено режим розробника)
3. Оновити знімок `ContentView.swift` і повернути 🔒.

Без UI режими вимкнені: `DevTuning` у `Sources/FaceInstaller.swift` читає ключі `dev.*` з UserDefaults.
