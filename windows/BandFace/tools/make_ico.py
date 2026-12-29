# SPDX-License-Identifier: LicenseRef-BandFace
# Значки Windows: квадратні, без заокруглення, з рендера tools/icon_glass/combos.py (гілка main, макети win-L і win-D, 2048 px).
# app.ico — темний: файл програми й темна тема Windows; app-light.ico — світлий: вікно й панель завдань у світлій темі.
# Запуск: python tools/make_ico.py <win-L.png> <win-D.png>  → Assets/ (16…256 px). Попередній значок: tools/icon-old/app.ico
import sys, os
from PIL import Image

sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
for src, name in ((sys.argv[1], "app-light.ico"), (sys.argv[2], "app.ico")):
    im = Image.open(src).convert("RGBA")
    e = round(im.width * 0.1) + 3  # квадрат тла займає 80 % рендера
    im = im.crop((e, e, im.width - e, im.height - e)).convert("RGBA")
    im.info.clear()  # кадри лише RGBA без кольорового профілю: із RGB чи профілем Windows не відкриває значок і вікно не запускається (1.0.283)
    out = os.path.join(os.path.dirname(__file__), "..", "Assets", name)
    frames = [im.resize((s, s), Image.LANCZOS) for s in sizes]
    frames[-1].save(out, sizes=[(s, s) for s in sizes], append_images=frames[:-1])
    print("written", out)
