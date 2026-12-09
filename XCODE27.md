# Перехід на Xcode 27 (iOS 27 SDK): що відомо

Рішення автора (9 грудня 2026): на Xcode 27 не переходимо, доки цього не вимагатиме Apple. Основна збірка: `macos-15` (Xcode 26.3). Варіанти `macos-26` і `macos-15-intel` для перебору машин лишаються.

## Машина
- GitHub має образ Xcode 27 (GA з 15–16 жовтня 2026): мітка `xcode-27` (або `xcode-27-xlarge`) у `runs-on`, macOS 27, лише arm64 (Intel-машин із Xcode 27 немає). У образі Xcode 27.2 (SDK iphoneos27.2).
- Для вибору Xcode у workflow: шукати `/Applications/Xcode_27*.app`. Варіант `xcode-27` є лише в `editor.yml` (діагностика тестів); з `testflight.yml` його прибрано.

## Що перевірено (9 грудня 2026)
- Збірка (archive) на Xcode 27.2 проходить без помилок, майже без попереджень. Тести BandFaceKit (swift test на macOS) проходять.
- **Зібраний на Xcode 27 застосунок (TestFlight run 82) на телефоні відкриває всі циферблати порожніми**: полотно біле, у «Шарах» усі елементи без назв («Елемент»). Зібраний тим самим кодом на Xcode 26 (run 83) працює.
- Тести редактора на симуляторі (`editor.yml`, runner `xcode-27`): на Xcode 27 падають `testOpenBundledFaces` і `testCreateAddRenderCompile` з помилкою `Image not found: "preview_0.png"` (BuildItem.loadImage), на Xcode 26 вони проходять. Тобто ламається шлях превʼю: `FaceProject.storageWithFreshPreviews` (FaceRenderer.render → AssetFactory.render → quantized → png → storage.files["preview_0.png"]). PNG-кодек і компілятор (чисті Swift) ні до чого.
- Лише на Xcode 27 такої різниці немає з: `testColorVariants` (0 замість 3) і `LocalizationTests` (плейсхолдери «В архіві %@ знайдено файлів: %d. %@») падають і на Xcode 26: це старі окремі проблеми.

## Що робити при переході
1. Запустити `Test editor` (editor.yml) з `runner: xcode-27` і порівняти з `macos-15`.
2. Знайти ланку, що ламається у шляху превʼю (кадр FaceRenderer.render; CGContext/UIImage.draw у AssetFactory.render на iOS 27; quantized; зберігання у storage). Пропозиція: тимчасовий тест, що через XCTFail("DIAG: …") виводить розмір кадру, кількість ненульових пікселів, розмір PNG, результат PNG.decode і ключі storage.
3. Підозра (не доведена): зміна поведінки UIKit/CoreGraphics (UIGraphicsImageRenderer, UIImage.draw, push/pop контексту) в iOS 27 SDK.
4. Лише після виправлення збирати внутрішню TestFlight-збірку на `xcode-27` і перевірити відкриття циферблатів на телефоні.
5. Мінімум iOS 16.0 (project.yml deploymentTarget) Xcode 27 не змінює; чи підтримує його Xcode 27, не перевірено.
