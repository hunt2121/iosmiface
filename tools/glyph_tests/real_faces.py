#!/usr/bin/env python3
"""Перевірка знаків на справжніх циферблатах: розпакувати .bin, знайти набори цифр, додати кадри знаків 10–24,
зібрати назад компілятором FaceKit, розпакувати знову й порівняти. Малює перегляд рядків на екрані 212 px."""
import sys, os, glob, re, shutil, subprocess, tempfile, statistics
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); SP = os.path.dirname(HERE)
DLL = glob.glob(SP + '/unp/bin/*/*/unp.dll')[0]
FONTS = {'Inter': '/usr/share/fonts/opentype/inter/Inter-SemiBold.otf'}
EXTRA = [':', '/', '%', '°', '+', 'C', 'F', 'K', 'k', 'M', 'm', '−−', ' ']

def run(*a): subprocess.run(['dotnet', DLL, *a], check=True, capture_output=True)
def ink(im, th=24):
    return im.convert('RGBA').split()[3].point(lambda v: 255 if v > th else 0).getbbox()

def digit_sets(d):
    out = []
    for p in sorted(glob.glob(d + '/ImageArray_*')):
        fr = sorted(glob.glob(p + '/*.png'), key=lambda f: int(os.path.basename(f)[:-4]))
        if len(fr) < 10: continue
        ims = [Image.open(f).convert('RGBA') for f in fr[:10]]
        if len({im.size for im in ims}) != 1 or ims[0].size[0] > 90 or ims[0].size[0] > 1.1 * ims[0].size[1]: continue
        bb = [ink(im) for im in ims]
        if any(b is None for b in bb): continue
        if len({im.tobytes() for im in ims}) < 9: continue
        hs = [b[3] - b[1] for b in bb]
        if min(hs) < 8 or max(hs) - min(hs) > 0.25 * max(hs): continue
        out.append((os.path.basename(p), p, len(fr), ims, bb))
    return out

def synth(ims, bb, n_existing, name):
    """Кадри знаків: колір і висота як у цифр, базова лінія й верх за цифрами, ширина кадру та сама (широке стискається)."""
    W, H = ims[0].size
    top = min(b[1] for b in bb); bot = max(b[3] for b in bb)  # bot — останній рядок фарби
    # колір: найпоширеніший непрозорий піксель цифр
    px = [p for im in ims for p in im.getdata() if p[3] > 200]
    col = statistics.mode([p[:3] for p in px]) if px else (255, 255, 255)
    # розмір шрифту: «0» дає ту саму висоту фарби, що й цифри
    cap = bot - top + 1
    fs = cap
    font = ImageFont.truetype(FONTS['Inter'], fs)
    for _ in range(40):
        b = font.getbbox('0', anchor='ls')
        h = b[3] - b[1]
        if h == cap: break
        fs += 1 if h < cap else -1; font = ImageFont.truetype(FONTS['Inter'], fs)
    def frame(s):
        im = Image.new('RGBA', (W, H), (0, 0, 0, 0))
        if s.strip() == '': return im
        t = Image.new('RGBA', (W * 3, H * 3), (0, 0, 0, 0))
        ImageDraw.Draw(t).text((0, H * 2 - (H - 1 - bot)), s, font=font, fill=col + (255,), anchor='ls')
        # baseline: рядок bot нижній рядок фарби цифр, тобто низ «0» = bot
        bb2 = t.getbbox(); g = t.crop(bb2)
        # мінус і прочерк — по оптичній середині цифр, двокрапка теж; '+' теж (шрифт сам його центрує до висоти x, тому зсуваємо)
        gw, gh = g.size
        if gw > W - 2:  # стискання по ширині до кадру
            g = g.resize((W - 2, gh), Image.LANCZOS); gw = W - 2
        y = (bb2[1] - (H * 2 - (H - 1 - bot))) + (H - 1 - bot) + (H - 1 - (H - 1 - bot)) if False else None
        # положення за базовою лінією: у кадрі y = bb2[1] - (H*2 - (H-1-bot)) + (H-1-... ) — спрощено через якір
        oy = bb2[1] - (H * 2 - (H - 1 - bot)) + (bot + 1)  # верх фарби в системі кадру: baseline = bot+1
        if s in ('−−', '-', '−', ':', '+'):
            mid = (top + bot) / 2.0
            oy = int(round(mid - gh / 2.0)) if s != ':' else int(round(mid - gh / 2.0))
        x = (W - gw) // 2
        im.alpha_composite(g, (x, max(0, min(H - gh, oy))))
        return im
    return [frame(s) for s in (['−', '.'][max(0, n_existing - 10):] if n_existing < 12 else []) + EXTRA] if False else \
           {s: frame(s) for s in (['−', '.'] + EXTRA)}

