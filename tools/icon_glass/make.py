#!/usr/bin/env python3
"""Макет значка зі справжнім склом Apple: теки .icon (Icon Composer) з шарів у layers/. У застосунок не входить.

  make.py <куди>    шість кольорів, кожен на світлому (L) і темному (D) тлі.
  Ремінець суцільний і проходить під корпусом. Прозорість рівна, непрозорістю шару: translucency в Icon Composer
  іде переходом (згори щільно, знизу прозоро)"""
import json, os, shutil, sys
HERE = os.path.dirname(os.path.abspath(__file__)); L = os.path.join(HERE, 'layers')
rgb = lambda h: 'srgb:' + ','.join('%.5f' % (int(h[i:i + 2], 16) / 255) for i in (0, 2, 4)) + ',1.00000'
# назва: корпус згори й знизу, ремінець згори й знизу
COLORS = {'yellow': ('FFD60A', 'FF9F0A', 'FF7A00', 'FF3B30'), 'orange': ('FF9F0A', 'FF4B2B', 'FF2D78', 'C31DD6'), 'blue': ('34C8FF', '0A6CFF', '5E5CE6', '7A2BF0'),
          'green': ('5BE36A', '12B76A', '00B8C4', '0A84FF'), 'pink': ('FF6FB1', 'FF2D55', 'AF52DE', '6B3BFF'), 'purple': ('B57BFF', '6B4CFF', 'FF4FA3', 'FF6B35')}
BODY, STRAP = .8, .9
fill = lambda a, b: {'linear-gradient': [rgb(a), rgb(b)], 'orientation': {'start': {'x': .5, 'y': 0}, 'stop': {'x': .5, 'y': 1}}}
def group(name, f, opacity, shadow):
    return {'name': name, 'layers': [{'name': name, 'image-name': name + '.svg', 'fill': f, 'glass': True, 'opacity': opacity}],
            'shadow': {'kind': 'neutral', 'opacity': shadow}, 'specular': True, 'translucency': {'enabled': False, 'value': 0}}
for n, (b1, b2, s1, s2) in COLORS.items():
    for th, bg in (('L', 'bg-light.png'), ('D', 'bg-dark.png')):
        d = os.path.join(sys.argv[1], '%s-%s.icon' % (n, th)); os.makedirs(d + '/Assets')
        for f in (bg, 'body.svg', 'strap.svg', 'time.svg'): shutil.copy(os.path.join(L, f), d + '/Assets')
        json.dump({'fill': {'solid': 'extended-gray:%s,1.00000' % ('0.97000' if th == 'L' else '0.10000')},
                   'groups': [group('time', {'solid': rgb('FFFFFF')}, 1, .5), group('body', fill(b1, b2), BODY, .5), group('strap', fill(s1, s2), STRAP, .3),
                              {'name': 'bg', 'layers': [{'name': 'bg', 'image-name': bg, 'glass': False}], 'shadow': {'kind': 'none', 'opacity': 0}, 'translucency': {'enabled': False, 'value': 0}, 'specular': False}],
                   'supported-platforms': {'squares': 'shared'}}, open(d + '/icon.json', 'w'), indent=2)
