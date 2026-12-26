#!/usr/bin/env python3
"""Макет значка зі справжнім склом Apple: теки .icon (Icon Composer) з шарів у layers/. У застосунок не входить.

  make.py <куди>    п'ять кольорів, кожен на світлому (L) і темному (D) тлі.
  Ремінець заходить під корпус лише трохи, до цифр не доходить. Прозорість рівна, непрозорістю шару: translucency в Icon Composer
  іде переходом (згори щільно, знизу прозоро)"""
import json, os, shutil, sys
HERE = os.path.dirname(os.path.abspath(__file__)); L = os.path.join(HERE, 'layers')
rgb = lambda h: 'srgb:' + ','.join('%.5f' % (int(h[i:i + 2], 16) / 255) for i in (0, 2, 4)) + ',1.00000'
# назва: корпус згори й знизу, ремінець згори й знизу, час. Один спокійний колір, як на значках Apple
COLORS = {'silver': ('DCDCDF', 'B4B4B9', '8E8E94', '6F6F75', '1C1C1E'), 'silver-yellow': ('DCDCDF', 'B4B4B9', 'E9B93F', 'C99526', '1C1C1E'),
          'yellow': ('F3CB4E', 'DDA52F', 'B98A2A', '94691B', '1C1C1E'), 'blue': ('4C9DF0', '2F6FD2', '2F6DB8', '234F93', 'FFFFFF'),
          'green': ('74DB70', '4FA745', '46934A', '35743A', 'FFFFFF')}
BODY, STRAP, LENS = .93, .95, .3
fill = lambda a, b: {'linear-gradient': [rgb(a), rgb(b)], 'orientation': {'start': {'x': .5, 'y': 0}, 'stop': {'x': .5, 'y': 1}}}
def group(name, f, opacity, shadow):
    return {'name': name, 'layers': [{'name': name, 'image-name': name + '.svg', 'fill': f, 'glass': True, 'opacity': opacity}],
            'shadow': {'kind': 'neutral', 'opacity': shadow}, 'specular': True, 'translucency': {'enabled': False, 'value': 0}}
# світліша ділянка там, де ремінець заходить під корпус; під цифри він не доходить
LENS_GROUP = {'name': 'lens', 'layers': [{'name': 'lens', 'image-name': 'lens.svg', 'fill': {'solid': rgb('FFFFFF')}, 'glass': False, 'opacity': LENS}],
              'shadow': {'kind': 'none', 'opacity': 0}, 'specular': False, 'translucency': {'enabled': False, 'value': 0}}
for n, (b1, b2, s1, s2, t) in COLORS.items():
    for th, bg in (('L', 'bg-light.png'), ('D', 'bg-dark.png')):
        d = os.path.join(sys.argv[1], '%s-%s.icon' % (n, th)); os.makedirs(d + '/Assets')
        for f in (bg, 'body.svg', 'strap.svg', 'lens.svg', 'time.svg'): shutil.copy(os.path.join(L, f), d + '/Assets')
        json.dump({'fill': {'solid': 'extended-gray:%s,1.00000' % ('0.97000' if th == 'L' else '0.10000')},
                   'groups': [group('time', {'solid': rgb(t)}, 1, .3), LENS_GROUP, group('body', fill(b1, b2), BODY, .5), group('strap', fill(s1, s2), STRAP, .3),
                              {'name': 'bg', 'layers': [{'name': 'bg', 'image-name': bg, 'glass': False}], 'shadow': {'kind': 'none', 'opacity': 0}, 'translucency': {'enabled': False, 'value': 0}, 'specular': False}],
                   'supported-platforms': {'squares': 'shared'}}, open(d + '/icon.json', 'w'), indent=2)
