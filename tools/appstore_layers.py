"""Шари для вихідних файлів (.psd) знімків і банерів App Store. Генератори кладуть усе на картинку через put()/text();
якщо запис увімкнено (start), ті самі шари зберігаються окремо, і save() пише їх у .psd: у ньому рівно те, що в PNG."""
import numpy as np
from PIL import Image, ImageDraw
_rec = None

def start(): global _rec; _rec = []
def on(): return _rec is not None
def add(name, img, x=0, y=0):
    if _rec is not None:
        b = img.getchannel("A").getbbox()
        if b: _rec.append([name, img.crop(b), x + b[0], y + b[1]])

def frame(mask, col):
    """Рамка телефона одним шаром; край такий самий, як у PNG (колір на краю згасає разом із прозорістю)"""
    f = Image.merge("RGB", [mask.point(lambda v, c=c: round(v * c / 255)) for c in col]).convert("RGBA"); f.putalpha(mask); return f

def put(bg, name, img, x=0, y=0):
    bg.paste(img, (x, y), img); add(name, img, x, y)

def text(size, name, fill, draw):
    """draw(d, колір) малює текст; у шар іде суцільний колір із прозорістю за формою літер. Рядки з однаковою назвою — один шар"""
    if _rec is None: return
    m = Image.new("L", size, 0); draw(ImageDraw.Draw(m), 255)
    im = Image.new("RGBA", size, tuple(fill) + (0,)); im.putalpha(m)
    for r in _rec:
        if r[0] == name:
            full = Image.new("RGBA", size, tuple(fill) + (0,)); full.paste(r[1], (r[2], r[3])); full.alpha_composite(im); im = full; _rec.remove(r); break
    add(name, im)

def save(path, final, back=(0, 0, 0)):
    """Пише .psd і повертає найбільшу відмінність складених шарів від готової картинки final (0–255)"""
    global _rec
    from psd_tools import PSDImage
    from psd_tools.constants import Compression
    from psd_tools.psd.image_data import ImageData
    layers, _rec = _rec, None; W, H = final.size
    comp = Image.new("RGBA", (W, H), back + (255,)); psd = PSDImage.new("RGB", (W, H))
    psd.create_pixel_layer(comp.copy(), name="Тло")
    for name, im, x, y in layers: comp.alpha_composite(im, (max(x, 0), max(y, 0)), (max(-x, 0), max(-y, 0))); psd.create_pixel_layer(im, name=name, left=x, top=y)
    flat = ImageData(compression=Compression.RLE); flat.set_data([c.tobytes() for c in final.convert("RGB").split()], psd._record.header)   # загальний вигляд — стиснений
    psd._record.image_data = flat; psd.save(path)
    return int(np.abs(np.asarray(comp.convert("RGB")).astype(int) - np.asarray(final.convert("RGB")).astype(int)).max())
