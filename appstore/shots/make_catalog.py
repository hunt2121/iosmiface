#!/usr/bin/env python3
"""Тестовий магазин для знімків App Store: www/catalog-<мова>.json, превʼю PNG і дані для Головної.
Самих циферблатів (.bin) тут немає й не має бути: з них беруться лише ID і розмір, а картинки вже намальовані.
Використання: python3 appstore/shots/make_catalog.py <файл.json> , де {"uk": {"arch": "/шлях/arch-ua.bin", …}, "en": {…}};
поруч із кожним .bin лежать <файл>.bin.theme0.png (екран) і theme1.png (AOD)."""
import hashlib, io, json, os, sys
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); WWW = os.path.join(HERE, "www")
LANGS = "uk en ru ja fr de pl zh es pt it tr ko vi id cs ar".split()
VAR = {l: (l, None) for l in LANGS} | {"en": ("en", "mdy")}
SUFFIX = {l: l.upper() for l in LANGS} | {"uk": "UA", "en": "EN US"}
# порядок на екрані магазину (перший — найновіший), назва, категорія, платний (на знімках ціни немає: всюди «Встановити»), перегляди й завантаження (справжні з сервера)
FACES = [("arch", "ARCH", "digital", True), ("orbit", "ORBIT", "analog", False), ("band01", "BAND 01", "digital", True),
         ("ruler", "VISUAL", "digital", False), ("glitch", "GLITCH", "digital", False), ("sun", "SUN", "digital", False), ("bigwatch", "BigWatch", "digital", False)]
# справжні числа з сервера (26.12)
STATS = {"glitch": {"views": 176, "downloads": 23}, "orbit": {"views": 275, "downloads": 45}, "bigwatch": {"views": 253, "downloads": 47},
         # ще не опубліковані: числа вигадані лише для знімків (прохання автора), після публікації замінити справжніми
         "arch": {"views": 214, "downloads": 38}, "band01": {"views": 231, "downloads": 41}, "ruler": {"views": 168, "downloads": 27}, "sun": {"views": 149, "downloads": 21}}
CATS = [{"key": "digital", "name": {"uk": "Цифровий", "en": "Digital"}}, {"key": "analog", "name": {"uk": "Аналоговий", "en": "Analog"}}]
ABOUT = json.load(open(os.path.join(HERE, "about.json")))

def png(path):
    im = Image.open(path).convert("RGBA"); bg = Image.new("RGBA", im.size, (0, 0, 0, 255)); bg.alpha_composite(im)
    b = io.BytesIO(); bg.convert("RGB").resize((288, 708), Image.LANCZOS).save(b, "PNG", optimize=True)   # піксель у піксель капсули 96×236 @3x
    n = "b_" + hashlib.sha256(b.getvalue()).hexdigest()[:16] + ".png"; open(os.path.join(WWW, n), "wb").write(b.getvalue()); return n

os.makedirs(WWW, exist_ok=True)
for lang, files in json.load(open(sys.argv[1])).items():
    faces = []
    for i, (key, name, kind, paid) in enumerate(FACES):
        if key not in files: continue   # BigWatch є лише uk, en, ru
        f = files[key]
        if isinstance(f, dict):   # уже опублікований: ID, розмір і превʼю з сервера магазину
            fid, size, main, aod = f["id"], f["size"], png(f["main"]), png(f["aod"])
        else:
            d = open(f, "rb").read(); fid, size = d[0x28:0x68].split(b"\0")[0].decode(), len(d)
            main, aod = png(f + ".theme0.png"), png(f + ".theme1.png")
        code, date = VAR[lang]
        v = dict(faceId=fid, size=size, sha256="", langs=[code], date=date, download="none", colors=[],
                 styles=[dict(name=name, previews=[dict(main=main, aod=aod)])])
        # решта мов циферблата: лише для рядка «Мова» на картці
        others = {f"{l}{'-US' if dt == 'mdy' else ''}": dict(v, langs=[l], date=dt, faceId=f"{fid}{n}") for n, (l, dt) in enumerate(
            [("uk", None), ("ru", None), ("en", "dmy"), ("en", "mdy"), ("fr", None), ("de", None), ("pl", None), ("es", None), ("pt", None), ("it", None),
             ("tr", None), ("cs", None), ("vi", None), ("id", None), ("ja", None), ("zh", None), ("ko", None), ("ar", None)]) if (l, dt) != (code, date)}
        faces.append(dict(id=key, version="1.0", updated="2026-12-26", added=f"2026-12-{26 - i}", name={"en": name}, about=ABOUT.get(key, {"en": ""}),
                          kinds=[kind], price=None, bands=[10, 11], variants={(code + '-US' if date == 'mdy' else code): v} | others))
        if key == "band01":
            json.dump(dict(id=fid, name=name, size=size, file=f"BAND01 {SUFFIX[lang]}.bin", preview=main), open(os.path.join(WWW, f"home-{lang}.json"), "w"))
    json.dump(dict(categories=CATS, faces=faces), open(os.path.join(WWW, f"catalog-{lang}.json"), "w"), ensure_ascii=False)
    # другий екран магазину (задній телефон на картинці): інші циферблати попереду
    order = ["bigwatch", "glitch", "sun", "ruler", "arch", "orbit", "band01"]
    second = [dict(f, added=f"2026-12-{26 - order.index(f['id'])}") for f in faces]
    json.dump(dict(categories=CATS, faces=second), open(os.path.join(WWW, f"catalog2-{lang}.json"), "w"), ensure_ascii=False)
json.dump(dict(stats=STATS), open(os.path.join(WWW, "stats.json"), "w"))
