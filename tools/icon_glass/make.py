#!/usr/bin/env python3
"""Макет значка зі справжнім склом Apple: теки .icon (Icon Composer) з шарів у layers/. У застосунок не входить.

  make.py <куди>    одинадцять кольорів, кожен на світлому (L) і темному (D) тлі.
  Ремінець заходить під корпус лише трохи, до цифр не доходить. Прозорість рівна, непрозорістю шару: translucency в Icon Composer
  іде переходом (згори щільно, знизу прозоро)"""
import json, os, shutil, sys
HERE = os.path.dirname(os.path.abspath(__file__)); L = os.path.join(HERE, 'layers')
rgb = lambda h: 'srgb:' + ','.join('%.5f' % (int(h[i:i + 2], 16) / 255) for i in (0, 2, 4)) + ',1.00000'
# назва: світла тема (темне скло), темна тема (світле скло); у кожній корпус згори й знизу, ремінець згори й знизу, час.
# Відтінки за свіжими ремінцями Apple Watch
COLORS = {
    'graphite': (('2A2A2D', '121214', 'A9A9B0', '85858C', 'FFFFFF'), ('FFFFFF', 'E4E4E8', 'C4C4CA', '96969D', '141416')),
    'burgundy': (('8A2C41', '5A1528', 'B4586C', '8C3A4E', 'FFF0F2'), ('F6D3D9', 'E6A9B5', 'B25468', '87374A', '4A0F1E')),
    'olive': (('66733F', '434E27', '94A266', '707D46', 'FAFCEB'), ('E2E8C6', 'C0CA97', '8A9759', '626D3B', '2A3115')),
    'wildflower': (('5470C4', '34499C', '8A9FE0', '6278C4', 'F2F5FF'), ('D2DBFC', 'A8B8F1', '6880D4', '465CAE', '141F4D')),
    'navy-sand': (('2A4069', '14223F', 'D2B485', 'AE8E5E', 'F8EFDF'), ('F0E3CE', 'D9C4A0', '48639A', '2E4574', '16233F')),
    'purple-fog': (('786799', '524471', 'AC9FCB', '8576A8', 'F8F5FF'), ('E4DCF4', 'C3B5E1', '8A77B3', '65548C', '2B1F45')),
    'sage': (('587F70', '375548', '93B7A7', '6D9484', 'F1FBF6'), ('D7E9DF', 'AFCDBE', '6A9583', '4A705F', '17332A')),
    'caramel': (('9C653C', '6C4023', 'D0A074', 'AB794D', 'FFF6EC'), ('F4DBC0', 'E0B78F', 'AA774A', '825430', '3D2110')),
    'magenta': (('A6437C', '782657', 'D487B3', 'B05F8F', 'FFF0F8'), ('F8D2E6', 'E8A8CA', 'B5578F', '8A3B6B', '471032')),
    'teal': (('277C8A', '12525E', '70B3BD', '4A8D98', 'EDFCFE'), ('CAEBEF', '9AD1D8', '4692A0', '2C6D79', '0C353D')),
    'amber': (('35302A', '191613', 'F2C245', 'CF962B', 'FFD45C'), ('F9DA74', 'E5B23F', '6B5326', '463617', '2A1E08'))}
BODY, STRAP, LENS, TIME = .77, .77, .22, .9
fill = lambda a, b: {'linear-gradient': [rgb(a), rgb(b)], 'orientation': {'start': {'x': .5, 'y': 0}, 'stop': {'x': .5, 'y': 1}}}
def group(name, f, opacity, shadow):
    return {'name': name, 'layers': [{'name': name, 'image-name': name + '.svg', 'fill': f, 'glass': True, 'opacity': opacity}],
            'shadow': {'kind': 'neutral', 'opacity': shadow}, 'specular': True, 'translucency': {'enabled': False, 'value': 0}}
# світліша ділянка там, де ремінець заходить під корпус; під цифри він не доходить
LENS_GROUP = {'name': 'lens', 'layers': [{'name': 'lens', 'image-name': 'lens.svg', 'fill': {'solid': rgb('FFFFFF')}, 'glass': False, 'opacity': LENS}],
              'shadow': {'kind': 'none', 'opacity': 0}, 'specular': False, 'translucency': {'enabled': False, 'value': 0}}
for n, themes in COLORS.items():
    for (b1, b2, s1, s2, t), th, bg in zip(themes, 'LD', ('bg-light.png', 'bg-dark.png')):
        d = os.path.join(sys.argv[1], '%s-%s.icon' % (n, th)); os.makedirs(d + '/Assets')
        for f in (bg, 'body.svg', 'strap.svg', 'lens.svg', 'time.svg'): shutil.copy(os.path.join(L, f), d + '/Assets')
        json.dump({'fill': {'solid': 'extended-gray:%s,1.00000' % ('0.97000' if th == 'L' else '0.10000')},
                   'groups': [group('time', {'solid': rgb(t)}, TIME, .25), LENS_GROUP, group('body', fill(b1, b2), BODY, .5), group('strap', fill(s1, s2), STRAP, .3),
                              {'name': 'bg', 'layers': [{'name': 'bg', 'image-name': bg, 'glass': False}], 'shadow': {'kind': 'none', 'opacity': 0}, 'translucency': {'enabled': False, 'value': 0}, 'specular': False}],
                   'supported-platforms': {'squares': 'shared'}}, open(d + '/icon.json', 'w'), indent=2)

# проби налаштувань цифр на графіті: make.py <куди> test
if len(sys.argv) > 2:
    import copy
    src = os.path.join(sys.argv[1], 'graphite-D.icon')
    for n, g, op in (('none', {'specular': False, 'shadow': {'kind': 'none', 'opacity': 0}}, 1), ('noshadow', {'shadow': {'kind': 'none', 'opacity': 0}}, 1), ('nospec', {'specular': False}, 1),
                     ('inside', {'specular': 'inside', 'shadow': {'kind': 'none', 'opacity': 0}}, 1), ('inside2', {'specular-location': 'inside', 'shadow': {'kind': 'none', 'opacity': 0}}, 1),
                     ('outside', {'specular': 'outside', 'shadow': {'kind': 'none', 'opacity': 0}}, 1)):
        d = os.path.join(sys.argv[1], 'test-%s.icon' % n); shutil.copytree(src, d); j = json.load(open(d + '/icon.json')); j['groups'][0].update(g); j['groups'][0]['layers'][0]['opacity'] = op
        json.dump(j, open(d + '/icon.json', 'w'), indent=2)
