#!/usr/bin/env python3
"""Макети інших значків застосунку (Icon Composer, справжнє скло Apple). У застосунок не входить.

  concepts.py <куди>    шість ідей, кожна для світлої (L) і темної (D) теми. Спільна форма: екран браслета"""
import json, math, os, shutil, sys
rgb = lambda h: 'srgb:' + ','.join('%.5f' % (int(h[i:i + 2], 16) / 255) for i in (0, 2, 4)) + ',1.00000'
def fill(c):
    if isinstance(c, str): return {'solid': rgb(c)}
    return {'linear-gradient': [rgb(c[0]), rgb(c[1])], 'orientation': {'start': {'x': .5, 'y': 0}, 'stop': {'x': .5, 'y': 1}}}
n = lambda *v: ' '.join('%.2f' % x for x in v)
def rr(x, y, w, h, tl, tr=None, br=None, bl=None):          # прямокутник із різними заокругленнями
    tr = tl if tr is None else tr; br = tl if br is None else br; bl = tl if bl is None else bl
    a = lambda r, X, Y, s=1: 'A%s 0 0 %d %s' % (n(r, r), s, n(X, Y))
    return 'M%sH%.2f%sV%.2f%sH%.2f%sV%.2f%sZ' % (n(x + tl, y), x + w - tr, a(tr, x + w, y + tr), y + h - br, a(br, x + w - br, y + h), x + bl, a(bl, x, y + h - bl), y + tl, a(tl, x + tl, y))
pill = lambda cx, cy, w, h: rr(cx - w / 2, cy - h / 2, w, h, w / 2)
circ = lambda cx, cy, r: 'M%sA%s 0 1 1 %sA%s 0 1 1 %sZ' % (n(cx - r, cy), n(r, r), n(cx + r, cy), n(r, r), n(cx - r, cy))
def stroke(pts, w):                                          # лінія завтовшки w із круглими кінцями
    L, R = [], []
    for i, (x, y) in enumerate(pts):
        a, b = pts[max(i - 1, 0)], pts[min(i + 1, len(pts) - 1)]; d = math.hypot(b[0] - a[0], b[1] - a[1]); nx, ny = -(b[1] - a[1]) / d, (b[0] - a[0]) / d
        L.append((x + nx * w / 2, y + ny * w / 2)); R.append((x - nx * w / 2, y - ny * w / 2))
    p = 'M' + n(*L[0]) + ''.join('L' + n(*q) for q in L[1:]) + 'A%s 0 0 0 %s' % (n(w / 2, w / 2), n(*R[-1]))
    return p + ''.join('L' + n(*q) for q in R[-2::-1]) + 'A%s 0 0 0 %s' % (n(w / 2, w / 2), n(*L[0])) + 'Z'
def track(w, h, part, N=600):                                # частина контуру екрана браслета від верху за годинниковою стрілкою
    r = w / 2; s = h - w; P = 2 * math.pi * r + 2 * s; o = []
    for i in range(N + 1):
        t = P * part * i / N; q = math.pi * r / 2
        if t < q: a = t / r; o.append((512 + r * math.sin(a), 512 - s / 2 - r * math.cos(a)))
        elif t < q + s: o.append((512 + r, 512 - s / 2 + t - q))
        elif t < 3 * q + s: a = (t - q - s) / r; o.append((512 + r * math.cos(a), 512 + s / 2 + r * math.sin(a)))
        elif t < 3 * q + 2 * s: o.append((512 - r, 512 + s / 2 - (t - 3 * q - s)))
        else: a = (t - 3 * q - 2 * s) / r; o.append((512 - r * math.cos(a), 512 - s / 2 - r * math.sin(a)))
    return o
G = lambda *layers, spec=True, shadow=.4: (layers, spec, shadow)         # група: шари (шлях, колір, непрозорість[, поворот]), блік, тінь
def fan(l, r, c, t): return [G((circ(512, 412, 42), t, 1), (circ(512, 548, 42), t, 1), spec='inside', shadow=0), G((pill(512, 480, 262, 640), c, .9)), G((pill(512, 480, 262, 640), l, .86, -27), (pill(512, 480, 262, 640), r, .86, 27))]
smile = [(512 + 118 * math.sin(a / 100), 520 + 118 * math.cos(a / 100)) for a in range(-105, 106, 3)]
def face(b, e): return [G((pill(425, 420, 66, 150), e, 1), (pill(599, 420, 66, 150), e, 1), (stroke(smile, 50), e, 1), spec='inside', shadow=0), G((pill(512, 512, 440, 800), b, .94))]
def blocks(a, b, c, d):
    r = 40; return [G((rr(292, 112, 206, 470, 166, r, r, r), a, .92), (rr(526, 112, 206, 262, r, 166, r, r), b, .92), (rr(526, 402, 206, 180, r), c, .92), (rr(292, 610, 440, 302, r, r, 220, 220), d, .92))]
