# Нові значки: вихідні файли (вибір автора, 26 грудня)

- `BandFace-*.icon`, `Studio-*.icon`, `Windows-*.icon` — вихідні файли для Icon Composer (Xcode 27), окремо світла й темна тема. Усередині векторні шари SVG.
- `*.png` — готові картинки зі склом Apple: BandFace і Studio 2048×2048, Windows квадратні 1632×1632.
- `Windows-*.ico` — ті самі файли, що в застосунку Windows.
- `../AppIcon.icon`, `../Studio.icon` — один файл із двома темами для Xcode 26 (не більше 4 груп шарів, цифри без блиску).
- Усе малює `../combos.py` (форми й кольори), двотемний файл складає `../app.py`, рендерить `.github/workflows/icon-glass.yml`:
  `python3 combos.py out; python3 app.py out/final-L.icon out/final-D.icon AppIcon.icon 0+1,2,3,4; python3 app.py out/studio-L.icon out/studio-D.icon Studio.icon 0+1,2+3,4,5+6`
- Попередні значки: `Sources/Assets.xcassets/AppIcon.appiconset`; Windows — `windows/BandFace/tools/icon-old` (гілка `windows`).
