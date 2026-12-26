import os
#!/usr/bin/env python3
"""Оформлення скріншотів App Store: фон, підпис зверху, екран із заокругленими кутами й тінню, без рамки телефона.
Вхід — звичайний знімок екрана iPhone (будь-який розмір тієї ж пропорції), вихід — 1290×2796 (6,7″/6,9″).
Приклад: python3 tools/appstore_shots.py in.png out.png "Заголовок" "Підзаголовок" light|dark."""
import sys
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

W, H = 1290, 2796
FONT = "/usr/share/fonts/opentype/inter/InterDisplay-{}.otf"
# стилі: фон (верх, низ), колір заголовка, підзаголовка, вага шрифту, обводка екрана, тінь
STYLES = {
    "light": dict(bg=((244, 247, 252), (214, 226, 246)), title=(18, 28, 52), sub=(96, 108, 132), weight=("SemiBold", "Medium"),
                  edge=(255, 255, 255), shadow=(30, 50, 100, 90)),
    "dark": dict(bg=((16, 22, 40), (6, 8, 16)), title=(255, 255, 255), sub=(150, 164, 196), weight=("Light", "Light"),
                 edge=(80, 120, 220), shadow=(60, 110, 255, 90)),
}


def gradient(top, bottom):
    g = Image.new("RGB", (1, H))
    for y in range(H):
        t = y / (H - 1)
        g.putpixel((0, y), tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)))
    return g.resize((W, H))


def wrap(draw, text, font, width):
    lines, cur = [], ""
    for word in text.split():
        t = (cur + " " + word).strip()
        if draw.textlength(t, font=font) <= width or not cur:
            cur = t
        else:
            lines.append(cur); cur = word
    if cur: lines.append(cur)
    return lines


def compose(src, out, title, sub="", style="light"):
    st = STYLES[style]
    bg = gradient(*st["bg"])
    d = ImageDraw.Draw(bg)
    fb, fr = ImageFont.truetype(FONT.format(st["weight"][0]), 100), ImageFont.truetype(FONT.format(st["weight"][1]), 54)
    y = 190
    for line in wrap(d, title, fb, W - 200):
        d.text((W / 2, y), line, font=fb, fill=st["title"], anchor="ma"); y += 120
    if sub:
        y += 16
        for line in wrap(d, sub, fr, W - 280):
            d.text((W / 2, y), line, font=fr, fill=st["sub"], anchor="ma"); y += 70
    shot = Image.open(src).convert("RGB")
    pw = 980
    ph = round(pw * shot.height / shot.width)
    shot = shot.resize((pw, ph), Image.LANCZOS)
    x, top, r = (W - pw) // 2, max(y + 100, 620), 96
    # м'яка тінь
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((x, top + 40, x + pw, top + ph + 40), r, fill=st["shadow"])
    sh = sh.filter(ImageFilter.GaussianBlur(55))
    bg.paste(sh, (0, 0), sh)
    mask = Image.new("L", (pw, ph), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, pw, ph), r, fill=255)
    bg.paste(shot, (x, top), mask)
    # тонка світла обводка екрана, без рамки телефона
    ImageDraw.Draw(bg).rounded_rectangle((x, top, x + pw, top + ph), r, outline=st["edge"], width=3)
    bg.save(out, "PNG", optimize=True)


def _rounded(img, r, top_only=False):
    m = Image.new("L", img.size, 0)
    d = ImageDraw.Draw(m)
    d.rounded_rectangle((0, 0, img.width, img.height + (r * 2 if top_only else 0)), r, fill=255)
    out = img.convert("RGBA"); out.putalpha(m)
    return out


MASK = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "appstore", "shots", "iphone15pro-mask.png")

def device_masks(w, h, frame, ss=3):
    """Екран iPhone 15 Pro й рамка навколо нього: контур узято із симулятора (simctl screenshot --mask=alpha),
    рамка — точний паралельний контур, тож її товщина однакова і на прямих, і в кутах. Повертає (екран w×h, корпус (w+2·frame)×(h+2·frame))."""
    import numpy as np
    from scipy.ndimage import distance_transform_edt
    W2, H2, f = w * ss, h * ss, frame * ss
    m = np.asarray(Image.open(MASK).convert("L").resize((W2, H2), Image.LANCZOS))
    big = np.zeros((H2 + 2 * f, W2 + 2 * f), np.uint8); big[f:-f, f:-f] = m
    d = distance_transform_edt(big < 128)
    outer = Image.fromarray((np.clip(f + .5 - d, 0, 1) * 255).astype("uint8")).resize((w + 2 * frame, h + 2 * frame), Image.BOX)
    return Image.fromarray(m).resize((w, h), Image.BOX), outer