def process(binf, outdir):
    work = tempfile.mkdtemp(); run(binf, work)
    sets = digit_sets(work)
    res = []
    for name, p, n, ims, bb in sets:
        fr = sorted(glob.glob(p + '/*.png'), key=lambda f: int(os.path.basename(f)[:-4]))
        sy = synth(ims, bb, n, name)
        keys = ['−', '.'] + EXTRA
        m = open(work + '/manifest.xml', encoding='utf-8').read()
        if len(re.findall(r'<ImageArray name="%s"' % re.escape(name), m)) != 1:
            print('   пропущено (кольорові варіанти одного масиву):', name); continue
        for i, k in enumerate(['−', '.'] + EXTRA):
            if 10 + i >= n: sy[k].save(f'{p}/{10+i}.png')
        res.append((name, n, ims[0].size, sy, bb))
        pat = re.compile(r'(<ImageArray name="%s"[^>]*>)(.*?)(</ImageArray>)' % re.escape(name), re.S)
        mm = pat.search(m)
        lines = ''.join(f'\n            <Image src="{name}/{i}.png"/>' for i in range(0, 25))
        m = m[:mm.start()] + mm.group(1) + lines + '\n        ' + mm.group(3) + m[mm.end():]
        open(work + '/manifest.xml', 'w', encoding='utf-8').write(m)
    return work, res

def preview(sy, ims, path, strings):
    W, H = ims[0].size
    zero = ims[0]
    def fr(ch):
        if ch.isdigit(): return ims[int(ch)]
        k = {'-': '−', '.': '.', ':': ':', '/': '/', '%': '%', '°': '°', '+': '+', 'C': 'C', 'F': 'F', 'K': 'K', 'k': 'k', 'M': 'M', 'm': 'm', ' ': ' '}.get(ch)
        return sy.get(k)
    canvas = Image.new('RGBA', (212 * 2, (H + 14) * len(strings)), (0, 0, 0, 255))
    d = ImageDraw.Draw(canvas)
    for r, s in enumerate(strings):
        y = r * (H + 14) + 7; x = (212 - W * len(s)) // 2
        for ch in s:
            f = fr(ch)
            if f is not None: canvas.alpha_composite(f, (x, y))
            x += W
        d.rectangle([0, r * (H + 14), 211, (r + 1) * (H + 14) - 1], outline=(60, 60, 60))
    canvas.crop((0, 0, 212, canvas.size[1])).save(path)

if __name__ == '__main__':
    for b in sys.argv[1:]:
        tag = os.path.basename(b)[:-4]
        work, res = process(b, None)
        if not res: print(tag, 'наборів цифр не знайдено'); continue
        out = f'/tmp/claude-0/-home-user/ab3bd9b3-64f3-5bd8-a03c-2f00d7a25dc4/scratchpad/gt/{tag}_signs.bin'
        run('build', work, out)
        print(tag, 'наборів:', [(n, k, s) for n, k, s, *_ in res], 'розмір', os.path.getsize(b), '->', os.path.getsize(out))
        # розпаковуємо результат
        w2 = tempfile.mkdtemp(); run(out, w2)
        for name, n, size, sy, bb in res:
            got = sorted(glob.glob(f'{w2}/{name}/*.png'))
            print('  ', name, 'кадрів у зібраному:', len(got))
        bad = 0
        for name, n, size, sy, bb in res:
            ims = [Image.open(f'{w2}/{name}/{k}.png').convert('RGBA') for k in range(25)]
            I = [ink(im) for im in ims]
            top = min(b[1] for b in I[:10]); bot = max(b[3] for b in I[:10]); mid = (top + bot) / 2; h = bot - top + 1
            W, H = ims[0].size
            chk = {
              'висота кадрів однакова': all(im.size == ims[0].size for im in ims),
              'мінус по середині': I[10] is not None and abs((I[10][1] + I[10][3]) / 2 - mid) <= .15 * h + 1,
              'крапка на базовій': I[11] is not None and abs(I[11][3] - bot) <= max(1, .025 * h),
              'двокрапка по середині': I[12] is not None and abs((I[12][1] + I[12][3]) / 2 - mid) <= .12 * h + 1,
              'градус угорі': I[15] is not None and I[15][3] <= mid + .1 * h and I[15][1] <= top + max(1, .05 * h),
              '% C F K M на висоті цифр': all(I[i] is not None and abs(I[i][1] - top) <= max(3, .05 * h) and abs(I[i][3] - bot) <= max(3, .05 * h) for i in (14, 17, 18, 19, 21)),
              'плюс по середині': I[16] is not None and abs((I[16][1] + I[16][3]) / 2 - mid) <= .15 * h + 1,
              'прочерк по середині': I[23] is not None and abs((I[23][1] + I[23][3]) / 2 - mid) <= .15 * h + 1,
              'порожній кадр порожній': I[24] is None,
              'нічого не торкається країв': all(b is None or (b[0] >= 0 and b[2] <= W) for b in I),
              'цифри 0–9 не змінились': all(Image.open(f'{w2}/{name}/{k}.png').convert('RGBA').tobytes() == Image.open(f'{work}/{name}/{k}.png').convert('RGBA').tobytes() for k in range(10)),
            }
            fails = [k for k, v in chk.items() if not v]; bad += len(fails)
            print('   ', name, size, 'OK' if not fails else 'FAIL: ' + '; '.join(fails))
        print('  підсумок: помилок', bad)
        for i, (name, n, size, sy, bb) in enumerate(res[:1]):
            ims = [Image.open(f'{w2}/{name}/{k}.png').convert('RGBA') for k in range(10)]
            preview(sy, ims, f'/tmp/claude-0/-home-user/ab3bd9b3-64f3-5bd8-a03c-2f00d7a25dc4/scratchpad/gt/{tag}_preview.png',
                    ['-4°C', '87%', '12:48', '8.4K', '10/25', '+5°'])
