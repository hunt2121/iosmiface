#!/usr/bin/env python3
"""Макети: графітовий браслет + «Колекція» + «День і ніч». У застосунок не входить.  combos.py <куди>"""
import math, os, re, sys
from concepts import G, W, B, build, circ, n, pill, rr
L = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'layers')
path = lambda f: re.search(r' d="([^"]+)"', open(os.path.join(L, f)).read()).group(1)
TIME, STRAP, LENS = path('time.svg'), path('strap.svg'), path('lens.svg')
DAY = (('8FC4EA', 'D6EAF4'), ('FAD06A', 'F0AE3C'), ('9CCB9F', '7DB389'), ('5C9F7A', '3B7D5E'))
NIGHT = (('46569C', '9A90CC'), ('FBF3DC', 'E6D9B4'), ('5B69B0', '46529A'), ('2A3568', '1B2450'))
def view(cx, cy, w, h, pal, side, k1, k2, sun, *rot):                 # екран із пейзажем; side: з якого боку сонце, k1, k2: висота пагорбів
    r = w / 2; x0, x1, yb = cx - r, cx + r, cy + h / 2 - r
    def hill(k, a, b): y = cy + h * k; return 'M%sC%sV%.2fA%s 0 0 1 %sZ' % (n(x0, y + a), n(x0 + w * .3, y + a + h * .1, x0 + w * .6, y - h * .1, x1, y + b), yb, n(r, r), n(x0, yb))
    return [(hill(k2, 0, 0), pal[3], .95, *rot), (hill(k1, 0, -h * .02), pal[2], .92, *rot), (circ(cx + side * w * sun[0], cy - h * sun[1], w * sun[2]), pal[1], 1, *rot), (pill(cx, cy, w, h), pal[0], .95, *rot)]
STRAPS = ['M' + q for q in STRAP.split('M')[1:]]                       # верхній і нижній ремінець окремо
def band(s, dy, th, body=None, op=.77, straps=None):                              # графітовий браслет: цифри, ділянка перетину, корпус, ремінець
    t = 'translate(512 %s) scale(%s) translate(-512 -512)' % (512 + dy, s); dark = th == 'D'
    c = (('FFFFFF', 'E4E4E8'), ('C4C4CA', '96969D'), '141416') if dark else (('2A2A2D', '121214'), ('A9A9B0', '85858C'), 'FFFFFF')
    return [G((TIME, body[1] if body else c[2], .97, t), spec='inside', shadow=0), G((LENS, 'FFFFFF' if dark else '000000', .22 if dark else .2, t), spec=False, shadow=0),
            G(*(body[0] if body else [(rr(300.4, 180.8, 423.2, 662.4, 211.6), c[0], op, t)]), shadow=.5), G(*[(q, k, .9, t) for q, k in zip(STRAPS, straps)] if straps else [(STRAP, c[1], op if not body else .77, t)], shadow=.3)]
def fan(w, h, cy, a, py, k=(.06, .2), sun=(.12, .27, .17)):
    q = lambda s: 'rotate(%s 512 %s)' % (s * a, py)
    return G(*view(512, cy, w, h, DAY, -1, *k, sun, q(-1)), *view(512, cy, w, h, NIGHT, 1, *k, sun, q(1)), shadow=.4)
def bare(th):                                                        # три екрани без ремінця
    d = th == 'D'; t = 'translate(512 480) scale(.74) translate(-512 -512)'
    return [G((TIME, '141416' if d else 'FFFFFF', .97, t), spec='inside', shadow=0), G((pill(512, 480, 280, 640), ('FFFFFF', 'DCDCE1') if d else ('3A3A3F', '1B1B1E'), .92), shadow=.5), fan(262, 620, 490, 27, 880)]
bg = lambda th: G(('bg-dark.png' if th == 'D' else 'bg-light.png', None, 1), spec=False, shadow=0)
def scene(th):                                                       # пейзаж на екрані самого браслета
    v = view(512, 512, 423.2, 662.4, NIGHT if th == 'D' else DAY, 1, .07, .175, (.355, .29, .1))
    return band(1, 0, th, (v, 'FFFFFF' if th == 'D' else '1B1B1E'))
