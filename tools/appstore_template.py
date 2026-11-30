#!/usr/bin/env python3
"""Шаблон скриншотів App Store (стиль k2: чорний фон, титанова рамка, кола).
Чотири екрани, кожен зі своїм тлом і своїм положенням вікна:
  home    — Головна (затверджений дизайн k2)
  store   — Магазин         (вікно повернуто вправо)
  face    — Сторінка циферблата (як Головна, але вище)
  editor  — Полотно редактора   (вікно повернуто вліво)
Використання: python3 tools/appstore_template.py home|store|face|editor in.png out.png "Заголовок" "Підзаголовок"
Для кожної мови: python3 tools/appstore_template.py --all <папка_зі_знімками> <вихід> (знімки home.png store.png face.png editor.png; підписи з CAPTIONS)
"""
import os, sys
from PIL import Image, ImageChops, ImageDraw, ImageFont
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from appstore_shots import _squircle_mask, wrap, FONT, W, H

FRAME = 16
THEMES = {
    "dark": dict(top=(0, 0, 0), bot=(0, 0, 0), title=(255, 255, 255), sub=(160, 160, 168), cc=(255, 255, 255), amul=1.0, frame=(128, 124, 120), back_dim=0.42, back_alpha=1.0, back_mix=0.0),
    # світлий: фон додатку (#F2F1F6); кола темніші й виразніші, щоб усе було видно
    "light": dict(top=(242, 241, 246), bot=(232, 231, 238), title=(18, 18, 22), sub=(110, 110, 122), cc=(86, 86, 128), amul=1.5, frame=(88, 86, 84), back_dim=1.0, back_alpha=1.0, back_mix=0.55),
}
T = THEMES["dark"]

def set_theme(name):
    global T
    T = THEMES[name]

def _canvas():
    bg = Image.new("RGB", (W, H)); d = ImageDraw.Draw(bg)
    for yy in range(H):
        t = yy / (H - 1)
        d.line((0, yy, W, yy), fill=tuple(int(T["top"][i] + (T["bot"][i] - T["top"][i]) * t) for i in range(3)))
    return bg
