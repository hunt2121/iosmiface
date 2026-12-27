#!/usr/bin/env python3
"""Search Results (3:2, 3840×2560, PNG без прозорості) для сторінки продукту App Store.
Три екрани: Головна, Магазин (по центру), Редактор. Знімки із симулятора (appstore-shots.yml): <тека>/<мова>/{home,store,editor}.png.
Використання: python3 appstore/product-page/product_page_search.py <тека_знімків> [вихідна_тека]  (за замовчуванням ця тека)"""
import os, sys
from PIL import Image, ImageDraw, ImageFilter
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(ROOT, "tools"))
import appstore_layers as L
from appstore_shots import device_masks   # справжній контур екрана iPhone 15 Pro
PSD = None
if "--psd" in sys.argv: i = sys.argv.index("--psd"); PSD = sys.argv[i + 1]; del sys.argv[i:i + 2]; os.makedirs(PSD, exist_ok=True)   # --psd <тека>: ще й вихідні файли з шарами
SHOTS = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else HERE
W, H = 3840, 2560

def bg(k=3):
    """Тло з колами; малюється втричі більшим і зменшується, щоб кола були гладкі"""
    W, H = 3840 * k, 2560 * k
    im = Image.new("RGB", (W, H), (0, 0, 0)); d = ImageDraw.Draw(im, "RGBA"); s = H / 1646
    for fx, fy, r, al, wd in [(.93,.2,300,100,8),(.93,.2,480,40,6),(.5,1.0,330,70,7),(.5,1.0,520,34,6),(.30,.86,46,96,8),(.70,.1,40,96,8),(.04,.2,130,90,7),(.62,.78,56,90,8)]:
        r *= s; cx, cy = W*fx, H*fy; d.ellipse((cx-r, cy-r, cx+r, cy+r), outline=(255,255,255,al), width=max(2, int(wd*s)))
    for fx, fy, r, al in [(.30,.15,170,34),(.74,.9,230,30),(.5,-.02,200,28),(.99,.72,200,30),(.04,.55,110,30)]:
        r *= s; cx, cy = W*fx, H*fy; d.ellipse((cx-r, cy-r, cx+r, cy+r), fill=(255,255,255,al))
    for fx, fy, r, c in [(.035,.07,26,(139,92,246)),(.965,.08,46,(251,191,36)),(.04,.93,34,(96,165,250)),(.965,.93,26,(45,212,191)),(.2,.035,24,(244,90,160)),(.8,.965,24,(244,90,160)),(.34,.975,18,(45,212,191)),(.66,.025,18,(251,191,36))]:
        r *= s; cx, cy = W*fx, H*fy; d.ellipse((cx-r, cy-r, cx+r, cy+r), fill=c)
    return im.resize((W // k, H // k), Image.LANCZOS)

def phone(path, h):
    im = Image.open(path).convert("RGB"); w = round(im.width*h/im.height); im = im.resize((w, h), Image.LANCZOS)
    b = max(8, int(h*.006)); rad = round(.14*w)
    scr, body = device_masks(w, h, b)
    out = Image.new("RGBA", body.size, (0, 0, 0, 0))
    out.paste(Image.new("RGBA", out.size, (128, 124, 120, 255)), (0, 0), body)
    out.paste(im, (b, b), scr); im.putalpha(scr); return out, rad+b, body, im, b

def glow(img, x, y, w, h, rad, name, a=30):
    g = Image.new("RGBA", img.size, (0, 0, 0, 0)); ImageDraw.Draw(g).rounded_rectangle((x-20, y-20, x+w+20, y+h+20), radius=rad+20, fill=(255, 255, 255, a))
    g = g.filter(ImageFilter.GaussianBlur(60)); L.put(img, name + ": сяйво", g)

os.makedirs(OUT, exist_ok=True)
for code in sorted(os.listdir(SHOTS)):
    d = os.path.join(SHOTS, code)
    if not all(os.path.exists(os.path.join(d, n + ".png")) for n in ("home", "store", "editor")): continue
    if PSD: L.start()
    im = bg(); L.add("Кола", im.convert("RGBA"))
    hs, hc = int(2060*.95), int(2280*.95)          # бокові й центральний: -5%
    cw = int(1290*hc/2796); sw = int(1290*hs/2796)
    off = (cw + sw)//2 - 110                         # бокові трохи заходять під центральний
    for n, cx, h, t in [("home", W/2-off, hs, "Головна"), ("editor", W/2+off, hs, "Редактор"), ("store", W/2, hc, "Магазин")]:
        p, r, body, shot, b = phone(os.path.join(d, n + ".png"), h); x = int(cx-p.width/2); y = int(H/2-p.height/2)
        glow(im, x, y, p.width, p.height, r, t); im.paste(p, (x, y), p)
        fr = L.frame(body, (128, 124, 120)); L.add(t + ": рамка", fr, x, y); L.add(t + ": знімок екрана", shot, x+b, y+b)
    f = os.path.join(OUT, f"search-{code}-3840x2560.png"); im.save(f); print(f)
    if PSD: print(code, "відмінність .psd від PNG:", L.save(os.path.join(PSD, f"search-{code}.psd"), im))
