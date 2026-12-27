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
from appstore_shots import device_masks, W, H
from appstore_text import Font
import appstore_layers as L

FRAME = 16
THEMES = {
    "dark": dict(top=(0, 0, 0), bot=(0, 0, 0), title=(255, 255, 255), sub=(160, 160, 168), cc=(255, 255, 255), amul=1.0, frame=(128, 124, 120), back_dim=0.42, back_alpha=1.0, back_mix=0.0),
    # світлий: фон додатку (#F2F1F6); кола темніші й виразніші, щоб усе було видно
    "light": dict(top=(242, 241, 246), bot=(232, 231, 238), title=(18, 18, 22), sub=(110, 110, 122), cc=(86, 86, 128), amul=1.5, frame=(88, 86, 84), back_dim=1.0, back_alpha=1.0, back_mix=0.55),
}
T = THEMES["dark"]
LANG = "en"   # мова підписів: шрифт і напрям письма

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
    # Кола лежать лише у вільних зонах (поза телефонами); великі кільця на стиках екранів продовжуються на сусідньому
    "home": dict(  # право-верх: пара кілець (виходить за правий край → продовжується в Магазині)
        rings=[(W, 450, 220, 112, 8), (W, 450, 360, 44, 6), (225, 700, 34, 96, 9)],
        fills=[(50, 760, 110, 32), (80, 2160, 260, 32), (W - 105, 2375, 225, 22)],
        dots=[(W - 110, 450, 36, (251, 191, 36), 1), (W - 330, 690, 22, (244, 90, 160), 1)]),
    "stack": dict(  # право-верх: пара кілець (виходить за правий край → продовжується на сторінці циферблата)
        rings=[(W, 330, 180, 112, 8), (W, 330, 300, 44, 6), (260, 900, 40, 96, 9)],
        fills=[(460, 140, 120, 30), (W - 40, 2150, 280, 30)],
        dots=[(W - 90, 330, 30, (96, 165, 250), 1), (330, 800, 24, (244, 90, 160), 1)]),
    "face": dict(  # право-верх: кільце на стик із Полотном; ліворуч — жовта крапка
        rings=[(W - 20, 380, 120, 112, 8), (W - 110, 640, 36, 96, 9)],
        fills=[(W, 2050, 120, 30)],   # не заходить під телефон Полотна: крізь його згасання просвічувало
        dots=[(W - 230, 560, 26, (45, 212, 191), 1), (430, 640, 24, (251, 191, 36), 1)]),
    "fade": dict(  # лише бічні поля й порожні кути навколо телефона та підпису
        rings=[(W - 70, 1500, 52, 96, 9), (70, 1250, 40, 96, 9)],
        fills=[(20, 1450, 100, 30), (W - 60, 2700, 150, 30), (W + 20, 1850, 130, 22)],
        dots=[(W - 70, 260, 34, (139, 92, 246), 1), (65, 900, 22, (251, 191, 36), 1)]),
}

