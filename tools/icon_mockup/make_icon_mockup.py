#!/usr/bin/env python3
"""Макет іконки BandFace: стандартна іконка в центрі, два циферблати по боках шарами без чорного фону.

Запуск (з кореня репозиторію):
    python3 tools/icon_mockup/make_icon_mockup.py [--left inputs/sun_std_tile.png] [--right inputs/band01-main.png]

Лише макет: у Sources/Assets.xcassets нічого не змінюється, результат пишеться в tools/icon_mockup/.
"""
import argparse, os
import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
ICONS = os.path.join(ROOT, "Sources/Assets.xcassets/AppIcon.appiconset")

# Параметри (піксели на полотні 1024×1024; координати поточної іконки)
CAPSULE = (329, 103, 695, 921)   # зовнішня капсула браслета (центр лишається як є)
SIDE_W, SIDE_H, SIDE_Y = 310, 768, 128  # розмір бічного екрана = екран у капсулі
LEFT_X, RIGHT_X = 14, 700        # бічні шари: відступ 14 від країв, без перекриття капсули


def rounded_mask(size, box, radius, ss=4):
    m = Image.new("L", (size[0] * ss, size[1] * ss), 0)
    ImageDraw.Draw(m).rounded_rectangle([v * ss for v in box], radius=radius * ss, fill=255)
    return m.resize(size, Image.LANCZOS)


def key_black(img):
    """Чорне → прозоре: альфа = max(R,G,B), колір без домноження."""
    a = np.asarray(img.convert("RGB")).astype(np.float32)
    al = np.maximum(a.max(axis=2), 1)
    col = np.clip(a * 255 / al[..., None], 0, 255)
    return Image.fromarray(np.dstack([col, al]).astype(np.uint8), "RGBA")


def build(icon_name, out_name, left, right):
    base = Image.open(os.path.join(ICONS, icon_name)).convert("RGB")
    out = base.copy().convert("RGBA")
    for path, x in ((left, LEFT_X), (right, RIGHT_X)):
        face = Image.open(path).convert("RGB").resize((SIDE_W, SIDE_H), Image.LANCZOS)
        out.alpha_composite(key_black(face), (x, SIDE_Y))
    out = out.convert("RGB")
    out.paste(base, (0, 0), rounded_mask((1024, 1024), CAPSULE, (CAPSULE[2] - CAPSULE[0]) / 2))
    out.save(os.path.join(HERE, out_name))


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--left", default=os.path.join(HERE, "inputs/sun_std_tile.png"))
    p.add_argument("--right", default=os.path.join(HERE, "inputs/band01-main.png"))
    a = p.parse_args()
    build("icon-light.png", "six_light.png", a.left, a.right)
    build("icon-dark.png", "six_dark.png", a.left, a.right)
    print("ok")
