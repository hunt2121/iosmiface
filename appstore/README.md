# Зображення для App Store: інструкція

Усі картинки сторінки застосунку лежать тут (`appstore/`). Текст сторінки — у `appstore/metadata/<мова>/`. Опис і рекламний текст є всіма 17 мовами, назва, підзаголовок, ключові слова й посилання — трьома (uk, ru, en-US), картинки — усіма 17. Застосунок лише для iPhone (`TARGETED_DEVICE_FAMILY: 1`), тож для iPad нічого не потрібно.

## Що де лежить
| Що | Де | Розмір |
|---|---|---|
| Картки (скриншоти iPhone, обов'язкові) | `appstore/screenshots/<мова App Store>/1_home.png … 4_editor.png` (завантажує `.github/scripts/appstore_media.py` через workflow `appstore-media.yml`, лише за словом автора) | 1290×2796, PNG |
| Верхній банер (Header, 21:9) | `appstore/product-page/header-<мова>-3840x1646.png` | 3840×1646, PNG без прозорості; безпечна зона 1646×661 по центру |
| Банер із трьома телефонами (Search Results, 3:2) | `appstore/product-page/search-<мова>-3840x2560.png` | 3840×2560, PNG без прозорості; безпечна зона 2168×1030 по центру |
| **Вихідні файли з шарами** | `appstore/source/psd/<мова>.tar.xz`: 4 картки й 2 банери `.psd` | як у готових |
| **Чисті знімки екранів** | `appstore/source/screens/<мова>/`: `home`, `store`, `store2` (задній телефон), `face`, `editor` | 1179×2556 |
| Циферблати для верхнього банера | `appstore/product-page/src/faces/` (лише картинки) | 424×1040 |
| Іконка застосунку | `Sources/Assets.xcassets/AppIcon.appiconset` | 1024×1024, вантажиться зі збіркою |

Мови в теках: uk, en, ru, ja, fr, de, pl, zh, es, pt, it, tr, ko, vi, id, cs, ar. У `screenshots/` назви тек такі, як вимагає App Store: en-US, fr-FR, de-DE, zh-Hans, es-ES, pt-BR, ar-SA, решта без змін.

Розміри Header і Search Results перед завантаженням звірити в App Store Connect.

## Вихідні файли (.psd)
- Архів `.tar.xz` на Mac відкривається подвійним натисканням, у терміналі: `tar xf uk.tar.xz`.
- Шари: тло, великі кола, заголовок, підзаголовок, таблетка, рамка телефона, знімок екрана, малі кола. Знімок замінюється в шарі «Знімок екрана», рамка окремо. У редакторі зверху ще «Згасання внизу».
- Написи в шарах є картинками. Щоб змінити текст, правити `CAPTIONS` у `tools/appstore_template.py` (банер: `T` у `product_page_header.py`) і зібрати знову.

## Як зробити наново
1. Знімки екранів: workflow `appstore-shots.yml` (мови й екрани вибираються), результат покласти в `appstore/source/screens/<мова>/`.
2. Шрифти для ja, zh, ko, ar: Noto Sans, див. `tools/appstore_text.py` (змінна `NOTO`); у репозиторій їх не кладемо.
3. Картки: `python3 tools/appstore_template.py --all appstore/source/screens <куди> [мови] [--psd <тека>]`.
4. Верхній банер: `python3 appstore/product-page/product_page_header.py <куди> [мови] [--psd <тека>]`.
5. Банер із телефонами: `python3 appstore/product-page/product_page_search.py appstore/source/screens <куди> [--psd <тека>]`.

## Правила Apple для Header і Search Results
- Без прозорості, лише PNG (Search Results ще JPEG).
- Без логотипів інших платформ, цін, знижок, URL, символу copyright; текст короткий.
- Головне зображення по центру, у безпечній зоні.
- Універсальну 16:9 не робимо: Header і Search Results у нас різні (рішення автора).

## Що ще може знадобитись
- Для 14 мов (крім uk, ru, en-US) ще немає назви, підзаголовка, ключових слів і посилань у `metadata/`.
- Прев'ю-відео не потрібне (рішення автора).
- Скриншоти під інші розміри iPhone (6,1″ тощо) Apple зазвичай масштабує з 6,9″, окремо не потрібні.
