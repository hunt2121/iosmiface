#!/usr/bin/env python3
"""Макет значка зі справжнім склом Apple: теки .icon (Icon Composer) з шарів у layers/. У застосунок не входить.

  make.py <куди>    А — біле скло на темному тлі, Б — темне скло на світлому; кожне з трьома рівнями щільності.
  Прозорість рівна, непрозорістю шару: translucency в Icon Composer іде переходом (згори щільно, знизу прозоро)"""
import json, os, shutil, sys
HERE = os.path.dirname(os.path.abspath(__file__)); L = os.path.join(HERE, 'layers')
gray = lambda v: {'solid': 'extended-gray:%.5f,1.00000' % v}
VAR = {'A': ('bg-dark.png', 1.0, 0.06, 1.0, .55), 'B': ('bg-light.png', 0.10, 1.0, 0.10, .55)}   # тло, корпус, час, ремінець, його непрозорість
def group(name, image, fill, tr, opacity=1.0, shadow=.5):
    return {'name': name, 'layers': [{'name': name, 'image-name': image, 'fill': fill, 'glass': True, 'opacity': opacity}],
            'shadow': {'kind': 'neutral', 'opacity': shadow}, 'specular': True, 'translucency': {'enabled': tr > 0, 'value': tr}}
for n, (bg, body, time, strap, so) in VAR.items():
    for op in (.92, .82, .72):
        d = os.path.join(sys.argv[1], '%s-%d.icon' % (n, round(op * 100))); os.makedirs(d + '/Assets')
        for f in (bg, 'body.svg', 'strap.svg', 'time.svg'): shutil.copy(os.path.join(L, f), d + '/Assets')
        json.dump({'fill': gray(.1 if n == 'A' else .97),
                   'groups': [group('time', 'time.svg', gray(time), 0), group('body', 'body.svg', gray(body), 0, op), group('strap', 'strap.svg', gray(strap), 0, so, .3),
                              {'name': 'bg', 'layers': [{'name': 'bg', 'image-name': bg, 'glass': False}], 'shadow': {'kind': 'none', 'opacity': 0}, 'translucency': {'enabled': False, 'value': 0}, 'specular': False}],
                   'supported-platforms': {'squares': 'shared'}}, open(d + '/icon.json', 'w'), indent=2)