def _squircle_mask(w, h, r, n=None, ss=4, smoothing=0.6):
    """Маска зі «безперервним» скругленням Apple (corner smoothing 60 %, як у iOS і SwiftUI .continuous); r — радіус у пікселях.
    Геометрія кута — за відомим описом (figma-squircle): два кубічні Безьє з круговою дугою між ними."""
    import math
    W2, H2, R = w * ss, h * ss, r * ss
    if n:   # супереліпс (|x|^n + |y|^n = R^n у куті): підібраний за виміряним кутом справжнього iPhone 15 Pro
        e = 2 / n
        ts = [math.radians(i * 0.5) for i in range(0, 181)]
        pts = []
        for t in ts: pts.append((W2 - R + R * math.cos(t) ** e, R - R * math.sin(t) ** e))
        for t in ts: pts.append((R - R * math.sin(t) ** e, R - R * math.cos(t) ** e))
        for t in ts: pts.append((R - R * math.cos(t) ** e, H2 - R + R * math.sin(t) ** e))
        for t in ts: pts.append((W2 - R + R * math.sin(t) ** e, H2 - R + R * math.cos(t) ** e))
        mm = Image.new("L", (W2, H2), 0)
        ImageDraw.Draw(mm).polygon(pts, fill=255)
        return mm.resize((w, h), Image.LANCZOS)
    if smoothing <= 0:   # звичайне коло
        m0 = Image.new("L", (W2, H2), 0)
        ImageDraw.Draw(m0).rounded_rectangle((0, 0, W2 - 1, H2 - 1), R, fill=255)
        return m0.resize((w, h), Image.LANCZOS)
    p = min((1 + smoothing) * R, min(W2, H2) / 2)
    beta = math.pi / 2 * (1 - smoothing)
    theta = beta / 2
    alpha = math.pi / 4 * smoothing
    p3p4 = R * math.tan(theta / 2)
    L = math.sin(theta) * math.sqrt(2) * R
    c = p3p4 * math.cos(alpha)
    d = c * math.tan(alpha)
    bb = (p - L - c - d) / 3
    aa = 2 * bb

    def bez(p0, p1, p2, p3, k=16):
        out = []
        for i in range(k + 1):
            t = i / k; u = 1 - t
            out.append((u**3 * p0[0] + 3 * u * u * t * p1[0] + 3 * u * t * t * p2[0] + t**3 * p3[0],
                        u**3 * p0[1] + 3 * u * u * t * p1[1] + 3 * u * t * t * p2[1] + t**3 * p3[1]))
        return out

    # канонічний кут: рух уздовж +x, поворот у бік +y; від (0,0) до (p, p)
    P0, P1, P2, P3 = (0, 0), (aa, 0), (aa + bb, 0), (aa + bb + c, d)
    pts = bez(P0, P1, P2, P3)
    cx, cy = P3[0] + R * (-math.sin(alpha)), P3[1] + R * math.cos(alpha)
    for i in range(1, 25):
        phi = alpha + beta * i / 24
        pts.append((cx + R * math.sin(phi), cy - R * math.cos(phi)))
    P4 = pts[-1]
    pts += bez(P4, (P4[0] + d, P4[1] + c), (P4[0] + d, P4[1] + bb + c), (P4[0] + d, P4[1] + aa + bb + c))[1:]
    # чотири кути за годинниковою стрілкою
    poly = []
    for dx, dy in pts: poly.append((W2 - p + dx, dy))                  # правий верх
    for dx, dy in pts: poly.append((W2 - dy, H2 - p + dx))             # правий низ
    for dx, dy in pts: poly.append((p - dx, H2 - dy))                  # лівий низ
    for dx, dy in pts: poly.append((dy, p - dx))                       # лівий верх
    m = Image.new("L", (W2, H2), 0)
    ImageDraw.Draw(m).polygon(poly, fill=255)
    return m.resize((w, h), Image.LANCZOS)


THEMES = {
    # назва: (тло верх, тло низ, заголовок, підзаголовок, колір контурних кіл (RGBA), тінь екрана, обводка екрана)
    "d1": ((40, 35, 33), (15, 13, 13), (255, 255, 255), (172, 166, 162), (255, 255, 255), (0, 0, 0, 170), (112, 106, 104)),
    "d2": ((22, 36, 33), (8, 14, 13), (255, 255, 255), (150, 172, 166), (255, 255, 255), (0, 0, 0, 170), (88, 112, 106)),
    "l1": ((243, 243, 246), (222, 222, 228), (18, 18, 22), (104, 104, 114), (0, 0, 0), (20, 20, 40, 70), (60, 60, 68)),
    "l2": ((251, 246, 237), (236, 226, 209), (36, 30, 24), (126, 112, 96), (60, 40, 10), (60, 40, 10, 70), (80, 70, 60)),
    "l3": ((253, 240, 236), (244, 218, 216), (40, 24, 28), (136, 104, 108), (90, 20, 40), (90, 30, 50, 70), (84, 66, 70)),
    "l5": ((242, 241, 246), (232, 231, 238), (18, 18, 22), (110, 110, 122), (86, 86, 128), (20, 20, 44, 60), (64, 64, 74)),
    "d4": ((32, 32, 36), (12, 12, 13), (255, 255, 255), (170, 170, 178), (255, 255, 255), (0, 0, 0, 170), (110, 110, 118)),
    "d5": ((32, 31, 33), (11, 11, 12), (255, 255, 255), (172, 168, 166), (255, 255, 255), (0, 0, 0, 170), (112, 108, 106)),
    "l6": ((242, 241, 246), (232, 231, 238), (18, 18, 22), (110, 110, 122), (86, 86, 128), (20, 20, 44, 60), (64, 64, 74)),
    "l7": ((242, 241, 246), (232, 231, 238), (18, 18, 22), (110, 110, 122), (86, 86, 128), (20, 20, 44, 60), (64, 64, 74)),
    "l8": ((242, 241, 246), (232, 231, 238), (18, 18, 22), (110, 110, 122), (86, 86, 128), (20, 20, 44, 60), (64, 64, 74)),
    "k1": ((0, 0, 0), (0, 0, 0), (255, 255, 255), (160, 160, 168), (255, 255, 255), (0, 0, 0, 0), (60, 60, 64)),
    "k2": ((0, 0, 0), (0, 0, 0), (255, 255, 255), (160, 160, 168), (255, 255, 255), (0, 0, 0, 0), (60, 60, 64)),
    "d3": ((52, 52, 57), (22, 22, 24), (255, 255, 255), (176, 176, 184), (255, 255, 255), (0, 0, 0, 170), (122, 122, 130)),
    "b1": ((44, 106, 255), (24, 62, 196), (255, 255, 255), (214, 228, 255), (255, 255, 255), (4, 16, 80, 130), (176, 200, 255)),
    "l4": ((222, 223, 228), (190, 191, 199), (20, 20, 24), (92, 92, 104), (255, 255, 255), (20, 20, 40, 80), (64, 64, 72)),
}


