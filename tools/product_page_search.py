#!/usr/bin/env python3
"""Search Results (3:2, 3840×2560, PNG без прозорості) для сторінки продукту App Store.
Три екрани по центру (Home темний, Store і Editor поки світлі). Беремо appstore/screenshots/<мова>/{1,2,3}.png (1290×2796); якщо для мови їх немає, тимчасово en-US.
Використання: python3 tools/product_page_search.py [вихідна_тека]  (за замовчуванням appstore/screenshot-template-preview/product-page)"""
import os, sys
from PIL import Image, ImageDraw, ImageFilter
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SHOTS = os.path.join(ROOT, "appstore", "screenshots")
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, "appstore", "screenshot-template-preview", "product-page")
LANGS = {"uk": "uk", "ru": "ru", "en": "en-US"}
W, H = 3840, 2560
DARK_HOME = os.path.join(OUT, "src", "home-dark-en.png")

def bg():
    im = Image.new("RGB", (W, H), (0, 0, 0)); d = ImageDraw.Draw(im, "RGBA"); s = H / 1646
    for fx, fy, r, al, wd in [(.93,.2,300,100,8),(.93,.2,480,40,6),(.5,1.0,330,70,7),(.5,1.0,520,34,6),(.30,.86,46,96,8),(.70,.1,40,96,8),(.04,.2,130,90,7),(.62,.78,56,90,8)]:
        r *= s; cx, cy = W*fx, H*fy; d.ellipse((cx-r, cy-r, cx+r, cy+r), outline=(255,255,255,al), width=max(2, int(wd*s)))
    for fx, fy, r, al in [(.30,.15,170,34),(.74,.9,230,30),(.5,-.02,200,28),(.99,.72,200,30),(.04,.55,110,30)]:
        r *= s; cx, cy = W*fx, H*fy; d.ellipse((cx-r, cy-r, cx+r, cy+r), fill=(255,255,255,al))
    for fx, fy, r, c in [(.035,.07,26,(139,92,246)),(.965,.08,46,(251,191,36)),(.04,.93,34,(96,165,250)),(.965,.93,26,(45,212,191)),(.2,.035,24,(244,90,160)),(.8,.965,24,(244,90,160)),(.34,.975,18,(45,212,191)),(.66,.025,18,(251,191,36))]:
        r *= s; cx, cy = W*fx, H*fy; d.ellipse((cx-r, cy-r, cx+r, cy+r), fill=c)
    return im

def rmask(size, rad, ss=4):
    m = Image.new("L", (size[0]*ss, size[1]*ss), 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, size[0]*ss-1, size[1]*ss-1), radius=rad*ss, fill=255)
    return m.resize(size, Image.BOX)

def phone(path, h):
    im = Image.open(path).convert("RGB"); w = int(im.width*h/im.height); im = im.resize((w, h), Image.LANCZOS)
    b = max(8, int(h*.006)); rad = int(w*.128)
    out = Image.new("RGBA", (w+2*b, h+2*b), (0, 0, 0, 0))
    out.paste(Image.new("RGBA", out.size, (128, 124, 120, 255)), (0, 0), rmask(out.size, rad+b))
    out.paste(im, (b, b), rmask((w, h), rad)); return out, rad+b

def glow(img, x, y, w, h, rad, a=30):
    g = Image.new("RGBA", img.size, (0, 0, 0, 0)); ImageDraw.Draw(g).rounded_rectangle((x-20, y-20, x+w+20, y+h+20), radius=rad+20, fill=(255, 255, 255, a))
    g = g.filter(ImageFilter.GaussianBlur(60)); img.paste(g, (0, 0), g)

os.makedirs(OUT, exist_ok=True)
for code, folder in LANGS.items():
    d = os.path.join(SHOTS, folder)
    dark = os.path.join(OUT, "src", f"dark-{code}")   # повний темний набір мови, якщо є
    if all(os.path.exists(os.path.join(dark, f"{i}.png")) for i in (1, 2, 3)): d = dark
    elif not all(os.path.exists(os.path.join(d, f"{i}.png")) for i in (1, 2, 3)):
        d = os.path.join(SHOTS, "en-US"); print(f"{code}: немає скриншотів, тимчасово en-US")
    im = bg()
    hs, hc = int(2060*.95), int(2280*.95)          # бокові й центральний: -5%
    cw = int(1290*hc/2796); sw = int(1290*hs/2796)
    off = (cw + sw)//2 - 110                         # бокові трохи заходять під центральний
    for n, cx, h in [(1, W/2-off, hs), (3, W/2+off, hs), (2, W/2, hc)]:
        src = os.path.join(d, f"{n}.png")
        if d != dark and n == 1 and os.path.exists(DARK_HOME): src = DARK_HOME   # темний Home (поки лише англійський)
        p, r = phone(src, h); x = int(cx-p.width/2); y = int(H/2-p.height/2)
        glow(im, x, y, p.width, p.height, r); im.paste(p, (x, y), p)
    f = os.path.join(OUT, f"search-{code}-3840x2560.png"); im.save(f); print(f)
