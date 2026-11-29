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


if __name__ == "__main__":
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    compose(sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4] if len(sys.argv) > 4 else "", sys.argv[5] if len(sys.argv) > 5 else "light")
