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
build(sys.argv[1], {'final': icon(CORAL, CORAL, 25, 25)})                 # вибір автора: кораловий, 25°, капсули 95 %; TILT, COLOR, PAIR: попередні добірки