EXTRA = {
    # pastel: заповнені пастельні кола; blob: м'яке кольорове світіння за екраном; frame: (товщина, колір) рамка навколо екрана
    "l6": {"pastel": True},
    "l7": {"blob": (170, 130, 255, 90)},
    "l8": {"frame": (22, (28, 28, 32))},
    "k1": {"frame": (8, (196, 196, 202))},
    "k2": {"frame": (16, (128, 124, 120))},
}


def compose_themed(src, out, title, sub, theme):
    """Той самий стиль, що gr21 (кола, скруглення за iPhone 15 Pro, екран нижче, підпис по центру), але з іншим тлом"""
    top_c, bot_c, tcol, scol, ccol, shcol, edge = THEMES[theme]
    bg = Image.new("RGB", (W, H))
    for yy in range(H):
        t = yy / (H - 1)
        ImageDraw.Draw(bg).line((0, yy, W, yy), fill=tuple(int(top_c[i] + (bot_c[i] - top_c[i]) * t) for i in range(3)))
    # м'яке світіння на тлі (d4 — нейтральне, d5 — тепле)
    glow_cfg = {"d4": ((W - 120, 520), 640, (255, 255, 255, 34)), "d5": ((W - 120, 520), 640, (251, 191, 36, 40))}.get(theme)
    if glow_cfg:
        (gx, gy), gr, gc = glow_cfg
        gl = Image.new("RGBA", (W, H), (0, 0, 0, 0)); ImageDraw.Draw(gl).ellipse((gx - gr, gy - gr, gx + gr, gy + gr), fill=gc)
        gl = gl.filter(ImageFilter.GaussianBlur(170)); bg.paste(gl, (0, 0), gl)
    shot = Image.open(src).convert("RGB")
    dark = theme.startswith("d") or theme.startswith("k") or theme == "b1"
    ex = EXTRA.get(theme, {})
    lay = Image.new("RGBA", (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(lay)
    k = {"l5": 2.4, "l6": 2.4, "l7": 2.4, "l8": 2.4, "d4": 1.5, "d5": 1.5, "k1": 1.6, "k2": 1.6}.get(theme, 1.0 if dark else 0.6)
    a = lambda v: int(v * k)
    dy = 130
    d.ellipse((W - 420, 120 + dy, W + 20, 560 + dy), outline=ccol + (a(70),), width=8)
    d.ellipse((W - 560, -40 + dy, W + 160, 680 + dy), outline=ccol + (a(28),), width=6)
    d.ellipse((-180, 1900, 340, 2420), fill=ccol + (a(20),))
    d.ellipse((W - 330, 2150, W + 120, 2600), fill=ccol + (a(14),))
    d.ellipse((60, 1250, 150, 1340), outline=ccol + (a(60),), width=6)
    for cx, cy, r, c, f in ((W - 130, 310 + dy, 36, (251, 191, 36), 1), (W - 330, 560 + dy, 22, (244, 90, 160), 1),
                            (150, 2300, 40, (45, 212, 191), 0), (W - 150, 2400, 70, (139, 92, 246), 0)):
        if f: d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=c + (255,))
        else: d.ellipse((cx - r, cy - r, cx + r, cy + r), outline=c + (240,), width=9)
    if ex.get("pastel"):
        for cx, cy, r, c in ((40, 1500, 190, (255, 205, 216, 255)), (W - 30, 1350, 150, (200, 215, 255, 255)), (W - 60, 1900, 200, (205, 240, 226, 255)),
                             (20, 2150, 170, (255, 226, 196, 255)), (W // 2 + 40, 2560, 220, (226, 210, 255, 255))):
            d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=c)
    bg.paste(lay, (0, 0), lay)
    if ex.get("blob"):
        bl = Image.new("RGBA", (W, H), (0, 0, 0, 0)); ImageDraw.Draw(bl).ellipse((120, 1250, W - 120, 2500), fill=ex["blob"])
        bl = bl.filter(ImageFilter.GaussianBlur(190)); bg.paste(bl, (0, 0), bl)
    d = ImageDraw.Draw(bg)
    ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 132), ImageFont.truetype(FONT.format("Medium"), 58)
    tl, sl = wrap(d, title, ft, W - 200), (wrap(d, sub, fs, W - 240) if sub else [])
    block = len(tl) * 150 + (10 + 74 * len(sl) if sl else 0) - 18
    y = max(80, (950 - block) // 2)
    for line in tl:
        d.text((100, y), line, font=ft, fill=tcol); y += 150
    if sl:
        y += 10
        for line in sl:
            d.text((100, y), line, font=fs, fill=scol); y += 74
    pw = 1090; ph = round(pw * shot.height / shot.width)
    card = shot.resize((pw, ph), Image.LANCZOS).convert("RGBA")
    card.putalpha(_squircle_mask(pw, ph, 184, n=2.6))
    x, top = (W - pw) // 2, 950
    fw, fc = ex.get("frame", (0, (0, 0, 0)))
    if fw:   # рамка навколо екрана: ззовні, за тим самим скругленням
        outer = _squircle_mask(pw + 2 * fw, ph + 2 * fw, 184 + fw, n=2.6)
        bg.paste(Image.new("RGBA", outer.size, fc + (255,)), (x - fw, top - fw), outer)
    elif shcol[3]:
        _shadow(bg, (x, top, x + pw, top + ph), 90, shcol, 60, 20)
    bg.paste(card, (x, top), card)
    if fw: bg.save(out, "PNG", optimize=True); return
    ring = Image.new("RGBA", (pw, ph), edge + (255,))
    m2 = Image.new("L", (pw, ph), 0); m2.paste(_squircle_mask(pw - 8, ph - 8, 180, n=2.6), (4, 4))
    bg.paste(ring, (x, top), ImageChops.subtract(_squircle_mask(pw, ph, 184, n=2.6), m2))
    bg.save(out, "PNG", optimize=True)


def _shadow(canvas, box, r, color, blur, dy=40):
    sh = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    x0, y0, x1, y1 = box
    ImageDraw.Draw(sh).rounded_rectangle((x0, y0 + dy, x1, y1 + dy), r, fill=color)
    sh = sh.filter(ImageFilter.GaussianBlur(blur))
    canvas.paste(sh, (0, 0), sh)


def compose_v2(src, out, title, sub="", style="bold"):
    """Нові розкладки: bold (суцільний колір, великий підпис ліворуч, екран виходить знизу),
    tilt (градієнт, нахилений екран), card (світле тло, картка з екраном)."""
    bg = Image.new("RGB", (W, H))
    shot = Image.open(src).convert("RGB")
    if style == "bold":
        bg = Image.new("RGB", (W, H), (38, 99, 255))
        d = ImageDraw.Draw(bg, "RGBA")
        d.ellipse((W - 520, -260, W + 360, 620), fill=(255, 255, 255, 34))
        d.ellipse((-340, 1500, 560, 2400), fill=(255, 255, 255, 22))
        ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 132), ImageFont.truetype(FONT.format("Medium"), 58)
        y = 190
        for line in wrap(d, title, ft, W - 200):
            d.text((100, y), line, font=ft, fill="white"); y += 150
        if sub:
            y += 10
            for line in wrap(d, sub, fs, W - 240):
                d.text((100, y), line, font=fs, fill=(205, 222, 255)); y += 74
        pw = 1090; ph = round(pw * shot.height / shot.width)
        card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 90)
        x, top = (W - pw) // 2, max(y + 110, 760)
        _shadow(bg, (x, top, x + pw, top + ph), 90, (5, 20, 90, 120), 50)
        bg.paste(card, (x, top), card)
    elif style == "tilt":
        top_c, bot_c = (108, 74, 255), (255, 120, 150)
        g = Image.new("RGB", (1, H))
        for yy in range(H):
            t = yy / (H - 1)
            g.putpixel((0, yy), tuple(int(top_c[i] + (bot_c[i] - top_c[i]) * t) for i in range(3)))
        bg = g.resize((W, H))
        d = ImageDraw.Draw(bg)
        ft, fs = ImageFont.truetype(FONT.format("Bold"), 112), ImageFont.truetype(FONT.format("Medium"), 56)
        y = 190
        for line in wrap(d, title, ft, W - 200):
            d.text((W / 2, y), line, font=ft, fill="white", anchor="ma"); y += 132
        if sub:
            y += 8
            for line in wrap(d, sub, fs, W - 260):
                d.text((W / 2, y), line, font=fs, fill=(255, 238, 246), anchor="ma"); y += 70
        pw = 900; ph = round(pw * shot.height / shot.width)
        card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 96)
        pad = 60
        layer = Image.new("RGBA", (pw + pad * 2, ph + pad * 2), (0, 0, 0, 0))
        sh = Image.new("RGBA", layer.size, (0, 0, 0, 0))
        ImageDraw.Draw(sh).rounded_rectangle((pad, pad + 40, pad + pw, pad + ph + 40), 96, fill=(30, 10, 80, 140))
        layer.alpha_composite(sh.filter(ImageFilter.GaussianBlur(45)))
        layer.alpha_composite(card, (pad, pad))
        layer = layer.rotate(-7, expand=True, resample=Image.BICUBIC)
        bg.paste(layer, ((W - layer.width) // 2 + 40, max(y + 20, 640)), layer)
    elif style == "hero":
        # циферблат крупним планом: вирізка капсули з екрана на кольоровому тлі зі світінням
        bg = Image.new("RGB", (W, H), (20, 28, 56))
        glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        ImageDraw.Draw(glow).ellipse((60, 900, W - 60, 2500), fill=(59, 130, 246, 170))
        gl = glow.filter(ImageFilter.GaussianBlur(170)); bg.paste(gl, (0, 0), gl)
        d = ImageDraw.Draw(bg)
        ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 120), ImageFont.truetype(FONT.format("Medium"), 58)
        y = 190
        for line in wrap(d, title, ft, W - 200):
            d.text((W / 2, y), line, font=ft, fill="white", anchor="ma"); y += 142
        if sub:
            for line in wrap(d, sub, fs, W - 260):
                d.text((W / 2, y + 8), line, font=fs, fill=(170, 190, 235), anchor="ma"); y += 72
        sw, sh_ = shot.size
        crop = shot.crop((int(sw * 0.085), int(sh_ * 0.265), int(sw * 0.355), int(sh_ * 0.495)))
        ch = 1450; cw = round(crop.width * ch / crop.height)
        crop = crop.resize((cw, ch), Image.LANCZOS)
        crop = _rounded(crop, 200)
        x, top = (W - cw) // 2, max(y + 120, 860)
        _shadow(bg, (x, top, x + cw, top + ch), 200, (0, 0, 0, 150), 60)
        bg.paste(crop, (x, top), crop)
    elif style == "bubble":
        bg = Image.new("RGB", (W, H), (255, 214, 64))
        d = ImageDraw.Draw(bg, "RGBA")
        d.ellipse((W - 600, 1700, W + 300, 2600), fill=(255, 255, 255, 70))
        ft, fs = ImageFont.truetype(FONT.format("Black"), 128), ImageFont.truetype(FONT.format("SemiBold"), 56)
        lines = wrap(d, title, ft, W - 280)
        bh = len(lines) * 150 + 120
        d.rounded_rectangle((70, 150, W - 70, 150 + bh), 110, fill=(16, 24, 48))
        y = 150 + 60
        for line in lines:
            d.text((W / 2, y), line, font=ft, fill="white", anchor="ma"); y += 150
        if sub:
            d.text((W / 2, 150 + bh + 70), sub, font=fs, fill=(60, 50, 10), anchor="ma")
        pw = 1000; ph = round(pw * shot.height / shot.width)
        card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 90)
        x, top = (W - pw) // 2, 150 + bh + 190
        _shadow(bg, (x, top, x + pw, top + ph), 90, (80, 60, 0, 120), 45)
        bg.paste(card, (x, top), card)
    elif style.startswith("bd"):
        # як bold (підпис ліворуч, екран знизу), але темне тло; bd1..bd5 — різні декори
        v = style[2:] or "1"
        BL, VI, PK, TL, AM = (59, 130, 246), (139, 92, 246), (244, 90, 160), (45, 212, 191), (251, 191, 36)
        bg = Image.new("RGB", (W, H), (9, 12, 22))
        lay = Image.new("RGBA", (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(lay)
        blur = None
        if v == "1":      # м'які світні плями
            d.ellipse((W - 620, -300, W + 300, 620), fill=BL + (200,)); d.ellipse((-400, 1500, 500, 2400), fill=VI + (170,)); blur = 150
        elif v == "2":    # суцільне велике коло + контурне
            d.ellipse((W - 520, -260, W + 360, 620), fill=BL + (255,)); d.ellipse((W - 640, -380, W + 480, 740), outline=BL + (110,), width=10)
            d.ellipse((-300, 1650, 420, 2370), outline=VI + (160,), width=12)
        elif v == "3":    # градієнт глибокий синій -> фіолетовий + контури
            for yy in range(H):
                t = yy / (H - 1)
                ImageDraw.Draw(bg).line((0, yy, W, yy), fill=(int(9 + 40 * t), int(12 + 8 * t), int(22 + 70 * t)))
            d.ellipse((W - 420, 120, W + 20, 560), outline=(255, 255, 255, 60), width=8); d.ellipse((-180, 1900, 340, 2420), fill=(255, 255, 255, 18))
        elif v == "4":    # концентричні кільця
            for r, a in ((380, 130), (560, 95), (740, 65), (920, 40)):
                d.ellipse((W - 160 - r, 260 - r, W - 160 + r, 260 + r), outline=BL + (a,), width=9)
            d.ellipse((W - 250, 170, W - 70, 350), fill=BL + (255,)); d.ellipse((90, 2300, 250, 2460), fill=PK + (255,)); d.ellipse((330, 2380, 420, 2470), outline=TL + (255,), width=8)
        else:             # різнокольорові дрібні кола
            for cx, cy, r, c, f in ((W - 130, 300, 150, BL, 1), (W - 300, 560, 46, AM, 1), (120, 1080, 60, PK, 1), (150, 1080, 120, VI, 0), (W - 100, 2150, 130, TL, 1), (W - 190, 2330, 200, BL, 0), (140, 2420, 70, AM, 0)):
                if f: d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=c + (255,))
                else: d.ellipse((cx - r, cy - r, cx + r, cy + r), outline=c + (230,), width=10)
        if blur: lay = lay.filter(ImageFilter.GaussianBlur(blur))
        bg.paste(lay, (0, 0), lay)
        d = ImageDraw.Draw(bg)
        ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 132), ImageFont.truetype(FONT.format("Medium"), 58)
        y = 190
        for i, line in enumerate(wrap(d, title, ft, W - 200)):
            d.text((100, y), line, font=ft, fill="white" if v != "5" or i == 0 else BL); y += 150
        if sub:
            y += 10
            for line in wrap(d, sub, fs, W - 240):
                d.text((100, y), line, font=fs, fill=(150, 168, 210)); y += 74
        pw = 1090; ph = round(pw * shot.height / shot.width)
        card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 90)
        x, top = (W - pw) // 2, max(y + 110, 760)
        _shadow(bg, (x, top, x + pw, top + ph), 90, BL + (110,), 70, 20)
        bg.paste(card, (x, top), card)
        ImageDraw.Draw(bg).rounded_rectangle((x, top, x + pw, top + ph), 90, outline=(88, 112, 190), width=4)
    elif style.startswith("gr"):
        # темно-сірий, за розкладкою bd3: градієнт + напівпрозорі кола (заповнені й контурні); gr1 нейтральний, gr2 тепліший, gr3 з кольоровими акцентами
        v = style[2:] or "1"
        corner = None   # варіанти скруглення: 18a — коло, 18b — м'який кут, 18c — сильніший
        if len(v) > 1 and v[-1] in "abc": corner, v = v[-1], v[:-1]
        CN, CR = {"a": (2.6, 184), "b": (0.35, 165), "c": (0.6, 185)}.get(corner, (0.6, 152))
        CSM = 0.0 if corner == "a" else CN   # a — супереліпс (n=CN), решта — згладжування
        top_c, bot_c = {"1": ((38, 38, 42), (18, 18, 20)), "2": ((52, 49, 48), (22, 21, 21)), "3": ((44, 44, 48), (16, 16, 18)), "4": ((26, 26, 29), (10, 10, 11)), "5": ((20, 20, 22), (6, 6, 7)), "6": ((15, 15, 17), (3, 3, 4)), "7": ((34, 34, 37), (13, 13, 14)), "8": ((29, 29, 32), (10, 10, 11)), "9": ((30, 30, 33), (12, 12, 12)), "10": ((30, 30, 33), (12, 12, 12)), "11": ((30, 30, 33), (12, 12, 12)), "12": ((30, 30, 33), (12, 12, 12)), "13": ((30, 30, 33), (12, 12, 12)), "14": ((30, 30, 33), (12, 12, 12)), "15": ((30, 30, 33), (12, 12, 12)), "16": ((30, 30, 33), (12, 12, 12)), "17": ((30, 30, 33), (12, 12, 12)), "18": ((30, 30, 33), (12, 12, 12))}.get(v, ((38, 38, 42), (18, 18, 20)))
        for yy in range(H):
            t = yy / (H - 1)
            ImageDraw.Draw(bg).line((0, yy, W, yy), fill=tuple(int(top_c[i] + (bot_c[i] - top_c[i]) * t) for i in range(3)))
        lay = Image.new("RGBA", (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(lay)
        dy = 130 if v in ("13", "14", "15", "16", "17", "18") else 0   # верхні кола нижче
        d.ellipse((W - 420, 120 + dy, W + 20, 560 + dy), outline=(255, 255, 255, 70), width=8)
        d.ellipse((W - 560, -40 + dy, W + 160, 680 + dy), outline=(255, 255, 255, 28), width=6)
        d.ellipse((-180, 1900, 340, 2420), fill=(255, 255, 255, 20))
        d.ellipse((W - 330, 2150, W + 120, 2600), fill=(255, 255, 255, 14))
        d.ellipse((60, 1250, 150, 1340), outline=(255, 255, 255, 60), width=6)
        if v in ("3", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16", "17", "18"):
            for cx, cy, r, c, f in ((W - 130, 310 + dy, 36, (251, 191, 36), 1), (W - 330, 560 + dy, 22, (244, 90, 160), 1), (150, 2300, 40, (45, 212, 191), 0), (W - 150, 2400, 70, (139, 92, 246), 0)):
                if f: d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=c + (255,))
                else: d.ellipse((cx - r, cy - r, cx + r, cy + r), outline=c + (240,), width=9)
        if v in ("14", "15", "16", "17"):
            # більше кольорових елементів: заповнені й контурні кола різних розмірів, частина визирає з-за краю екрана
            P = ((251, 191, 36), (244, 90, 160), (45, 212, 191), (139, 92, 246), (59, 130, 246), (255, 120, 80))
            more = ((W - 260, 790, 44, P[2], 1), (W - 90, 700, 58, P[3], 0), (W - 440, 380 + dy, 30, P[2], 0), (W - 70, 1160, 120, P[2], 0),
                    (60, 1420, 100, P[3], 1), (W - 40, 1780, 90, P[0], 1), (40, 2000, 150, P[1], 0), (W - 60, 2150, 60, P[5], 1),
                    (70, 2330, 55, P[4], 1), (W - 220, 2480, 110, P[3], 1), (260, 2480, 70, P[0], 0), (W // 2 + 120, 1000, 26, P[1], 1))
            keep = {"15": (0, 1, 6), "16": (0, 1, 4, 6, 7), "17": (0, 1, 4, 6, 7)}.get(v)
            if v == "17": more = tuple(((cx, cy, r, c, 0) if i == 4 else (cx, cy, r, c, f)) for i, (cx, cy, r, c, f) in enumerate(more))
            if keep: more = tuple(more[i] for i in keep)
            for cx, cy, r, c, f in more:
                if f: d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=c + (255,))
                else: d.ellipse((cx - r, cy - r, cx + r, cy + r), outline=c + (235,), width=9)
        bg.paste(lay, (0, 0), lay)
        d = ImageDraw.Draw(bg)
        ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 132), ImageFont.truetype(FONT.format("Medium"), 58)
        y = 190
        if v in ("12", "13", "14", "15", "16", "17", "18"):
            # підпис по центру вільної ділянки над екраном (екран на сталій висоті, як у gr10)
            tl, sl = wrap(d, title, ft, W - 200), (wrap(d, sub, fs, W - 240) if sub else [])
            block = len(tl) * 150 + (10 + 74 * len(sl) if sl else 0) - 18
            y = max(80, (950 - block) // 2)
        for line in wrap(d, title, ft, W - 200):
            d.text((100, y), line, font=ft, fill="white"); y += 150
        if sub:
            y += 10
            for line in wrap(d, sub, fs, W - 240):
                d.text((100, y), line, font=fs, fill=(165, 165, 172)); y += 74
        pw = 1090; ph = round(pw * shot.height / shot.width)
        card = shot.resize((pw, ph), Image.LANCZOS).convert("RGBA")
        if v in ("17", "18"):
            card.putalpha(_squircle_mask(pw, ph, CR, n=(CN if corner == "a" else None), smoothing=CSM))   # радіус iPhone 15 Pro: ~55 pt на екрані шириною 393 pt
        else:
            card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 90)
        x, top = (W - pw) // 2, (950 if v in ("12", "13", "14", "15", "16", "17", "18") else max(y + 110, 760) + {"9": 90, "10": 190, "11": 310}.get(v, 0))
        _shadow(bg, (x, top, x + pw, top + ph), 90, (0, 0, 0, 170), 60, 20)
        bg.paste(card, (x, top), card)
        if v in ("17", "18"):
            ring = Image.new("RGBA", (pw, ph), (105, 105, 112, 255)); inner = _squircle_mask(pw - 8, ph - 8, CR - 4, n=(CN if corner == "a" else None), smoothing=CSM)
            m2 = Image.new("L", (pw, ph), 0); m2.paste(inner, (4, 4))
            edge = ImageChops.subtract(_squircle_mask(pw, ph, CR, n=(CN if corner == "a" else None), smoothing=CSM), m2)
            bg.paste(ring, (x, top), edge)
        else:
            ImageDraw.Draw(bg).rounded_rectangle((x, top, x + pw, top + ph), 90, outline=(105, 105, 112), width=4)
    elif style.startswith("circles"):
        # темне тло, кольорові кола: заповнені й контурні; circles / circles2 (по центру) / circles3 (циферблат крупним планом)
        variant = style[7:] or "1"
        bg = Image.new("RGB", (W, H), (10, 13, 24))
        lay = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        d = ImageDraw.Draw(lay)
        C = {"blue": (59, 130, 246), "violet": (139, 92, 246), "pink": (244, 90, 160), "teal": (45, 212, 191), "amber": (251, 191, 36)}
        def fill(cx, cy, r, c, a=255): d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=C[c] + (a,))
        def ring(cx, cy, r, c, w=12, a=255): d.ellipse((cx - r, cy - r, cx + r, cy + r), outline=C[c] + (a,), width=w)
        if variant == "1":
            fill(W - 120, 330, 240, "blue"); ring(W - 120, 330, 330, "blue", 10, 150)
            fill(120, 1100, 130, "pink"); ring(170, 1130, 230, "violet", 12)
            fill(W - 90, 2150, 200, "violet"); ring(W - 90, 2150, 300, "teal", 12)
            fill(150, 2450, 110, "teal"); ring(330, 2300, 70, "amber", 10); fill(W // 2 + 80, 1000, 38, "amber")
        elif variant == "2":
            fill(160, 260, 150, "violet"); ring(160, 260, 250, "violet", 10, 140)
            fill(W - 180, 560, 90, "amber"); ring(W - 100, 500, 210, "pink", 12)
            ring(W // 2, 1500, 780, "blue", 10, 120); ring(W // 2, 1500, 930, "violet", 8, 90)
            fill(100, 1950, 120, "teal"); fill(W - 110, 2300, 160, "pink"); ring(W - 110, 2300, 260, "blue", 12)
        else:
            ring(W // 2, 1650, 560, "blue", 14); ring(W // 2, 1650, 760, "violet", 12, 200); ring(W // 2, 1650, 950, "pink", 10, 120)
            fill(190, 1150, 70, "amber"); fill(W - 160, 1000, 100, "teal"); fill(W - 230, 2250, 120, "pink"); fill(140, 2150, 90, "violet")
        bg.paste(lay, (0, 0), lay)
        d = ImageDraw.Draw(bg)
        ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 124), ImageFont.truetype(FONT.format("Medium"), 58)
        y = 200
        align = "l" if variant == "1" else "c"
        for line in wrap(d, title, ft, W - 220):
            if align == "l": d.text((100, y), line, font=ft, fill="white")
            else: d.text((W / 2, y), line, font=ft, fill="white", anchor="ma")
            y += 146
        if sub:
            for line in wrap(d, sub, fs, W - 260):
                if align == "l": d.text((100, y + 8), line, font=fs, fill=(150, 165, 205))
                else: d.text((W / 2, y + 8), line, font=fs, fill=(150, 165, 205), anchor="ma")
                y += 72
        if variant == "3":
            sw, sh_ = shot.size
            crop = shot.crop((int(sw * 0.085), int(sh_ * 0.265), int(sw * 0.355), int(sh_ * 0.495)))
            ch = 1350; cw = round(crop.width * ch / crop.height)
            card = _rounded(crop.resize((cw, ch), Image.LANCZOS), 190)
            x, top = (W - cw) // 2, max(y + 150, 960)
            _shadow(bg, (x, top, x + cw, top + ch), 190, (0, 0, 0, 170), 60)
            bg.paste(card, (x, top), card)
        else:
            pw = 1000; ph = round(pw * shot.height / shot.width)
            card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 90)
            x, top = (W - pw) // 2, max(y + 120, 820)
            _shadow(bg, (x, top, x + pw, top + ph), 90, (0, 0, 0, 170), 55)
            bg.paste(card, (x, top), card)
            ImageDraw.Draw(bg).rounded_rectangle((x, top, x + pw, top + ph), 90, outline=(90, 110, 190), width=3)
    elif style == "split":
        bg = Image.new("RGB", (W, H), (244, 246, 252))
        d = ImageDraw.Draw(bg, "RGBA")
        d.polygon([(0, 0), (W, 0), (W, 1180), (0, 1500)], fill=(38, 99, 255))
        d.polygon([(0, 1500), (W, 1180), (W, 1240), (0, 1560)], fill=(255, 200, 60))
        ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 118), ImageFont.truetype(FONT.format("Medium"), 56)
        y = 170
        for line in wrap(d, title, ft, W - 200):
            d.text((100, y), line, font=ft, fill="white"); y += 140
        if sub:
            for line in wrap(d, sub, fs, W - 240):
                d.text((100, y + 10), line, font=fs, fill=(210, 224, 255)); y += 70
        pw = 960; ph = round(pw * shot.height / shot.width)
        card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 90)
        x, top = (W - pw) // 2, max(y + 120, 700)
        _shadow(bg, (x, top, x + pw, top + ph), 90, (10, 30, 110, 120), 50)
        bg.paste(card, (x, top), card)
    elif style == "noir":
        bg = Image.new("RGB", (W, H), (10, 12, 20))
        glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        ImageDraw.Draw(glow).ellipse((-200, 1100, W + 200, 2600), fill=(38, 99, 255, 150))
        bg.paste(glow.filter(ImageFilter.GaussianBlur(160)), (0, 0), glow.filter(ImageFilter.GaussianBlur(160)))
        d = ImageDraw.Draw(bg)
        ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 128), ImageFont.truetype(FONT.format("Medium"), 56)
        y = 190
        for i, line in enumerate(wrap(d, title, ft, W - 200)):
            d.text((100, y), line, font=ft, fill=(255, 255, 255) if i == 0 else (96, 150, 255)); y += 150
        if sub:
            y += 8
            for line in wrap(d, sub, fs, W - 240):
                d.text((100, y), line, font=fs, fill=(150, 160, 186)); y += 70
        pw = 1000; ph = round(pw * shot.height / shot.width)
        card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 100)
        x, top = (W - pw) // 2, max(y + 110, 760)
        bg.paste(card, (x, top), card)
        ImageDraw.Draw(bg).rounded_rectangle((x, top, x + pw, top + ph), 100, outline=(70, 110, 220), width=4)
    elif style == "editorial":
        bg = Image.new("RGB", (W, H), (250, 244, 235))
        d = ImageDraw.Draw(bg, "RGBA")
        fserif = "/usr/share/fonts/truetype/crosextra/Caladea-Bold.ttf"
        try: ft = ImageFont.truetype(fserif, 150)
        except OSError: ft = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSerif-Bold.ttf", 130)
        fs = ImageFont.truetype(FONT.format("Medium"), 54)
        y = 180
        for line in wrap(d, title, ft, W - 200):
            d.text((100, y), line, font=ft, fill=(34, 28, 24)); y += 170
        if sub:
            for line in wrap(d, sub, fs, W - 240):
                d.text((100, y + 6), line, font=fs, fill=(130, 112, 98)); y += 68
        d.line((100, y + 40, 360, y + 40), fill=(224, 104, 58), width=10)
        pw = 960; ph = round(pw * shot.height / shot.width)
        card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 70)
        x, top = W - pw - 100, max(y + 150, 780)
        _shadow(bg, (x, top, x + pw, top + ph), 70, (90, 60, 30, 90), 45)
        bg.paste(card, (x, top), card)
    elif style == "giant":
        bg = Image.new("RGB", (W, H), (38, 99, 255))
        d = ImageDraw.Draw(bg, "RGBA")
        big = ImageFont.truetype(FONT.format("Black"), 520)
        word = title.split()[0].upper() if title else ""
        d.text((W / 2, 40), word, font=big, fill=(255, 255, 255, 40), anchor="ma")
        ft, fs = ImageFont.truetype(FONT.format("ExtraBold"), 110), ImageFont.truetype(FONT.format("Medium"), 56)
        y = 640
        for line in wrap(d, title, ft, W - 200):
            d.text((W / 2, y), line, font=ft, fill="white", anchor="ma"); y += 130
        if sub:
            for line in wrap(d, sub, fs, W - 260):
                d.text((W / 2, y + 6), line, font=fs, fill=(210, 224, 255), anchor="ma"); y += 70
        pw = 940; ph = round(pw * shot.height / shot.width)
        card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 90)
        x, top = (W - pw) // 2, max(y + 90, 1180)
        _shadow(bg, (x, top, x + pw, top + ph), 90, (5, 20, 90, 130), 50)
        bg.paste(card, (x, top), card)
    elif style == "duo":
        bg = Image.new("RGB", (W, H), (255, 255, 255))
        d = ImageDraw.Draw(bg, "RGBA")
        d.rectangle((0, 0, W, 1250), fill=(16, 24, 48))
        ft, fs = ImageFont.truetype(FONT.format("Bold"), 112), ImageFont.truetype(FONT.format("Medium"), 56)
        y = 190
        for line in wrap(d, title, ft, W - 200):
            d.text((W / 2, y), line, font=ft, fill="white", anchor="ma"); y += 132
        if sub:
            for line in wrap(d, sub, fs, W - 260):
                d.text((W / 2, y + 6), line, font=fs, fill=(140, 156, 196), anchor="ma"); y += 70
        pw = 960; ph = round(pw * shot.height / shot.width)
        card = _rounded(shot.resize((pw, ph), Image.LANCZOS), 90)
        x, top = (W - pw) // 2, max(y + 110, 700)
        _shadow(bg, (x, top, x + pw, top + ph), 90, (10, 20, 60, 110), 50)
        bg.paste(card, (x, top), card)
        d = ImageDraw.Draw(bg)
        d.rounded_rectangle((x, top, x + pw, top + ph), 90, outline=(220, 228, 245), width=3)
    else:  # card
        bg = Image.new("RGB", (W, H), (245, 246, 250))
        d = ImageDraw.Draw(bg, "RGBA")
        tag = "BANDFACE"
        ftag = ImageFont.truetype(FONT.format("SemiBold"), 44)
        tw = d.textlength(tag, font=ftag)
        d.rounded_rectangle((100, 170, 100 + tw + 70, 250), 40, fill=(38, 99, 255, 255))
        d.text((135, 183), tag, font=ftag, fill="white")
        ft, fs = ImageFont.truetype(FONT.format("Bold"), 118), ImageFont.truetype(FONT.format("Medium"), 56)
        y = 310
        for line in wrap(d, title, ft, W - 200):
            d.text((100, y), line, font=ft, fill=(16, 24, 48)); y += 140
        if sub:
            y += 6
            for line in wrap(d, sub, fs, W - 240):
                d.text((100, y), line, font=fs, fill=(104, 112, 134)); y += 70
        cw = 1090; pw = cw - 80; ph = round(pw * shot.height / shot.width)
        x, top = (W - cw) // 2, max(y + 100, 760)
        _shadow(bg, (x, top, x + cw, top + ph + 120), 110, (20, 40, 100, 70), 60)
        d.rounded_rectangle((x, top, x + cw, top + ph + 200), 110, fill=(255, 255, 255, 255))
        inner = _rounded(shot.resize((pw, ph), Image.LANCZOS), 80)
        bg.paste(inner, (x + 40, top + 40), inner)
    bg.save(out, "PNG", optimize=True)


if __name__ == "__main__":
    if len(sys.argv) > 5 and sys.argv[5] in THEMES:
        compose_themed(sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5]); sys.exit()
    if len(sys.argv) > 5 and (sys.argv[5].startswith("circles") or sys.argv[5].startswith("bd") or sys.argv[5].startswith("gr") or sys.argv[5] in ("bold", "tilt", "card", "split", "noir", "editorial", "giant", "duo", "hero", "bubble")):
        compose_v2(sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5]); sys.exit()
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    compose(sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4] if len(sys.argv) > 4 else "", sys.argv[5] if len(sys.argv) > 5 else "light")
