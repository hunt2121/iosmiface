#!/usr/bin/env python3
"""Оформлення скріншотів App Store: градієнтний фон, підпис зверху, телефон із рамкою, що виходить за нижній край.
Вхід — звичайний знімок екрана iPhone (будь-який розмір тієї ж пропорції), вихід — 1290×2796 (6,7″/6,9″).
Приклад: python3 tools/appstore_shots.py in.png out.png "Заголовок" "Підзаголовок"."""
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

W, H = 1290, 2796
FONT_B = "/usr/share/fonts/opentype/inter/Inter-Bold.otf"
FONT_R = "/usr/share/fonts/opentype/inter/Inter-Medium.otf"
TOP, BOTTOM = (59, 130, 246), (20, 34, 74)   # синій акцент застосунку → темний


def gradient():
    g = Image.new("RGB", (1, H))
    for y in range(H):
        t = y / (H - 1)
        g.putpixel((0, y), tuple(int(TOP[i] + (BOTTOM[i] - TOP[i]) * t) for i in range(3)))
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


def compose(src, out, title, sub=""):
    bg = gradient()
    d = ImageDraw.Draw(bg)
    fb, fr = ImageFont.truetype(FONT_B, 104), ImageFont.truetype(FONT_R, 56)
    y = 170
    for line in wrap(d, title, fb, W - 180):
        d.text((W / 2, y), line, font=fb, fill="white", anchor="ma"); y += 124
    if sub:
        y += 14
        for line in wrap(d, sub, fr, W - 260):
            d.text((W / 2, y), line, font=fr, fill=(214, 228, 255), anchor="ma"); y += 72
    shot = Image.open(src).convert("RGB")
    pw = 1000
    ph = round(pw * shot.height / shot.width)
    shot = shot.resize((pw, ph), Image.LANCZOS)
    x, top = (W - pw) // 2, max(y + 90, 640)
    r, bz = 120, 22
    # тінь
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((x - bz, top - bz + 30, x + pw + bz, top + ph + bz + 30), r + bz, fill=(0, 0, 0, 150))
    bg.paste(sh.filter(ImageFilter.GaussianBlur(40)), (0, 0), sh.filter(ImageFilter.GaussianBlur(40)))
    d = ImageDraw.Draw(bg)
    d.rounded_rectangle((x - bz, top - bz, x + pw + bz, top + ph + bz), r + bz, fill=(18, 18, 20))
    d.rounded_rectangle((x - bz, top - bz, x + pw + bz, top + ph + bz), r + bz, outline=(90, 92, 100), width=3)
    mask = Image.new("L", (pw, ph), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, pw, ph), r, fill=255)
    bg.paste(shot, (x, top), mask)
    bg.save(out, "PNG", optimize=True)


if __name__ == "__main__":
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    compose(sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4] if len(sys.argv) > 4 else "")
