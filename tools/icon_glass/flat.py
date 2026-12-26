# Затверджені картинки final/*.png → звичайний значок застосунку 1024×1024 (світлий і темний), без перемальовування в Xcode.
# Кути й край заливаються тлом: форму й блиск по краю додає сама iOS. python3 flat.py <куди.xcassets>
import json, os, sys
import numpy as np
from PIL import Image, ImageFilter

out = sys.argv[1]
os.makedirs(out, exist_ok=True)
info = {"author": "xcode", "version": 1}
json.dump({"info": info}, open(f"{out}/Contents.json", "w"))
for src, name in (("BandFace", "AppIcon"), ("Studio", "Studio")):
    d = f"{out}/{name}.appiconset"
    os.makedirs(d, exist_ok=True)
    images = []
    for theme in ("light", "dark"):
        im = Image.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), f"final/{src}-{theme}.png")).convert("RGBA")
        a = np.asarray(im).astype(float)
        n = len(a)
        # тло — прямий вертикальний перехід; рівняння за чистою смугою ліворуч
        y = np.arange(n // 4, n * 3 // 4)
        strip = a[y][:, 60:120, :3].mean(1)
        bg = np.stack([np.polyval(np.polyfit(y, strip[:, k], 1), np.arange(n)) for k in range(3)], 1)[:, None].repeat(n, 1)
        mask = im.getchannel("A").resize((512, 512)).point(lambda v: 255 if v > 250 else 0)
        mask = Image.fromarray(np.pad(np.asarray(mask), 8)).filter(ImageFilter.MinFilter(33)).filter(ImageFilter.GaussianBlur(3)).crop((8, 8, 520, 520))
        m = np.asarray(mask.resize((n, n), Image.BICUBIC)).astype(float)[..., None] / 255
        res = Image.fromarray(np.clip(a[..., :3] * m + bg * (1 - m) + .5, 0, 255).astype("uint8")).resize((1024, 1024), Image.LANCZOS)
        res.save(f"{d}/{theme}.png")
        e = {"filename": f"{theme}.png", "idiom": "universal", "platform": "ios", "size": "1024x1024"}
        if theme == "dark":
            e["appearances"] = [{"appearance": "luminosity", "value": "dark"}]
        images.append(e)
    json.dump({"images": images, "info": info}, open(f"{d}/Contents.json", "w"), indent=1)