def letter(s, u, l):
    D = lambda x1, y, h, w: rr(262, y, x1 - 262, h, w / 2, h / 2, h / 2, w / 2) + rr(262 + w, y + w, x1 - 262 - 2 * w, h - 2 * w, 30, (h - 2 * w) / 2, (h - 2 * w) / 2, 30)
    return [G((rr(262, 132, 150, 760, 75), s, .86)), G((D(712, 132, 404, 126), u, .86)), G((D(768, 488, 404, 126), l, .86))]
def view(sky, sun, back, front):
    hill = lambda a, c1, c2, b: 'M282 %d C%s %sV682A230 230 0 0 1 282 682Z' % (a, n(*c1) + ' ' + n(*c2), n(742, b))
    return [G((hill(700, (400, 600), (560, 860), 690), front, .95)), G((hill(560, (400, 700), (560, 440), 540), back, .92)), G((circ(585, 345, 92), sun, 1)), G((pill(512, 512, 460, 800), sky, .95))]
def arcs(o, i, tr): return [G((stroke(track(214, 504, .56), 94), i, .95), (stroke(track(428, 718, .78), 94), o, .95)), G((stroke(track(214, 504, .9995), 94), tr, .16), (stroke(track(428, 718, .9995), 94), tr, .16), spec=False, shadow=0)]
W, B = ('FFFFFF', 'ECEDF1'), ('26262A', '0E0E10')
ICONS = {
    'fan': ((W, fan(('6FB0B8', '3C7F8A'), ('EDB95A', 'CF8E2E'), ('3A3A3F', '1B1B1E'), 'FFFFFF')), (B, fan(('6FB6BF', '3F8893'), ('F0BE62', 'CF9234'), ('FFFFFF', 'DCDCE1'), '1B1B1E'))),
    'face': ((('F9D672', 'E9AF3A'), face(('3A3A3F', '1B1B1E'), 'FFFFFF')), (B, face(('F9D672', 'E3A835'), '1F1A10'))),
    'blocks': ((W, blocks(('6C8FD8', '4668B4'), ('F2C263', 'DB9B38'), ('E58A72', 'C9614A'), ('62AE98', '3B8571'))), (B, blocks(('86A6EA', '5678C6'), ('F5CB74', 'DDA244'), ('EE9A83', 'CF6C55'), ('72C0A9', '439480')))),
    'letter': ((W, letter(('4A6FD0', '3555B0'), ('7FA0EC', '5C80D8'), ('5F86E2', '3F62C2'))), (B, letter(('D5DFFC', 'AFC0F4'), ('8FACF2', '6A8AE0'), ('7898EA', '4F70CC')))),
    'view': ((W, view(('8FC4EA', 'D6EAF4'), ('FAD06A', 'F0AE3C'), ('8CBF8F', '6BA377'), ('4C8F6B', '2F6B50'))), (B, view(('3B4A8C', '8E86C2'), ('FBF3DC', 'E6D9B4'), ('5563A8', '3F4B8A'), ('1E2750', '121834')))),
    'arcs': ((W, arcs(('EDB95A', 'CF8E2E'), ('6FB0B8', '3C7F8A'), '3A3A3F')), (B, arcs(('F3C46C', 'D2963A'), ('78C0CA', '45909B'), 'FFFFFF')))}
def build(out, ICONS):
    for name, themes in ICONS.items():
        for th, (bg, groups) in zip('LD', themes):
            d = os.path.join(out, '%s-%s.icon' % (name, th)); os.makedirs(d + '/Assets'); gs = []
            for gi, (layers, spec, shadow) in enumerate(groups):
                ls = []
                for li, (p, c, op, *rot) in enumerate(layers):
                    if p.endswith('.png'):       # готова картинка тла
                        shutil.copy(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'layers', p), d + '/Assets'); ls.append({'name': 'bg', 'image-name': p, 'glass': False}); continue
                    f = 'g%d-%d.svg' % (gi, li); t = ' transform="%s"' % (rot[0] if isinstance(rot[0], str) else 'rotate(%s 512 880)' % rot[0]) if rot else ''
                    open(d + '/Assets/' + f, 'w').write('<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="1024" viewBox="0 0 1024 1024"><path fill-rule="evenodd" fill="#fff"%s d="%s"/></svg>\n' % (t, p))
                    ls.append({'name': f[:-4], 'image-name': f, 'fill': fill(c), 'glass': True, 'opacity': op})
                gs.append({'name': 'g%d' % gi, 'layers': ls, 'specular': spec, 'shadow': {'kind': 'neutral' if shadow else 'none', 'opacity': shadow}, 'translucency': {'enabled': False, 'value': 0}})
            json.dump({'fill': fill(bg), 'groups': gs, 'supported-platforms': {'squares': 'shared'}}, open(d + '/icon.json', 'w'), indent=2)
if __name__ == '__main__': build(sys.argv[1], ICONS)