two = lambda f: tuple(({'L': W, 'D': B}[th], f(th)) for th in 'LD')
def full(th):                                                        # пейзаж на весь значок
    pal = NIGHT if th == 'D' else DAY
    hill = lambda y, a, b: 'M-20 %dC%s %s %sV1044H-20Z' % (y, n(300, y + a), n(600, y - a), n(1044, y + b))
    return pal[0], [G((hill(800, 90, -30), pal[3], .97), (hill(640, 110, -60), pal[2], .95), (circ(845, 235, 92), pal[1], 1), shadow=.25)]
CAP = (423.2, 662.4)                                                 # капсула браслета: екрани позаду точно такі самі
A, PIVOT, DX = 25, 905, 196                                          # віяло: кут і точка повороту; рівно: зсув убік
move = lambda even: (lambda s: 'translate(%s 0)' % (s * DX) if even else 'translate(0 %.2f) rotate(%s 512 %s)' % (-(PIVOT - 512) * (1 - math.cos(math.radians(A))), s * A, PIVOT))   # підняті: центр на рівні центра браслета
def strips(th, even=False):                                                      # кольорові екрани з «Колекції»
    d = th == 'D'; q = move(even)
    return G((pill(512, 512, *CAP), ('6FB6BF', '3F8893') if d else ('6FB0B8', '3C7F8A'), .88, q(-1)), (pill(512, 512, *CAP), ('F0BE62', 'CF9234') if d else ('EDB95A', 'CF8E2E'), .88, q(1)), shadow=.4)
def back(even=False, k_=1):                                          # k_: розмір бічних капсул відносно корпуса
    cap = tuple(v * k_ for v in CAP)
    q = move(even); k, sun = ((.06, .16), (.34, .2, .115)) if even else ((.04, .15), (.22, .2, .115))
    return G(*view(512, 512, *cap, DAY, -1, *k, sun, q(-1)), *view(512, 512, *cap, NIGHT, 1, *k, sun, q(1)), shadow=.4)
TEAL = {'L': ('6FB0B8', '3C7F8A'), 'D': ('6FB6BF', '3F8893')}; AMBER = {'L': ('EDB95A', 'CF8E2E'), 'D': ('F0BE62', 'CF9234')}   # кольори віяла «Кольори»
K, EDGE = .95, 415                                                   # бічні капсули 95 % корпуса; зовнішній край на однаковій відстані за будь-якого нахилу
def side(pal, sg, a, k=K):                                           # одна бічна капсула; sg: -1 ліворуч, 1 праворуч; a > 0: верх назовні, a < 0: верх до браслета
    w, h = CAP[0] * k, CAP[1] * k; r, t = w / 2, math.radians(a); half = h / 2 - r; dx = EDGE - r - half * abs(math.sin(t)); v = -h * .2
    inside = lambda x, y: math.hypot(x - max(-half, min(half, x * math.sin(t) - y * math.cos(t))) * math.sin(t), y + max(-half, min(half, x * math.sin(t) - y * math.cos(t))) * math.cos(t)) <= r
    out = max(x for x in range(0, 420) if inside(x - dx, v)); sx = (CAP[0] / 2 + out) / 2 - dx                       # сонце посередині видимої смуги
    lx, ly = sx * math.cos(t) + v * math.sin(t), -sx * math.sin(t) + v * math.cos(t)
    return view(512, 512, w, h, pal, sg, .04, .15, (lx / w, -ly / h, .115 if a >= 0 else .085), 'translate(%.2f 0) rotate(%s 512 512)' % (sg * dx, sg * a))
