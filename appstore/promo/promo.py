"""Картинка BandFace: три екрани застосунку й напис. python3 promo.py <тека екранів home/store/editor.png> <вихід.png>"""
import sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter
SRC, OUT = sys.argv[1:3]; W = H = 2000; K = 3
F = '/usr/share/fonts/opentype/inter/InterDisplay-{}.otf'
big = Image.new('RGB', (W * K, H * K)); d = ImageDraw.Draw(big, 'RGBA')
c = lambda x, y, r: tuple(v * K for v in (x - r, y - r, x + r, y + r))
for x, y, r, a, w in ((1720, 250, 210, 90, 6), (1720, 250, 340, 38, 5), (190, 1330, 260, 60, 5), (60, 420, 46, 90, 6), (1930, 1560, 60, 80, 6)): d.ellipse(c(x, y, r), outline=(255, 255, 255, a), width=w * K)
for x, y, r in ((300, 90, 130), (1900, 1130, 150), (40, 1830, 170)): d.ellipse(c(x, y, r), fill=(255, 255, 255, 30))
for x, y, r, v in ((1560, 78, 24, (251, 191, 36)), (80, 180, 18, (244, 90, 160)), (1932, 560, 18, (45, 212, 191)), (56, 1130, 20, (96, 165, 250)), (1800, 1770, 22, (139, 92, 246)), (330, 1560, 15, (251, 191, 36))): d.ellipse(c(x, y, r), fill=v)
im = big.resize((W, H), Image.LANCZOS)
def mask(w, h, r, k=4): m = Image.new('L', (w * k, h * k)); ImageDraw.Draw(m).rounded_rectangle((0, 0, w * k - 1, h * k - 1), r * k, fill=255); return m.resize((w, h), Image.BOX)
def phone(n, h, cx, top):
    w = round(1179 * h / 2556); b = round(h * .0105); r = round(w * .14); X, Y = round(cx - w / 2), top
    g = Image.new('L', (W, H)); ImageDraw.Draw(g).rounded_rectangle((X - b - 20, Y - b - 10, X + w + b + 20, Y + h + b + 40), r + 30, fill=215); im.paste((0, 0, 0), (0, 0), g.filter(ImageFilter.GaussianBlur(38)))
    im.paste((106, 108, 104), (X - b, Y - b), mask(w + 2 * b, h + 2 * b, r + b)); im.paste((0, 0, 0), (X - b + 4, Y - b + 4), mask(w + 2 * b - 8, h + 2 * b - 8, r + b - 4))
    im.paste(Image.open(f'{SRC}/{n}.png').convert('RGB').resize((w, h), Image.LANCZOS), (X, Y), mask(w, h, r))
phone('home', 1260, 337, 205); phone('editor', 1260, 1663, 205); phone('store', 1440, 1000, 90)
d = ImageDraw.Draw(im); d.text((W / 2, 1755), 'BandFace', (255, 255, 255), ImageFont.truetype(F.format('Bold'), 190), 'ms'); d.text((W / 2, 1868), "(WatchFace & App's Installer)", (176, 176, 184), ImageFont.truetype(F.format('Medium'), 76), 'ms')
im.save(OUT, optimize=True)
