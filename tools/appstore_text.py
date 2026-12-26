"""Підписи знімків App Store всіма мовами: латиниця й кирилиця — Inter Display, ja/zh/ko/ar — Noto Sans тієї ж товщини.
Шрифти Noto (npm @fontsource/noto-sans-{jp,sc,kr,arabic}, ліцензія OFL) у репозиторій не кладемо: тека з noto-{jp,sc,kr,arabic}-{500,700,800}.ttf — у змінній NOTO.
Слова латиницею (iPhone, Smart Band) в усіх мовах малює Inter. Арабська — справа наліво, від правого краю."""
import os, re
from PIL import ImageDraw, ImageFont
INTER = "/usr/share/fonts/opentype/inter/InterDisplay-{}.otf"
NOTO = {"ja": "jp", "zh": "sc", "ko": "kr", "ar": "arabic"}
WEIGHT = {"Medium": 500, "Bold": 700, "ExtraBold": 800}

class Font:
    def __init__(s, lang, weight, size):
        s.lang, s.rtl = lang, lang == "ar"; s.inter = ImageFont.truetype(INTER.format(weight), size); s.alt = None
        if lang in NOTO: s.alt = ImageFont.truetype(os.path.join(os.environ["NOTO"], f"noto-{NOTO[lang]}-{WEIGHT[weight]}.ttf"), round(size * (1.04 if s.rtl else .96)))
    def runs(s, text):
        """Шматки (шрифт, текст, параметри) зліва направо на екрані"""
        if not s.alt: return [(s.inter, text, {})]
        kw = dict(direction="rtl", language="ar") if s.rtl else {}
        out = [(s.inter, t, {}) if re.match(r"[A-Za-z0-9]", t) else (s.alt, t, kw) for t in re.findall(r"[A-Za-z0-9](?:[A-Za-z0-9 &]*[A-Za-z0-9])?|[^A-Za-z0-9]+", text)]
        return out[::-1] if s.rtl else out
    def length(s, text): return sum(f.getlength(t, **k) for f, t, k in s.runs(text))
    def wrap(s, text, width):
        """Рядки: «\\n» — перенос вручну (ja, zh), решта за словами"""
        lines = []
        for part in text.split("\n"):
            cur = ""
            for w in part.split(" "):
                t = (cur + " " + w).strip()
                if not cur or s.length(t) <= width: cur = t
                else: lines.append(cur); cur = w
            lines.append(cur)
        return lines
    def draw(s, d, x, base, text, fill):
        """x — лівий край, base — базова лінія; повертає рамку фарби"""
        box = None
        for f, t, k in s.runs(text):
            b = d.textbbox((x, base), t, font=f, anchor="ls", **k); d.text((x, base), t, font=f, fill=fill, anchor="ls", **k); x += f.getlength(t, **k)
            box = b if box is None else (min(box[0], b[0]), min(box[1], b[1]), max(box[2], b[2]), max(box[3], b[3]))
        return box
