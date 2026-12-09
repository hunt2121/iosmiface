# Зображення для App Store: інструкція

Усі картинки сторінки застосунку лежать тут (`appstore/`). Текст сторінки — у `appstore/metadata/<мова>/`. Мови: uk, ru, en-US. Застосунок лише для iPhone (`TARGETED_DEVICE_FAMILY: 1`), тож для iPad нічого не потрібно.

## Що де лежить
| Що | Де | Розмір | Як зробити |
|---|---|---|---|
| Скриншоти iPhone (обов'язково, 6,7″/6,9″) | `appstore/screenshots/<мова>/1.png…` (завантажує `.github/scripts/appstore_media.py` через workflow `appstore-media.yml`) | 1290×2796, PNG | `python3 tools/appstore_template.py --all <папка зі знімками> appstore/screenshots` (знімки `home.png store.png face.png editor.png`; підписи з `CAPTIONS`). Окремі варіанти стилів: `tools/appstore_shots.py` |
| Приклад шаблону скриншотів | `appstore/screenshot-template-preview/` | | лише для перегляду, НЕ вантажиться |
| Header сторінки продукту (21:9) | `appstore/product-page/header-<uk|ru|en>-3840x1646.png` | 3840×1646, PNG без прозорості; безпечна зона 1646×661 по центру | `python3 appstore/product-page/product_page_header.py` (два циферблати ARCH і Band 01 по боках, заголовок по центру в безпечній зоні; знімки циферблатів у `src/`) |
| Search Results (3:2) | `appstore/product-page/search-<uk|ru|en>-3840x2560.png` | 3840×2560 (допустимо 1920×1280…3840×2560), PNG без прозорості; безпечна зона 2168×1030 по центру | `python3 appstore/product-page/product_page_search.py` |
| Універсальна картинка (16:9, і для Header, і для Search Results) | `appstore/product-page/universal-<uk|ru|en>-5244x2950.png` | 5244×2950, PNG без прозорості; безпечна зона 1402×962 по центру | той самий `product_page_header.py` |
| Іконка застосунку | `Sources/Assets.xcassets/AppIcon.appiconset` | 1024×1024 | вантажиться зі збіркою |

Усі розміри Header і Search Results взято з документації Apple через переказ, перед завантаженням звірте їх в App Store Connect (розділ «Product Page Information»).

## Search Results: як підставити свої знімки
1. Чисті знімки екранів iPhone кладемо в `appstore/product-page/src/dark-<мова>/1.png` (Головна), `2.png` (Магазин), `3.png` (Редактор). Розмір будь-який з пропорціями iPhone (1290×2796, 1179×2556).
2. Знімки без правок: статус-бар лишається як є, нічого не підмальовуємо.
3. Якщо для мови немає теки `dark-<мова>`, береться `appstore/screenshots/<мова>/`, а як нема й їх, тимчасово `en-US` (скрипт напише про це).
4. `python3 appstore/product-page/product_page_search.py` створить `search-uk|ru|en-3840x2560.png` у цій теці. Розкладка: три екрани по центру, центральний більший, крайні на 5% менші й заходять під центральний приблизно на 110 px, на тлі кола й кольорові крапки.
5. Темний Home англійською лежить у `src/home-dark-en.png`: його підставляють, якщо немає повного темного набору мови.

## Правила Apple для Header і Search Results
- Без прозорості, лише PNG (Search Results ще JPEG).
- Без логотипів інших платформ, цін, знижок, URL, символу copyright; текст короткий.
- Головне зображення по центру, у безпечній зоні.
- Замість двох окремих можна завантажити одну універсальну 16:9 (5244×2950, PNG, безпечна зона 1402×962 по центру), вона підходить і для Header, і для Search Results.

## Що ще може знадобитись
- Скриншоти RU і EN (темні, як UA) для Search Results та звичайних скриншотів.
- Прев'ю-відео не потрібне (рішення автора).
- Скриншоти під інші розміри iPhone (6,1″ тощо) Apple зазвичай масштабує з 6,9″, окремо не потрібні.