sides = lambda l, r: G(*side(DAY, -1, l), *side(NIGHT, 1, r), shadow=.4)
one = lambda *c: {'L': c[:2], 'D': c[2:] or c[:2]}
SKY, INDIGO, GREEN = one('8CBFE8', '5C93C9', '9CCBF0', '6A9FD4'), one('6473B8', '3C4A8E', '7C8BD0', '5160A8'), one('8FC398', '4F9270', '9CCFA4', '5AA07C')
LILAC, CORAL, SAND, GREY = one('B3A6DC', '8375B8', 'BFB3E6', '9082C6'), one('EE9C86', 'CB6A54', 'F2A691', 'D47561'), one('E9DDBB', 'C9B88A', 'F3E9CC', 'D2C297'), one('A9A9B0', '85858C', 'C4C4CA', '96969D')
icon = lambda a, b, l, r: two(lambda th: band(1, 0, th, op=.9, straps=(a[th], b[th])) + [sides(l, r)])
TILT = ((25, 25), (25, 0), (0, 25), (0, 0), (12, 12), (35, 35), (25, -25), (-25, -25))
COLOR = ((AMBER, AMBER), (TEAL, TEAL), (AMBER, TEAL), (TEAL, AMBER), (SKY, INDIGO), (AMBER, INDIGO), (INDIGO, INDIGO), (GREEN, GREEN), (LILAC, LILAC), (CORAL, CORAL), (SAND, SAND), (GREY, GREY))
PAIR = ((CORAL, INDIGO), (INDIGO, AMBER), (AMBER, CORAL), (CORAL, AMBER), (CORAL, TEAL), (SAND, INDIGO), (AMBER, GREEN), (AMBER, LILAC), (LILAC, AMBER), (CORAL, LILAC), (SKY, GREEN), (INDIGO, SKY))
# --- інші картки збоку. Малюнок у координатах капсули: (0, 0) центр, x > 0 назовні, y > 0 вниз; усе обрізається по капсулі.
RW, RH = CAP[0] * K / 2, CAP[1] * K / 2; TA = math.radians(25); MX = EDGE - RW - (RH - RW) * math.sin(TA)
P = lambda gx, gy: ((gx - MX) * math.cos(TA) + gy * math.sin(TA), -(gx - MX) * math.sin(TA) + gy * math.cos(TA))      # точка значка (від центра) -> точка капсули
arc_ = lambda x, y, r, a, b, k=60: [(x + r * math.cos(math.radians(a + (b - a) * i / k)), y + r * math.sin(math.radians(a + (b - a) * i / k))) for i in range(k + 1)]
disc = lambda x, y, r: arc_(x, y, r, 0, 360, 90)[:-1]
HULL = arc_(0, -(RH - RW), RW, 180, 360, 90) + arc_(0, RH - RW, RW, 0, 180, 90)
def clip(pts, hull=HULL):                                            # обрізання многокутника опуклою капсулою
    for (ax, ay), (bx, by) in zip(hull, hull[1:] + hull[:1]):
        if abs(ax - bx) + abs(ay - by) < 1e-6: continue
        f = lambda q: (bx - ax) * (q[1] - ay) - (by - ay) * (q[0] - ax); out = []
        for q, w in zip(pts, pts[1:] + pts[:1]):
            u, v = f(q), f(w)
            if u >= 0: out.append(q)
            if (u >= 0) != (v >= 0): t = u / (u - v); out.append((q[0] + (w[0] - q[0]) * t, q[1] + (w[1] - q[1]) * t))
        pts = out
    return pts
ground = lambda f: [(x, f(x)) for x in range(-260, 261, 4)] + [(260, 400), (-260, 400)]
wave = lambda y, a, l, ph: ground(lambda x: y + a * math.sin(2 * math.pi * x / l + ph))
def card(sg, sky, *shapes):                                          # shapes: від верхнього шару до нижнього (точки, колір, щільність)
    tr = 'translate(%.2f 0) rotate(%s 512 512)' % (sg * MX, sg * 25)
    d = lambda pts: 'M' + 'L'.join('%.2f %.2f' % (512 + sg * x, 512 + y) for x, y in pts) + 'Z'
    return [(''.join(d(clip(q)) for q in (pts if isinstance(pts[0], list) else [pts])), c, op, tr) for pts, c, op in shapes] + [(d(HULL), sky, .95, tr)]
