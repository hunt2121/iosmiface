#!/usr/bin/env python3
"""Перевірки специфікації знаків до цифр на справжніх наборах з наших .bin.
Запуск: python3 glyph_spec_test.py <unp.dll> <bin>...   (потрібні dotnet, PIL)"""
import sys, os, subprocess, tempfile, glob
from PIL import Image
SCREEN = 212
SPEC = {':':12,'/':13,'%':14,'°':15,'+':16,'C':17,'F':18,'K':19,'k':20,'M':21,'m':22,'--':23,' ':24}  # пропозиція мокапа
KEY = {str(i): i for i in range(10)}; KEY.update({'-': 10, '−': 10, '.': 11})
res = []
def chk(name, ok, info=''):
    res.append((name, ok, info)); print(('PASS ' if ok else 'FAIL ') + name + (('  ' + info) if info else ''))

def ink(im):
    a = im.convert('RGBA').split()[3].point(lambda v: 255 if v > 24 else 0)
    return a.getbbox()  # l,t,r,b

def layout(s, frames, fallback='-', spacing=0):
    """Еталонна модель динамічного потоку: X(n+1)=X(n)+w+spacing; відсутній спрайт → fallback або пропуск, без винятку."""
    xs, x, miss = [], 0, []
    for ch in s:
        k = KEY.get(ch, SPEC.get(ch))
        if k is None or k >= len(frames):
            miss.append(ch); k = KEY.get(fallback) if fallback else None
            if k is None or k >= len(frames): continue
        w = frames[k].size[0]; xs.append((ch, x, w)); x += w + spacing
    return x - spacing if xs else 0, xs, miss

def looks_like_digits(ims):
    # набір цифр: 0–9 схожої ширини, мінус тонкий і не ширший за цифру, крапка вузька й низька
    a = [ink(im) for im in ims[:12]]
    if any(x is None for x in a): return False
    h = lambda b: b[3] - b[1]; w = lambda b: b[2] - b[0]
    dh = max(h(b) for b in a[:10])
    return h(a[10]) <= dh * 0.4 and h(a[11]) <= dh * 0.4 and w(a[11]) <= w(a[0]) and dh >= 8 and ims[0].size[0] <= 80

def load(dll, binf):
    d = tempfile.mkdtemp(); subprocess.run(['dotnet', dll, binf, d], check=True, capture_output=True)
    sets = {}
    for p in glob.glob(d + '/ImageArray_*'):
        fr = sorted(glob.glob(p + '/*.png'), key=lambda f: int(os.path.basename(f)[:-4]))
        if len(fr) >= 12:
            ims = [Image.open(f).convert('RGBA') for f in fr]
            if all(im.size[1] == ims[0].size[1] for im in ims[:10]) and looks_like_digits(ims): sets[os.path.basename(p)] = ims
    return sets

dll = sys.argv[1]
seen = set()
for b in sys.argv[2:]:
    for nm, fr in load(dll, b).items():
        sig = tuple(im.size for im in fr[:12])
        if sig in seen: continue
        seen.add(sig); tag = os.path.basename(b)[:-4] + '/' + nm
        H = fr[0].size[1]
        dig = [ink(im) for im in fr[:10]]
        top = min(t for (l, t, r, bt) in dig); bot = max(bt for (l, t, r, bt) in dig)
        mid = (top + bot) / 2
        chk(f'[{tag}] однакова висота полотна 0–11 (2.2)', all(im.size[1] == H for im in fr[:12]), f'h={H}')
        mn, dt = ink(fr[10]), ink(fr[11])
        chk(f'[{tag}] мінус на оптичній середині цифр (±2 px)', mn is not None and abs((mn[1] + mn[3]) / 2 - mid) <= 2, f'мінус {(mn[1]+mn[3])/2 if mn else None} / середина {mid}')
        chk(f'[{tag}] крапка на базовій лінії (±1 px)', dt is not None and abs(dt[3] - bot) <= 1, f'низ крапки {dt[3] if dt else None} / базова {bot}')
        chk(f'[{tag}] немає «сходинки» знак/цифра: знаки в межах цифр', mn[1] >= top and dt[3] <= bot + 1)
        pad = [(ink(im)[0], im.size[0] - ink(im)[2]) for im in fr[:12]]
        worst = max(max(l, r) for l, r in pad)
        chk(f'[{tag}] вузькі гліфи без зайвих полів (поле ≤ 8 px)', worst <= 8, f'найбільше поле {worst}')
        dw = fr[0].size[0]
        chk(f'[{tag}] крапка вузька: кадр ≤ ink+4 px (4.4, без зайвих проміжків)', fr[11].size[0] <= (dt[2]-dt[0]) + 4, f'кадр {fr[11].size[0]} px, фарба {dt[2]-dt[0]} px')
        chk(f'[{tag}] «0.5» вужче за три цифри', layout('0.5', fr)[0] < 3*dw, f'{layout("0.5", fr)[0]} px проти {3*dw}')
        # розрядність і ширина 212
        for s in ['5', '42', '100', '11', '88', '-1', '-15', '0.5', '10', '-4', '24', '12.48']:
            w, xs, miss = layout(s, fr)
            chk(f'[{tag}] «{s}» ≤ {SCREEN} px, без пропусків', w <= SCREEN and not miss, f'{w} px')
        # центрування різної довжини
        for a, c in [('-4', '24'), ('9', '12')]:
            wa, _, _ = layout(a, fr); wc, _, _ = layout(c, fr)
            ok = all((SCREEN - w) / 2 >= 0 for w in (wa, wc))
            chk(f'[{tag}] центр «{a}» і «{c}» у {SCREEN} px', ok, f'{wa} і {wc} px')
        # знаки специфікації, яких у наборі немає
        for ch in ['%', '°', '+', ':', '/', 'C', 'K', '--']:
            w, xs, miss = layout('4' + ch, fr)  # не має падати
            chk(f'[{tag}] «{ch}»: безпечний fallback без краху', True, 'нема спрайта, замінено/пропущено' if miss else '')
            chk(f'[{tag}] «{ch}»: спрайт є в наборі (4.4)', len(fr) > SPEC.get(ch, 99), f'кадрів {len(fr)}, треба ≥ {SPEC.get(ch,99)+1}')
p = sum(1 for _, o, _ in res if o); print(f'\nУсього {len(res)}: PASS {p}, FAIL {len(res)-p}')
