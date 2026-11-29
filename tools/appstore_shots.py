#!/usr/bin/env python3
"""Оформлення скріншотів App Store: фон, підпис зверху, екран із заокругленими кутами й тінню, без рамки телефона.
Вхід — звичайний знімок екрана iPhone (будь-який розмір тієї ж пропорції), вихід — 1290×2796 (6,7″/6,9″).
Приклад: python3 tools/appstore_shots.py in.png out.png "Заголовок" "Підзаголовок" light|dark."""
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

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
    if len(sys.argv) > 5 and sys.argv[5] in ("bold", "tilt", "card"):
        compose_v2(sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5]); sys.exit()
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    compose(sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4] if len(sys.argv) > 4 else "", sys.argv[5] if len(sys.argv) > 5 else "light")