def moon(x, y, r):                                                   # серп
    a = arc_(x, y, r, 40, 320); (x0, y0), (x1, y1) = a[-1], a[0]; cx = x + r * .62; q = math.hypot(x0 - cx, y0 - y); b = math.degrees(math.atan2(y0 - y, x0 - cx))
    return a + arc_(cx, y, q, b, -360 - b if b < 0 else -b, 60)
def heart(x, y, k): return [(x + k * 16 * math.sin(t) ** 3, y - k * (13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t))) for t in (2 * math.pi * i / 120 for i in range(120))]
def bar(x, y0, y1, r): return arc_(x, y0 + r, r, 180, 360) + arc_(x, y1 - r, r, 0, 180)
def ring(x, y, r, t, a, b):
    e = lambda g: (x + r * math.cos(math.radians(g)), y + r * math.sin(math.radians(g)))
    return arc_(x, y, r + t / 2, a, b, 120) + arc_(*e(b), t / 2, b, b + 180, 30) + arc_(x, y, r - t / 2, b, a, 120) + arc_(*e(a), t / 2, a + 180, a + 360, 30)
def cloud(x, y, k):                                                  # один контур: найдальша точка кіл у кожному напрямку
    cs = ((-36, 8, 27), (2, -14, 39), (42, 5, 30)); o = []
    for i in range(240):
        c_, s_ = math.cos(math.pi * i / 120), math.sin(math.pi * i / 120); R = 0
        for a, b, q in cs:
            m = a * c_ + b * s_; e = m * m - a * a - b * b + q * q
            if e >= 0: R = max(R, m + math.sqrt(e))
        if s_ > 0: R = max(R, min(35 / s_, 36 / abs(c_) if c_ < 0 else 42 / max(c_, 1e-9)))                             # рівний низ між крайніми колами
        o.append((x + k * R * c_, y + k * min(R * s_, 35)))
    return o
