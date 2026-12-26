#!/usr/bin/env python3
"""Варіанти граней скла для порівняння на екрані iOS: edges.py  (пише test/v/V?.icon і test/project.yml з окремим застосунком на кожен)
Групи AppIcon.icon: 0 цифри, 1 корпус, 2 ремінець, 3 капсули. У капсулах небо — шари 3 і 7, решта — пагорби, сонце, місяць."""
import copy, json, os, re, shutil
os.chdir(os.path.dirname(os.path.abspath(__file__)))
base = json.load(open('AppIcon.icon/icon.json'))
SKY = {'g4-3', 'g4-7'}
def colour(J):                                    # тінь у колір деталі, як у системних значків
    for g in J['groups'][1:]: g['shadow'] = {'kind': 'layer-color', 'opacity': g['shadow']['opacity']}
def solid(J):                                     # ремінець і капсули без просвічування
    for g in J['groups'][2:]:
        for l in g['layers']: l['opacity'] = 1
def details(J):                                   # пагорби, сонце й місяць — звичайні шари на склі неба
    for l in J['groups'][3]['layers']: l['glass'] = l['name'] in SKY
def flat(*n):
    def f(J):
        for i in n: J['groups'][i]['specular'] = False
    return f
def seams(n):                                    # зовнішній контур капсули — лише один раз: нижчий шар закінчується трохи під верхнім (інакше згладжування накладається і край зубчастий)
    hills = r'M(\S+) (\S+)C(\S+) (\S+) (\S+) (\S+) (\S+) (\S+?)V.*Z'
    def back(name, dy=10):                       # верхня лінія пагорба, зсунута вниз, справа наліво
        x0, y0, x1, y1, x2, y2, x3, y3 = map(float, re.fullmatch(hills, path(n, name)).groups())
        return x0, x3, f'{y3 + dy:.2f}C{x2} {y2 + dy:.2f} {x1} {y1 + dy:.2f} {x0} {y0 + dy:.2f}Z'
    for near, far, sky in (('g4-0', 'g4-1', 'g4-3'), ('g4-4', 'g4-5', 'g4-7')):
        x0, x1, low = back(near); top = path(n, far).split('V')[0]
        _, _, hill = back(far)
        put(n, far, f'{top}V{low}')
        m = re.fullmatch(r'M.*?A(\S+) \S+ 0 0 1 (\S+) (\S+)V.*', path(n, sky)); r, y = float(m[1]), float(m[3])
        put(n, sky, f'M{x0} {y}A{r} {r} 0 0 1 {x0 + r:.2f} {y - r:.2f}H{x1 - r:.2f}A{r} {r} 0 0 1 {x1} {y}V{hill}')
def path(n, name): return re.search(r' d="([^"]*)"', open(f'test/v/{n}.icon/Assets/{name}.svg').read())[1]
def put(n, name, d):
    f = f'test/v/{n}.icon/Assets/{name}.svg'; s = open(f).read(); open(f, 'w').write(re.sub(r' d="[^"]*"', f' d="{d}"', s))
V = {'V1': [colour], 'V2': [colour, solid], 'V3': [colour, solid, details], 'V4': [colour, solid, details, flat(2, 3)],
     'V5': [colour, solid, details, flat(1, 2, 3)], 'V6': [flat(1, 2, 3)],
     'V7': [colour, solid], 'V8': [colour, solid, flat(2, 3)], 'V9': [colour, solid, details]}
SEAMS = {'V7', 'V8', 'V9'}
shutil.rmtree('test/v', ignore_errors=True); os.makedirs('test/v')
t = names = ''
for n, fs in V.items():
    J = copy.deepcopy(base)
    for f in fs: f(J)
    shutil.copytree('AppIcon.icon', f'test/v/{n}.icon'); json.dump(J, open(f'test/v/{n}.icon/icon.json', 'w'), indent=2, sort_keys=True)
    if n in SEAMS: seams(n)
    t += f'''  {n}:
    type: application
    platform: iOS
    sources: [App.swift, {{path: v/{n}.icon, type: file, buildPhase: resources}}]
    settings: {{base: {{PRODUCT_BUNDLE_IDENTIFIER: test.icon.{n.lower()}, INFOPLIST_KEY_CFBundleDisplayName: {n}, ASSETCATALOG_COMPILER_APPICON_NAME: {n}, INFOPLIST_KEY_UILaunchScreen_Generation: "YES"}}}}
'''
    names += f', {n}: all'
p = open('test/project.yml').read()
p = p.replace('  IconUI:\n', t + '  IconUI:\n', 1).replace('IconStudio: all', 'IconStudio: all' + names, 1)
open('test/edges.yml', 'w').write(p)
