#!/usr/bin/env python3
"""Збирає міні-застосунок «превʼю на браслеті» (com.bandface.preview).

  build.py out.rpk --key key.pem --cert cert.pem --icon logo.png [--version 1.4.5 --code 11]

Ключ і готовий .rpk у репозиторій не кладемо. Структура пакета й підпис — як у RPK.md."""
import argparse, json, os, subprocess, sys, tempfile, zipfile
HERE = os.path.dirname(os.path.abspath(__file__))
a = argparse.ArgumentParser()
a.add_argument('out'); a.add_argument('--key', required=True); a.add_argument('--cert', required=True); a.add_argument('--icon', required=True)
a.add_argument('--version', default='1.4.5'); a.add_argument('--code', type=int, default=11)
o = a.parse_args()
# рядки картинки з пакета браслет читає кроком, кратним 16: інша ширина — і замість тла смуги (так було у 1.4.2–1.4.4)
jpg = open(os.path.join(HERE, 'ground.jpg'), 'rb').read(); sof = jpg.index(b'\xff\xc0')
assert int.from_bytes(jpg[sof + 7:sof + 9], 'big') % 16 == 0 and jpg[sof + 11] == 0x22, 'ground.jpg: ширина кратна 16, JPEG 4:2:0'
features = ['router', 'configuration', 'storage', 'vibrator', 'file', 'interconnect', 'brightness']
man = {"package": "com.bandface.preview", "name": "BandFace", "versionName": o.version, "versionCode": o.code,
       "minPlatformVersion": 1200, "icon": "/common/logo.png", "simulationVersion": "default", "deviceTypeList": ["watch"],
       "features": [{"name": "system." + f} for f in features], "config": {"logLevel": "log", "designWidth": "device-width"},
       "router": {"entry": "pages/index", "pages": {"pages/index": {"component": "index"}}}}
app = '''export default function (g, e2, m3, exp, a5) {
  Object.defineProperty(exp, '__esModule', { value: true })
  exp.default = { onCreate() {}, onDestroy() {} }
  exp.default.style = []
  exp.default.manifest = %s
}
''' % json.dumps(man, ensure_ascii=False)
build = {"toolkit": "2.0.5", "timeStamp": "2026-12-23T00:00:00.000Z", "node": "v18.20.4", "platform": "linux", "arch": "x64", "component": True}
dump = lambda d: json.dumps(d, ensure_ascii=False, indent=2)
with tempfile.TemporaryDirectory() as t:
    raw = os.path.join(t, 'raw.rpk')
    with zipfile.ZipFile(raw, 'w', zipfile.ZIP_DEFLATED) as z:
        z.writestr('manifest-watch.json', dump(man))
        z.writestr('manifest.json', dump(dict(man, minAPILevel=1, packageInfo=build)))
        z.writestr('config-watch.json', '{}')
        z.writestr('app.js', app)
        z.write(os.path.join(HERE, 'index.js'), 'pages/index/index.js')
        z.write(o.icon, 'common/logo.png')
        z.write(os.path.join(HERE, 'ground.jpg'), 'common/ground.jpg')
        z.write(os.path.join(HERE, 'title.png'), 'common/title.png')
        z.writestr('i18n/defaults.json', '{"a":{"b":"BandFace"}}')
        z.writestr('i18n/en.json', '{"a":{"b":"BandFace"}}')
        z.writestr('META-INF/build.txt', 'originType=undefined\n' + ''.join('%s=%s\n' % (k, str(v).lower() if v is True else v) for k, v in build.items()))
    sys.exit(subprocess.call([sys.executable, os.path.join(HERE, '..', 'rpk_tool.py'), 'sign', raw, o.out, '--key', o.key, '--cert', o.cert, '--minify']))