up = lambda pts: [P(*q) for q in pts]                                # малюнок стоїть рівно, хоч капсула нахилена
star = lambda gx, gy, r: disc(*P(gx, gy), r)
CREAM, WHITE = ('FBF3DC', 'E6D9B4'), ('FFFFFF', 'E9EEF6')
CARDS = {
  'a1': (card(-1, ('F09A78', 'FBDDA8'), (wave(118, 9, 230, 1), ('3F5C94', '263C6C'), .97), (wave(48, 9, 260, 0), ('7F9AC6', '5876AC'), .95), (disc(*P(292, -26), 66), ('FFF0C2', 'FFD27A'), 1)),
         card(1, ('1E2858', '565EA6'), (ground(lambda x: 150 - 95 * math.exp(-((x - 175) / 62) ** 2)), ('1C2450', '121838'), .97), (ground(lambda x: 120 - 130 * math.exp(-((x - 95) / 75) ** 2)), ('4C579C', '35407E'), .95),
              (moon(*P(318, -128), 50), CREAM, 1), ([star(262, -178, 9), star(352, -48, 8), star(268, -72, 7)], CREAM, .95))),
  'a2': (card(-1, ('CDEBF0', 'F2F8F3'), (wave(125, 12, 170, 2), ('256B86', '17485F'), .97), (wave(58, 12, 190, .5), ('4298AE', '2F7F98'), .95), (wave(-12, 12, 210, 3.4), ('86CBD4', '62B2C0'), .92), (disc(*P(318, -140), 42), ('F9D27A', 'F0B248'), 1)),
         card(1, ('F2BFA8', 'FAE6CF'), (wave(140, 10, 240, 1), ('34566A', '1F3A4C'), .97), (up([(292, -128), (337, -58), (314, -68), (297, -46), (276, -70), (252, -54)]), WHITE, 1),
              (up([(292, -128), (480, 165), (440, 330), (60, 330), (90, 187)]), ('6F78AE', '4A5288'), .97), (up([(388, -58), (560, 200), (560, 330), (150, 330), (190, 200)]), ('A79CC4', '857BAA'), .95))),
  'a3': (card(-1, ('FBE4DC', 'F2BFB2'), (up(heart(303, -88, 4.7)), ('EC7264', 'C9453C'), 1)),
         card(1, ('86B9EA', '4C80C2'), (up(cloud(302, -66, 1.12)), WHITE, 1), (disc(*P(338, -116), 42), ('FAD06A', 'F0AE3C'), 1))),
  'a4': (card(-1, ('3B8F92', '1F5F69'), ([up(bar(248, -92, 12, 17)), up(bar(296, -138, 12, 17)), up(bar(344, -186, 12, 17))], ('D9F3E6', '9FDCC6'), 1)),
         card(1, ('4A4F8E', '272B58'), (ring(*P(308, -72), 62, 28, -90, 165), ('F8CB6C', 'EDA93C'), 1), (ring(*P(308, -72), 62, 28, 0, 359.9), 'FFFFFF', .18))),
  'a5': (card(-1, ('F9DE9E', 'F3C872'), (ground(lambda x: 150 - .75 * x), ('3E7F88', '28616C'), .97), (ground(lambda x: 35 - .75 * x), ('E98C70', 'D06A52'), .95), (ground(lambda x: -80 - .75 * x), ('F5B95E', 'E99F42'), .92)),
         card(1, ('C9BDEB', 'A99AD8'), (disc(40, 215, 130), ('232B5C', '181E46'), .97), (disc(40, 215, 230), ('4C5AA6', '3A468C'), .95), (disc(40, 215, 335), ('8379C2', '6A62AC'), .92))),
}
def square(th, k=.8):                                                # Windows: той самий малюнок зменшено до k, під ним квадрат тла k×1024; з рендера вирізається цей квадрат
    c = 'translate(512 512) scale(%s) translate(-512 -512)' % k
    fg = [([(p, col, op, (c + ' ' + t[0]) if t else c) for p, col, op, *t in ls], sp, sh) for ls, sp, sh in band(1, 0, th, op=.9, straps=(CORAL[th], CORAL[th])) + [sides(25, 25)]]
    e = 512 * k; return fg + [G((rr(512 - e, 512 - e, 2 * e, 2 * e, .01), {'L': W, 'D': B}[th], 1), spec=False, shadow=0)]
def studio(badge, pen):                                              # BandFace Studio: той самий значок і кружок з олівцем унизу праворуч, як у теперішньому значку Studio
    u = lambda *q: 'M' + 'L'.join('%.2f %.2f' % (a, b) for a, b in q) + 'Z'; t = 'translate(706 866) rotate(-45)'       # олівець уздовж осі x, вістря в (0, 0)
    pencil = u((0, 0), (17, -9), (17, 9)) + u((24, -12), (56, -25), (150, -25), (150, 25), (56, 25), (24, 12)) + u((162, -25), (206, -25), (206, 25), (162, 25))
    return two(lambda th: [G((pencil, pen, 1, t), spec=False, shadow=0), G((circ(781, 791, 151), badge[th], .95), shadow=.5)] + band(1, 0, th, op=.9, straps=(CORAL[th], CORAL[th])) + [sides(25, 25)])
build(sys.argv[1], {'final': icon(CORAL, CORAL, 25, 25), 'win': two(square),
    'studio1': studio(one('FFD84A', 'FFC400'), '17171A'), 'studio2': studio(CORAL, 'FFFFFF'), 'studio3': studio({'L': ('FFFFFF', 'E6E6EA'), 'D': ('3C3C42', '222226')}, 'EC8A72')})                 # ВИБІР АВТОРА 26 грудня: «день і ніч», кораловий ремінець, 25°, капсули 95 %. TILT, COLOR, PAIR, CARDS: відхилені добірки
