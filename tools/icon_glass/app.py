#!/usr/bin/env python3
"""Один значок зі світлою й темною темою з двох макетів combos.py.  app.py <макет-L.icon> <макет-D.icon> <куди.icon> <групи: 0+1,2,3,4>
Xcode 26 (Icon Composer 1.2) не розуміє "specular": "inside" (лише версія 27), тому блиск цифр тут вимкнено (зі звичайним темні цифри нечіткі).
Груп може бути щонайбільше чотири, тож сусідні обʼєднуються; блиск і тінь групи бере від нижньої з них."""
import json, os, shutil, sys
a, b, out, plan = sys.argv[1:5]
L, D = (json.load(open(os.path.join(p, 'icon.json'))) for p in (a, b))
for J in (L, D):
    J['groups'] = [{**J['groups'][q[-1]], 'layers': [l for i in q for l in J['groups'][i]['layers']]} for q in ([int(i) for i in g.split('+')] for g in plan.split(','))]
assert len(L['groups']) <= 4
def spec(l, d, keys):                                                # однакове лишається, різне стає парою «звичайний / dark»
    for k in keys:
        if l.get(k) != d.get(k): l[k + '-specializations'] = [{'value': l.pop(k)}, {'appearance': 'dark', 'value': d[k]}]
spec(L, D, ['fill'])
assert len(L['groups']) == len(D['groups'])
for g, h in zip(L['groups'], D['groups']):
    for q in (g, h):
        if q['specular'] == 'inside': q['specular'] = False
    spec(g, h, ['shadow', 'specular', 'translucency'])
    assert len(g['layers']) == len(h['layers'])
    for l, d in zip(g['layers'], h['layers']):
        assert l['image-name'] == d['image-name'] and open(f"{a}/Assets/{l['image-name']}").read() == open(f"{b}/Assets/{d['image-name']}").read()
        spec(l, d, ['fill', 'opacity'])
L['supported-platforms'] = {'squares': ['iOS']}
shutil.rmtree(out, ignore_errors=True); shutil.copytree(a + '/Assets', out + '/Assets')
json.dump(L, open(out + '/icon.json', 'w'), indent=2, sort_keys=True)
print(len(L['groups']), 'груп,', sum(len(g['layers']) for g in L['groups']), 'шарів')
