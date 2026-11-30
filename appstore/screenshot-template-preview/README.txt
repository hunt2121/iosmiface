Приклад шаблону скриншотів (одна й та сама картинка підставлена в усі 4 екрани).
dark/ — темний варіант (затверджений), light/ — світлий (фон додатку #F2F1F6).
Це НЕ для завантаження в App Store: appstore_media.py бере лише appstore/screenshots/<мова>/*.png.
Справжні скриншоти: python3 tools/appstore_template.py --all <папка зі знімками> appstore/screenshots  (світлий: додати --light)