def compose(kind, src, out, title, sub="", badge=""):
    if kind == "store": return compose_stack(src, out, title, sub)
    if kind == "editor": return compose_fade(src, out, title, sub)
    bg = _bg(kind)
    shot = Image.open(src).convert("RGB")
    dx, top, ang, pw = LAYOUT[kind]; x = (W - pw) // 2 + dx
    ph = round(pw * shot.height / shot.width); scr, outer = device_masks(pw, ph, FRAME)
    card = shot.resize((pw, ph), Image.LANCZOS).convert("RGBA")
    card.putalpha(scr)
    win = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    win.paste(Image.new("RGBA", outer.size, T["frame"] + (255,)), (x - FRAME, top - FRAME), outer)
    win.paste(card, (x, top), card)
    if ang:   # поворот навколо середини видимої частини (щоб вікно не вилазило за краї); 3× для гладких країв
        k = 3; big = win.resize((W * k, H * k), Image.LANCZOS)
        big = big.rotate(ang, resample=Image.BICUBIC, center=((x + pw // 2) * k, 1900 * k))
        win = big.resize((W, H), Image.LANCZOS)
    vis_top = win.getchannel("A").point(lambda v: 255 if v > 40 else 0).getbbox()[1]
    d = ImageDraw.Draw(bg)
    ft, fs = Font(LANG, "ExtraBold", 132), Font(LANG, "Medium", 58)
    tl, sl = ft.wrap(title, W - 200), (fs.wrap(sub, W - 240) if sub else [])
    block = len(tl) * 150 + (10 + 74 * len(sl) if sl else 0) - 18
    y = max(60, (min(vis_top, 1060) - block) // 2)   # підпис по вертикалі посередині між верхом кадру і верхом телефона
    for line in tl: _line(d, (100, y), line, ft, T["title"]); y += 150
    if sl:
        y += 10
        for line in sl: _line(d, (100, y), line, fs, T["sub"]); y += 74
    if badge and kind == "home":   # таблетка сумісності: по центру екрана й посередині між підписом і рамкою телефона
        fb = Font(LANG, "Medium", 52); tw = fb.length(badge)
        cy = ((y - 16) + (top - FRAME)) // 2   # y - 16 ≈ низ підзаголовка
        pw_, ph_ = tw + 80, 100
        x0 = (W - pw_) / 2
        bx0, by0, bx1, by1 = int(x0) - 4, int(cy - ph_ / 2) - 4, int(x0 + pw_) + 5, int(cy + ph_ / 2) + 5
        pl = Image.new("RGBA", ((bx1 - bx0) * SS, (by1 - by0) * SS), tuple(T["sub"]) + (0,))
        ImageDraw.Draw(pl).rounded_rectangle(((x0 - bx0) * SS, (cy - ph_ / 2 - by0) * SS, (x0 + pw_ - bx0) * SS, (cy + ph_ / 2 - by0) * SS), 50 * SS, outline=T["sub"], width=4 * SS)
        _TEXT.append((bx0, by0, bx1, by1)); pl = pl.resize((bx1 - bx0, by1 - by0), Image.LANCZOS); L.put(bg, "Таблетка", pl, bx0, by0)
        d = ImageDraw.Draw(bg)
        a, de = fb.inter.getmetrics(); pos = ((W - tw) / 2, cy + (a - de) / 2); fb.draw(d, *pos, badge, T["sub"])
        L.text((W, H), "Напис у таблетці", T["sub"], lambda d, c: fb.draw(d, *pos, badge, c))
    _WINS.append(win.getchannel("A")); bg.paste(win, (0, 0), win); _rec_win("", card, scr, outer, T["frame"], x, top)
    _small(bg, kind, [win.getchannel("A")])
    bg.save(out, "PNG", optimize=True)


def _rec_win(name, card, scr, outer, col, x, top):
    """Для .psd: рамка й знімок екрана окремими шарами"""
    if not L.on(): return
    f = L.frame(outer, col)
    L.add(name + "Рамка телефона", f, x - FRAME, top - FRAME); L.add(name + "Знімок екрана", card, x, top)

def _win(shot, pw, x, top, dim=1.0, alpha=1.0, mix=0.0, name=""):
    """Вікно телефона (екран + титанова рамка) на прозорому шарі кадру; dim<1 затемнює (задній план)"""
    from PIL import ImageEnhance
    ph = round(pw * shot.height / shot.width); scr, outer = device_masks(pw, ph, FRAME)
    card = shot.resize((pw, ph), Image.LANCZOS).convert("RGBA")
    if dim < 1: card = Image.merge("RGBA", ImageEnhance.Brightness(card.convert("RGB")).enhance(dim).split() + (Image.new("L", card.size, 255),))
    if mix:   # заднього плану: непрозорий, але «вицвілий» у колір тла
        tint = Image.new("RGB", card.size, T["bot"])
        card = Image.merge("RGBA", Image.blend(card.convert("RGB"), tint, mix).split() + (Image.new("L", card.size, 255),))
    card.putalpha(scr)
    fc = tuple(int(v * dim * (1 - mix) + b * mix) for v, b in zip(T["frame"], T["bot"]))
    win = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    win.paste(Image.new("RGBA", outer.size, fc + (255,)), (x - FRAME, top - FRAME), outer)
    win.paste(card, (x, top), card)
    _rec_win(name, card, scr, outer, fc, x, top)
    if alpha < 1: win.putalpha(win.getchannel("A").point(lambda v: int(v * alpha)))
    return win

PANO = ["home", "stack", "face", "fade"]   # порядок екранів у каруселі: кола перетинають межі й продовжуються на сусідньому
_pano = {}
_WINS = []   # маски вікон телефонів останнього екрана (для перевірки, що кола не лізуть на телефони)

SS = 4   # згладжування кіл і таблетки: малюємо в SS разів більшому масштабі й зменшуємо

def _aa_ellipse(lay, cx, cy, r, col, width=0):
    """Згладжене коло/кільце, складене поверх (з прозорістю), з урахуванням країв полотна"""
    pad = width + 2
    x0, y0, x1, y1 = int(cx - r - pad), int(cy - r - pad), int(cx + r + pad) + 1, int(cy + r + pad) + 1
    X0, Y0, X1, Y1 = max(x0, 0), max(y0, 0), min(x1, lay.width), min(y1, lay.height)
    if X1 <= X0 or Y1 <= Y0: return
    w, h = X1 - X0, Y1 - Y0
    tmp = Image.new("RGBA", (w * SS, h * SS), tuple(col[:3]) + (0,))
    box = ((cx - r - X0) * SS, (cy - r - Y0) * SS, (cx + r - X0) * SS, (cy + r - Y0) * SS)
    d = ImageDraw.Draw(tmp)
    if width: d.ellipse(box, outline=col, width=width * SS)
    else: d.ellipse(box, fill=col)
    lay.alpha_composite(tmp.resize((w, h), Image.LANCZOS), (X0, Y0))

SMALL = 60   # кола до цього радіуса відсуваються від підписів і телефонів (_small)
_TEXT = []   # рамки рядків тексту поточного екрана

def _line(d, xy, line, font, fill):
    """Рядок підпису; арабською — від правого краю"""
    x, y = xy
    if font.rtl: x = W - x - font.length(line)
    base = y + font.inter.getmetrics()[0]; _TEXT.append(font.draw(d, x, base, line, fill))
    L.text((W, H), "Заголовок" if fill == T["title"] else "Підзаголовок", fill, lambda d, c: font.draw(d, x, base, line, c))

def _small(bg, kind, wins):
    """Дрібні кола поточного екрана: якщо коло заходить на текст чи телефон, воно зсувається на найближче вільне місце"""
    busy = Image.new("L", (W, H), 0); d = ImageDraw.Draw(busy)
    for b in _TEXT: d.rectangle(b, fill=255)
    for m in wins: busy.paste(255, (0, 0), m.point(lambda v: 255 if v > 8 else 0))
    _TEXT.clear(); lay = Image.new("RGBA", (W, H), (0, 0, 0, 0)); spec = BG[kind]
    items = [(cx, cy, r, T["cc"] + (min(255, int(al * T["amul"])),), w) for cx, cy, r, al, w in spec["rings"] if r <= SMALL]
    items += [(cx, cy, r, c + ((255,) if f else (240,)), 0 if f else 9) for cx, cy, r, c, f in spec["dots"] if r <= SMALL]
    shifts = sorted(((x, y) for x in range(-600, 601, 20) for y in range(-300, 301, 20)), key=lambda v: v[0] ** 2 + v[1] ** 2)
    for cx, cy, r, col, w in items:
        q = r + 22
        for sx, sy in shifts:
            x, y = cx + sx, cy + sy
            if (sx or sy) and not (q <= x <= W - q and q <= y <= H - q): continue
            m = q if sx or sy else r   # схвалене місце лишається, якщо коло не заходить на текст чи телефон; нове — із запасом
            if busy.crop((x - m, y - m, x + m, y + m)).getbbox() is None:
                if sx or sy: print(f"{kind}: коло ({cx}, {cy}) зсунуто на ({sx}, {sy})")
                _aa_ellipse(lay, x, y, r, col, w); d.ellipse((x - q, y - q, x + q, y + q), fill=255); break
    L.put(bg, "Малі кола", lay)

def _pano_layer():
    """Одне суцільне тло на всі екрани поруч (4·W × H): кола, що виходять за край екрана, продовжуються на наступному"""
    key = id(T)
    if key in _pano: return _pano[key]
    lay = Image.new("RGBA", (W * len(PANO), H), (0, 0, 0, 0))
    for i, name in enumerate(PANO):
        spec, ox = BG[name], i * W
        for cx, cy, r, al, w in spec["rings"]:
            if r <= SMALL: continue
            _aa_ellipse(lay, ox + cx, cy, r, T["cc"] + (min(255, int(al * T["amul"])),), w)
        for cx, cy, r, al in spec["fills"]:
            _aa_ellipse(lay, ox + cx, cy, r, T["cc"] + (min(255, int(al * T["amul"])),))
        for cx, cy, r, c, f in spec["dots"]:
            if r <= SMALL: continue
            _aa_ellipse(lay, ox + cx, cy, r, c + ((255,) if f else (240,)), 0 if f else 9)
    _pano[key] = lay
    return lay

def _bg(kind):
    bg = _canvas(); i = PANO.index(kind)
    lay = _pano_layer().crop((i * W, 0, (i + 1) * W, H))
    L.put(bg, "Великі кола", lay); return bg

def _text(bg, title, sub, y0, y1):
    d = ImageDraw.Draw(bg)
    ft, fs = Font(LANG, "ExtraBold", 132), Font(LANG, "Medium", 58)
    tl, sl = ft.wrap(title, W - 200), (fs.wrap(sub, W - 240) if sub else [])
    block = len(tl) * 150 + (10 + 74 * len(sl) if sl else 0) - 18
    y = y0 + (y1 - y0 - block) // 2
    for line in tl: _line(d, (100, y), line, ft, T["title"]); y += 150
    if sl:
        y += 10
        for line in sl: _line(d, (100, y), line, fs, T["sub"]); y += 74

def compose_stack(src, out, title, sub=""):
    """Магазин: основний телефон праворуч, за ним затемнений другий екран магазину зліва (глибина), без поворотів"""
    shot = Image.open(src).convert("RGB"); bg = _bg("stack")
    _text(bg, title, sub, 0, 1060)
    p2 = os.path.join(os.path.dirname(src), "store2.png")   # задній телефон: інші циферблати, якщо такий знімок є
    back = Image.open(p2).convert("RGB") if os.path.exists(p2) else shot
    for win in (_win(back, 740, 70, 1230, dim=T["back_dim"], alpha=T["back_alpha"], mix=T["back_mix"], name="Задній: "), _win(shot, 900, 310, 1050)):
        _WINS.append(win.getchannel("A")); bg.paste(win, (0, 0), win)
    _small(bg, "stack", _WINS[-2:])
    bg.save(out, "PNG", optimize=True)

def compose_fade(src, out, title, sub=""):
    """Полотно: телефон зверху, нижня частина плавно тоне в чорне, підпис унизу"""
    shot = Image.open(src).convert("RGB"); bg = _bg("fade")
    win = _win(shot, 1000, 145, 150)
    a = win.getchannel("A"); fade = Image.linear_gradient("L").resize((W, 700)).transpose(Image.FLIP_TOP_BOTTOM)  # 255 зверху → 0 унизу
    mask = Image.new("L", (W, H), 255); mask.paste(fade, (0, 1450)); mask.paste(0, (0, 2150, W, H))
    if L.on():   # у .psd телефон цілий, а зверху — чорне згасання
        g = Image.new("RGBA", (W, H), T["bot"] + (0,)); g.putalpha(ImageChops.multiply(ImageChops.invert(mask), a.point(lambda v: 255 if v else 0))); L.add("Згасання внизу", g)
    win.putalpha(ImageChops.multiply(a, mask))
    _WINS.append(win.getchannel("A")); bg.paste(win, (0, 0), win)
    _text(bg, title, sub, 2130, 2796)
    _small(bg, "fade", _WINS[-1:])
    bg.save(out, "PNG", optimize=True)

# підписи для всіх мов; порядок: заголовок, підзаголовок, (Головна) таблетка сумісності
CAPTIONS = {
    "en": {"home": ("Install watch faces in one tap", "Right from your iPhone", "For Smart Band 10 & 11"), "store": ("Find your watch face", "Pick one and install it"), "face": ("See it before you install", "Preview, details, one tap"), "editor": ("Design your own face", "Edit it right on your iPhone")},
    "uk": {"home": ("Встановлюйте циферблати одним дотиком", "Прямо з iPhone", "Для Smart Band 10 & 11"), "store": ("Знайдіть свій циферблат", "Оберіть і встановіть"), "face": ("Дивіться перед встановленням", "Перегляд, подробиці, один дотик"), "editor": ("Створіть свій циферблат", "Редагуйте просто на iPhone")},
    "ru": {"home": ("Устанавливайте циферблаты в одно касание", "Прямо с iPhone", "Для Smart Band 10 & 11"), "store": ("Найдите свой циферблат", "Выберите и установите"), "face": ("Смотрите перед установкой", "Просмотр, детали, одно касание"), "editor": ("Создайте свой циферблат", "Редактируйте прямо на iPhone")},
    "ja": {"home": ("文字盤を\nワンタップで\nインストール", "iPhoneから直接", "Smart Band 10 & 11対応"), "store": ("お気に入りの\n文字盤を見つけよう", "選んでインストール"), "face": ("インストール前に\nチェック", "プレビュー、詳細、ワンタップ"), "editor": ("自分だけの\n文字盤を作ろう", "iPhoneで直接編集")},
    "fr": {"home": ("Installez des cadrans en un geste", "Directement depuis l’iPhone", "Pour Smart Band 10 & 11"), "store": ("Trouvez votre cadran", "Choisissez et installez"), "face": ("Regardez avant d’installer", "Aperçu, détails, un geste"), "editor": ("Créez votre propre cadran", "Modifiez-le sur l’iPhone")},
    "de": {"home": ("Zifferblätter mit einem Tipp installieren", "Direkt vom iPhone", "Für Smart Band 10 & 11"), "store": ("Finde dein Zifferblatt", "Auswählen und installieren"), "face": ("Erst ansehen, dann installieren", "Vorschau, Details, ein Tipp"), "editor": ("Gestalte dein Zifferblatt", "Direkt auf dem iPhone bearbeiten")},
    "pl": {"home": ("Instaluj tarcze jednym dotknięciem", "Prosto z iPhone’a", "Do Smart Band 10 & 11"), "store": ("Znajdź swoją tarczę", "Wybierz i zainstaluj"), "face": ("Zobacz przed instalacją", "Podgląd, szczegóły, jedno dotknięcie"), "editor": ("Stwórz własną tarczę", "Edytuj prosto na iPhonie")},
    "zh": {"home": ("一键安装表盘", "直接用 iPhone 操作", "适用于 Smart Band 10 & 11"), "store": ("找到你的表盘", "选择并安装"), "face": ("安装前先预览", "预览、详情、一键安装"), "editor": ("设计你的专属表盘", "直接在 iPhone 上编辑")},
    "es": {"home": ("Instala esferas con un toque", "Directamente desde el iPhone", "Para Smart Band 10 & 11"), "store": ("Encuentra tu esfera", "Elige e instala"), "face": ("Mírala antes de instalarla", "Vista previa, detalles, un toque"), "editor": ("Crea tu propia esfera", "Edítala en el iPhone")},
    "pt": {"home": ("Instale mostradores com um toque", "Direto do iPhone", "Para Smart Band 10 & 11"), "store": ("Encontre seu mostrador", "Escolha e instale"), "face": ("Veja antes de instalar", "Prévia, detalhes, um toque"), "editor": ("Crie seu próprio mostrador", "Edite direto no iPhone")},
    "it": {"home": ("Installa quadranti con un tocco", "Direttamente da iPhone", "Per Smart Band 10 & 11"), "store": ("Trova il tuo quadrante", "Scegli e installa"), "face": ("Guardalo prima di installarlo", "Anteprima, dettagli, un tocco"), "editor": ("Crea il tuo quadrante", "Modificalo su iPhone")},
    "tr": {"home": ("Saat yüzlerini tek dokunuşla yükleyin", "Doğrudan iPhone’dan", "Smart Band 10 & 11 için"), "store": ("Saat yüzünüzü bulun", "Seçin ve yükleyin"), "face": ("Yüklemeden önce görün", "Önizleme, ayrıntılar, tek dokunuş"), "editor": ("Saat yüzünüzü tasarlayın", "Doğrudan iPhone’da düzenleyin")},
    "ko": {"home": ("워치 페이스를\n탭 한 번으로 설치", "iPhone에서 바로", "Smart Band 10 & 11용"), "store": ("내게 맞는\n워치 페이스 찾기", "고르고 설치하세요"), "face": ("설치 전에\n미리 보세요", "미리보기, 상세 정보, 탭 한 번"), "editor": ("나만의\n워치 페이스 만들기", "iPhone에서 바로 편집")},
    "vi": {"home": ("Cài mặt đồng hồ chỉ với một chạm", "Ngay từ iPhone", "Cho Smart Band 10 & 11"), "store": ("Tìm mặt đồng hồ của bạn", "Chọn và cài đặt"), "face": ("Xem trước khi cài", "Hình ảnh, chi tiết, một chạm"), "editor": ("Tạo mặt đồng hồ của bạn", "Chỉnh sửa ngay trên iPhone")},
    "id": {"home": ("Pasang tampilan jam sekali ketuk", "Langsung dari iPhone", "Untuk Smart Band 10 & 11"), "store": ("Temukan tampilan jam Anda", "Pilih dan pasang"), "face": ("Lihat sebelum memasang", "Pratinjau, detail, sekali ketuk"), "editor": ("Buat tampilan jam Anda", "Edit langsung di iPhone")},
    "cs": {"home": ("Instalujte ciferníky jedním klepnutím", "Přímo z iPhonu", "Pro Smart Band 10 & 11"), "store": ("Najděte svůj ciferník", "Vyberte a nainstalujte"), "face": ("Prohlédněte si před instalací", "Náhled, podrobnosti, jedno klepnutí"), "editor": ("Vytvořte si vlastní ciferník", "Upravujte přímo na iPhonu")},
    "ar": {"home": ("ثبّت واجهات الساعة بلمسة واحدة", "مباشرة من iPhone", "لأجهزة Smart Band 10 & 11"), "store": ("اعثر على واجهتك", "اختر وثبّت"), "face": ("شاهدها قبل التثبيت", "معاينة وتفاصيل ولمسة واحدة"), "editor": ("صمّم واجهتك الخاصة", "عدّلها مباشرة على iPhone")},
}

if __name__ == "__main__":
    if "--light" in sys.argv: sys.argv.remove("--light"); set_theme("light")
    if len(sys.argv) > 1 and sys.argv[1] == "--all":   # --all <папка зі знімками: <lang>/store.png …> <вихід>
        psd = sys.argv[sys.argv.index("--psd") + 1] if "--psd" in sys.argv else None   # --psd <тека>: ще й вихідні файли з шарами
        if psd: i = sys.argv.index("--psd"); del sys.argv[i:i + 2]
        only = sys.argv[4:]   # лише ці мови
        for lang, caps in CAPTIONS.items():
            if only and lang not in only: continue
            LANG = lang
            if not os.path.isdir(os.path.join(sys.argv[2], lang)): continue   # цієї мови ще не знято
            os.makedirs(os.path.join(sys.argv[3], lang), exist_ok=True)
            for i, k in enumerate(("home", "store", "face", "editor"), 1):
                out = os.path.join(sys.argv[3], lang, f"{i}_{k}.png")
                if psd: L.start()
                compose(k, os.path.join(sys.argv[2], lang, k + ".png"), out, *caps[k])
                if psd:
                    os.makedirs(os.path.join(psd, lang), exist_ok=True)
                    print(lang, k, "відмінність .psd від PNG:", L.save(os.path.join(psd, lang, f"{i}_{k}.psd"), Image.open(out)))
    elif len(sys.argv) > 4 and sys.argv[1] in LAYOUT:
        compose(sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5] if len(sys.argv) > 5 else "", sys.argv[6] if len(sys.argv) > 6 else "")
    else: sys.exit(__doc__)