# положення вікна: (зсув по x від центру, top, поворот, ширина екрана)
LAYOUT = {"home": (0, 950, 0, 1090), "store": (69, 1500, -15, 860), "face": (0, 720, 0, 1090), "editor": (-69, 1500, 15, 860)}   # (dx, top, кут °, ширина екрана; мінус = вправо)
# тло: кільця (cx, cy, r, alpha, width), заповнені (cx, cy, r, alpha), кольорові точки (cx, cy, r, rgb, заповнена)
BG = {
    "home": dict(
        rings=[(W - 200, 470, 220, 112, 8), (W - 200, 450, 360, 44, 6), (105, 1295, 45, 96, 6)],
        fills=[(80, 2160, 260, 32), (W - 105, 2375, 225, 22)],
        dots=[(W - 130, 440, 36, (251, 191, 36), 1), (W - 330, 690, 22, (244, 90, 160), 1),
              (150, 2300, 40, (45, 212, 191), 0), (W - 150, 2400, 70, (139, 92, 246), 0)]),
    "store": dict(  # кола знизу і по центру-зверху
        rings=[(W // 2 - 80, 330, 210, 112, 8), (W // 2 - 20, 250, 350, 45, 6), (W - 120, 1250, 44, 96, 6)],
        fills=[(120, 2300, 270, 32), (W - 60, 2000, 200, 22)],
        dots=[(W - 170, 900, 36, (244, 90, 160), 1), (130, 880, 24, (96, 165, 250), 1),
              (W - 200, 2430, 44, (251, 191, 36), 0), (260, 2480, 68, (45, 212, 191), 0)]),
    "stack": dict(  # Магазин: два телефони, кола зліва
        rings=[(190, 560, 210, 112, 8), (150, 470, 350, 44, 6), (W - 110, 1300, 46, 96, 6)],
        fills=[(W - 40, 2150, 280, 30), (110, 2400, 230, 22)],
        dots=[(W - 150, 330, 36, (96, 165, 250), 1), (330, 800, 24, (244, 90, 160), 1),
              (W - 200, 2450, 46, (251, 191, 36), 0), (200, 2200, 68, (139, 92, 246), 0)]),
    "fade": dict(  # Полотно: телефон зверху, підпис унизу
        rings=[(W - 120, 560, 200, 112, 8), (W - 110, 480, 340, 44, 6), (90, 1180, 44, 96, 6)],
        fills=[(30, 1500, 260, 30), (W - 30, 1850, 190, 22)],
        dots=[(W - 70, 260, 34, (139, 92, 246), 1), (65, 900, 22, (251, 191, 36), 1),
              (W - 70, 1500, 52, (244, 90, 160), 0), (70, 1950, 40, (45, 212, 191), 0)]),
    "face": dict(  # дзеркально: кола ліворуч
        rings=[(220, 520, 200, 112, 8), (170, 430, 340, 45, 6), (W - 110, 1400, 50, 96, 6)],
        fills=[(W - 40, 2050, 280, 30), (140, 2420, 200, 22)],
        dots=[(W - 110, 620, 34, (45, 212, 191), 1), (110, 610, 24, (251, 191, 36), 1),
              (W - 160, 2330, 44, (244, 90, 160), 0), (180, 2250, 66, (96, 165, 250), 0)]),
    "editor": dict(  # кола внизу і по центру
        rings=[(W // 2 + 250, 640, 190, 112, 8), (W // 2 + 330, 560, 330, 45, 6), (150, 1180, 40, 96, 6)],
        fills=[(-60, 2200, 300, 30), (W - 140, 1750, 190, 20)],
        dots=[(W - 130, 780, 38, (139, 92, 246), 1), (W // 2 - 60, 800, 22, (251, 191, 36), 1),
              (230, 2400, 46, (45, 212, 191), 0), (W - 200, 2450, 72, (244, 90, 160), 0)]),
}

def compose(kind, src, out, title, sub=""):
    if kind == "store": return compose_stack(src, out, title, sub)
    if kind == "editor": return compose_fade(src, out, title, sub)
    bg = _bg(kind)
    shot = Image.open(src).convert("RGB")
    dx, top, ang, pw = LAYOUT[kind]; x = (W - pw) // 2 + dx
    ph = round(pw * shot.height / shot.width); R = round(184 * pw / 1090)
    card = shot.resize((pw, ph), Image.LANCZOS).convert("RGBA")
    card.putalpha(_squircle_mask(pw, ph, R, n=2.6))
    outer = _squircle_mask(pw + 2 * FRAME, ph + 2 * FRAME, R + FRAME, n=2.6)
    win = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    win.paste(Image.new("RGBA", outer.size, T["frame"] + (255,)), (x - FRAME, top - FRAME), outer)
    win.paste(card, (x, top), card)
    if ang:   # поворот навколо середини видимої частини (щоб вікно не вилазило за краї); 3× для гладких країв
        k = 3; big = win.resize((W * k, H * k), Image.LANCZOS)
        big = big.rotate(ang, resample=Image.BICUBIC, center=((x + pw // 2) * k, 1900 * k))
        win = big.resize((W, H), Image.LANCZOS)
    vis_top = win.getchannel("A").point(lambda v: 255 if v > 40 else 0).getbbox()[1]
    d = ImageDraw.Draw(bg)
    ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 132), ImageFont.truetype(FONT.format("Medium"), 58)
    tl, sl = wrap(d, title, ft, W - 200), (wrap(d, sub, fs, W - 240) if sub else [])
    block = len(tl) * 150 + (10 + 74 * len(sl) if sl else 0) - 18
    y = max(60, (min(vis_top, 1060) - block) // 2)   # підпис по вертикалі посередині між верхом кадру і верхом телефона
    for line in tl: d.text((100, y), line, font=ft, fill=T["title"]); y += 150
    if sl:
        y += 10
        for line in sl: d.text((100, y), line, font=fs, fill=T["sub"]); y += 74
    bg.paste(win, (0, 0), win)
    bg.save(out, "PNG", optimize=True)


def _win(shot, pw, x, top, dim=1.0, alpha=1.0, mix=0.0):
    """Вікно телефона (екран + титанова рамка) на прозорому шарі кадру; dim<1 затемнює (задній план)"""
    from PIL import ImageEnhance
    ph = round(pw * shot.height / shot.width); R = round(184 * pw / 1090)
    card = shot.resize((pw, ph), Image.LANCZOS).convert("RGBA")
    if dim < 1: card = Image.merge("RGBA", ImageEnhance.Brightness(card.convert("RGB")).enhance(dim).split() + (Image.new("L", card.size, 255),))
    if mix:   # заднього плану: непрозорий, але «вицвілий» у колір тла
        tint = Image.new("RGB", card.size, T["bot"])
        card = Image.merge("RGBA", Image.blend(card.convert("RGB"), tint, mix).split() + (Image.new("L", card.size, 255),))
    card.putalpha(_squircle_mask(pw, ph, R, n=2.6))
    outer = _squircle_mask(pw + 2 * FRAME, ph + 2 * FRAME, R + FRAME, n=2.6)
    fc = tuple(int(v * dim * (1 - mix) + b * mix) for v, b in zip(T["frame"], T["bot"]))
    win = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    win.paste(Image.new("RGBA", outer.size, fc + (255,)), (x - FRAME, top - FRAME), outer)
    win.paste(card, (x, top), card)
    if alpha < 1: win.putalpha(win.getchannel("A").point(lambda v: int(v * alpha)))
    return win

PANO = ["home", "stack", "face", "fade"]   # порядок екранів у каруселі: кола перетинають межі й продовжуються на сусідньому
_pano = {}

def _pano_layer():
    """Одне суцільне тло на всі екрани поруч (4·W × H): кола, що виходять за край екрана, продовжуються на наступному"""
    key = id(T)
    if key in _pano: return _pano[key]
    lay = Image.new("RGBA", (W * len(PANO), H), (0, 0, 0, 0))
    def put(bbox, draw):   # окрема фігура з прозорістю складається поверх (а не затирає сусідні)
        x0, y0, x1, y1 = [int(v) for v in bbox]
        x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, lay.width), min(y1, H)
        if x1 <= x0 or y1 <= y0: return
        tmp = Image.new("RGBA", (x1 - x0, y1 - y0), (0, 0, 0, 0)); draw(ImageDraw.Draw(tmp), -x0, -y0)
        lay.alpha_composite(tmp, (x0, y0))
    for i, name in enumerate(PANO):
        spec, ox = BG[name], i * W
        for cx, cy, r, al, w in spec["rings"]:
            col = T["cc"] + (min(255, int(al * T["amul"])),)
            put((ox + cx - r - w, cy - r - w, ox + cx + r + w, cy + r + w), lambda d, sx, sy, cx=cx, cy=cy, r=r, w=w, col=col, ox=ox: d.ellipse((ox + cx - r + sx, cy - r + sy, ox + cx + r + sx, cy + r + sy), outline=col, width=w))
        for cx, cy, r, al in spec["fills"]:
            col = T["cc"] + (min(255, int(al * T["amul"])),)
            put((ox + cx - r, cy - r, ox + cx + r, cy + r), lambda d, sx, sy, cx=cx, cy=cy, r=r, col=col, ox=ox: d.ellipse((ox + cx - r + sx, cy - r + sy, ox + cx + r + sx, cy + r + sy), fill=col))
        for cx, cy, r, c, f in spec["dots"]:
            put((ox + cx - r - 9, cy - r - 9, ox + cx + r + 9, cy + r + 9), lambda d, sx, sy, cx=cx, cy=cy, r=r, c=c, f=f, ox=ox: d.ellipse((ox + cx - r + sx, cy - r + sy, ox + cx + r + sx, cy + r + sy), **({"fill": c + (255,)} if f else {"outline": c + (240,), "width": 9})))
    _pano[key] = lay
    return lay

def _bg(kind):
    bg = _canvas(); i = PANO.index(kind)
    lay = _pano_layer().crop((i * W, 0, (i + 1) * W, H))
    bg.paste(lay, (0, 0), lay); return bg

def _text(bg, title, sub, y0, y1):
    d = ImageDraw.Draw(bg)
    ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 132), ImageFont.truetype(FONT.format("Medium"), 58)
    tl, sl = wrap(d, title, ft, W - 200), (wrap(d, sub, fs, W - 240) if sub else [])
    block = len(tl) * 150 + (10 + 74 * len(sl) if sl else 0) - 18
    y = y0 + (y1 - y0 - block) // 2
    for line in tl: d.text((100, y), line, font=ft, fill=T["title"]); y += 150
    if sl:
        y += 10
        for line in sl: d.text((100, y), line, font=fs, fill=T["sub"]); y += 74

def compose_stack(src, out, title, sub=""):
    """Магазин: основний телефон праворуч, за ним затемнена копія зліва (глибина), без поворотів"""
    shot = Image.open(src).convert("RGB"); bg = _bg("stack")
    _text(bg, title, sub, 0, 1060)
    for win in (_win(shot, 740, 70, 1230, dim=T["back_dim"], alpha=T["back_alpha"], mix=T["back_mix"]), _win(shot, 900, 310, 1050)):
        bg.paste(win, (0, 0), win)
    bg.save(out, "PNG", optimize=True)

def compose_fade(src, out, title, sub=""):
    """Полотно: телефон зверху, нижня частина плавно тоне в чорне, підпис унизу"""
    shot = Image.open(src).convert("RGB"); bg = _bg("fade")
    win = _win(shot, 1000, 145, 150)
    a = win.getchannel("A"); fade = Image.linear_gradient("L").resize((W, 700)).transpose(Image.FLIP_TOP_BOTTOM)  # 255 зверху → 0 унизу
    mask = Image.new("L", (W, H), 255); mask.paste(fade, (0, 1450)); mask.paste(0, (0, 2150, W, H))
    win.putalpha(ImageChops.multiply(a, mask))
    bg.paste(win, (0, 0), win)
    _text(bg, title, sub, 2130, 2796)
    bg.save(out, "PNG", optimize=True)

# підписи для всіх мов (поки пропозиція)
CAPTIONS = {
    "en-US": {"home": ("Install watch faces in one tap", "Right from your iPhone"), "store": ("Hundreds of faces in the store", "Pick one and install it"), "face": ("See it before you install", "Preview, details, one tap"), "editor": ("Design your own face", "Edit it right on your iPhone")},
    "uk": {"home": ("Встановлюйте циферблати одним дотиком", "Прямо з iPhone"), "store": ("Сотні циферблатів у магазині", "Оберіть і встановіть"), "face": ("Дивіться перед встановленням", "Перегляд, подробиці, один дотик"), "editor": ("Створіть свій циферблат", "Редагуйте просто на iPhone")},
    "ru": {"home": ("Устанавливайте циферблаты одним касанием", "Прямо с iPhone"), "store": ("Сотни циферблатов в магазине", "Выберите и установите"), "face": ("Смотрите перед установкой", "Просмотр, подробности, одно касание"), "editor": ("Создайте свой циферблат", "Редактируйте прямо на iPhone")},
}

if __name__ == "__main__":
    if "--light" in sys.argv: sys.argv.remove("--light"); set_theme("light")
    if len(sys.argv) > 1 and sys.argv[1] == "--all":   # --all <папка зі знімками: <lang>/store.png …> <вихід>
        for lang, caps in CAPTIONS.items():
            os.makedirs(os.path.join(sys.argv[3], lang), exist_ok=True)
            for i, k in enumerate(("home", "store", "face", "editor"), 1):
                compose(k, os.path.join(sys.argv[2], lang, k + ".png"), os.path.join(sys.argv[3], lang, f"{i}_{k}.png"), *caps[k])
    elif len(sys.argv) > 4 and sys.argv[1] in LAYOUT:
        compose(sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5] if len(sys.argv) > 5 else "")
    else: sys.exit(__doc__)
