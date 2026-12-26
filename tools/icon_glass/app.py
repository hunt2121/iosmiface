#!/usr/bin/env python3
"""Один значок зі світлою й темною темою з двох макетів combos.py.  app.py <макет-L.icon> <макет-D.icon> <куди.icon>"""
import json, os, shutil, sys
a, b, out = sys.argv[1:4]
L, D = (json.load(open(os.path.join(p, 'icon.json'))) for p in (a, b))
def spec(l, d, keys):                                                # однакове лишається, різне стає парою «звичайний / dark»
    for k in keys:
        if l.get(k) != d.get(k): l[k + '-specializations'] = [{'value': l.pop(k)}, {'appearance': 'dark', 'value': d[k]}]
spec(L, D, ['fill'])
assert len(L['groups']) == len(D['groups'])
for g, h in zip(L['groups'], D['groups']):
    spec(g, h, ['shadow', 'specular', 'translucency'])
    assert len(g['layers']) == len(h['layers'])
    for l, d in zip(g['layers'], h['layers']):
        assert l['image-name'] == d['image-name'] and open(f"{a}/Assets/{l['image-name']}").read() == open(f"{b}/Assets/{d['image-name']}").read()
        spec(l, d, ['fill', 'opacity'])
L['supported-platforms'] = {'squares': ['iOS']}
shutil.rmtree(out, ignore_errors=True); shutil.copytree(a + '/Assets', out + '/Assets')
json.dump(L, open(out + '/icon.json', 'w'), indent=2, sort_keys=True)
print(len(L['groups']), 'груп,', sum(len(g['layers']) for g in L['groups']), 'шарів')
