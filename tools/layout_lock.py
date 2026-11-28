#!/usr/bin/env python3
"""LAYOUT.md — зафіксований розклад застосунку (відступи, розміри, вирівнювання, позиції).

  layout_lock.py --root <тека>            створити LAYOUT.md (усі екрани 🔒)
  layout_lock.py --root <тека> --check    перевірити: чи не змінилось щось у 🔒-екранах (код 1 — змінилось)
  layout_lock.py --root <тека> --update <файл>   оновити знімок одного файла після схваленої зміни (знову 🔒)

Екран змінювати можна, лише коли автор у самому LAYOUT.md поставив 🔓 біля нього.
"""
import re, sys, os, glob, difflib, argparse

PAT = re.compile(r'\.padding\(|spacing:|\.frame\(|\.offset\(|cornerRadius|alignment:|\.font\(|Spacer\(|\.lineLimit|'
                 r'minimumScaleFactor|scaleEffect|GridItem\(|listRowInsets|contentMargins|safeAreaInset|'
                 r'TitleDisplayMode|inlineLargeTitle|\.position\(|\.ignoresSafeArea|lineSpacing|\.kerning|\.tracking|'
                 r'\.imageScale|\.symbolRenderingMode|capHeight|ascender|\.aspectRatio|\.scaledToFit|\.scaledToFill|'
                 r'\.presentationDetents|\.buttonStyle|\.controlSize|\.labelStyle|\.multilineTextAlignment')
ANCHOR = re.compile(r'^\s*(?:private |fileprivate |static |public |final )*(struct|class|enum|extension|func|var|let)\s+([A-Za-z_][A-Za-z0-9_]*)')

SCREENS = {
 'Sources/ContentView.swift': 'BandFace: Головна, вкладки, Налаштування',
 'Sources/Store.swift': 'BandFace: Магазин, сторінка циферблата',
 'Sources/StoreViews.swift': 'BandFace: картки на Головній',
 'Sources/Theme.swift': 'BandFace: спільні стилі',
 'FaceEditor/Editor/Views/ProjectsView.swift': 'BandFace: Редактор — список циферблатів',
 'FaceEditor/Editor/Views/EditorView.swift': 'BandFace: екран редагування циферблата',
 'FaceEditor/Editor/Views/StyleButton.swift': 'BandFace: кнопка стилів',
 'FaceEditor/Editor/Views/ColorVariantsPanel.swift': 'BandFace: кольори циферблата',
 'Studio/Views/StoreView.swift': 'Studio: Магазин',
 'Studio/Views/FacePage.swift': 'Studio: сторінка циферблата',
 'Studio/Views/DraftPage.swift': 'Studio: чернетка',
 'Studio/Views/SettingsView.swift': 'Studio: Налаштування',
 'Studio/Views/PublishSheet.swift': 'Studio: публікація',
 'Studio/Views/Components.swift': 'Studio: спільні елементи (кнопки, рядки)',
 'Studio/App/StudioApp.swift': 'Studio: каркас застосунку',
}

def tracked(root):
    pats = ['Sources/*.swift', 'FaceEditor/Editor/Views/*.swift', 'Studio/Views/*.swift', 'Studio/App/*.swift']
    out = []
    for p in pats:
        out += glob.glob(os.path.join(root, p))
    return sorted(os.path.relpath(f, root) for f in out)

def extract(path):
    lines, anchor = [], ''
    for raw in open(path, encoding='utf-8').read().split('\n'):
        m = ANCHOR.match(raw)
        if m and m.group(1) in ('struct', 'class', 'enum', 'extension', 'func') or (m and raw.startswith('    var ') and 'some View' in raw):
            anchor = f'{m.group(1)} {m.group(2)}'
        s = re.sub(r'\s+//.*$', '', raw.strip())
        if s and not s.startswith('//') and PAT.search(s):
            lines.append(f'[{anchor}] {s}' if anchor else s)
    return lines

HEAD = '''# LAYOUT.md — зафіксований розклад

Тут записано **усі поточні відступи, розміри, вирівнювання й позиції** застосунку (код екранів). Це затверджений стан.

## Правила

1. Кожен екран має статус: 🔒 (зафіксовано) або 🔓 (автор дозволив змінювати).
2. **Зміни в 🔒-екрані без дозволу автора заборонені.** Дозвіл — лише коли автор сам поставив 🔓 біля екрана в цьому файлі.
3. Перед кожним комітом запускається перевірка (`tools/layout_lock.py --check`): якщо в 🔒-екрані щось змінилось — коміт блокується, а зміна відкочується.
4. Після схваленої зміни: оновити знімок (`--update <файл>`) і повернути 🔒.
5. Нова стаття списку (новий екран чи файл) додається сюди лише зі згоди автора.

'''

def render_block(root, f, status='🔒'):
    title = SCREENS.get(f, f)
    body = '\n'.join(extract(os.path.join(root, f)))
    return f'## Файл: {f} — {title}\nСтатус: {status}\n\n```\n{body}\n```\n'

def parse(text):
    blocks = {}
    for m in re.finditer(r'## Файл: (\S+) — [^\n]*\nСтатус: (🔒|🔓)\n\n```\n(.*?)\n```', text, re.S):
        blocks[m.group(1)] = (m.group(2), m.group(3).split('\n') if m.group(3) else [])
    return blocks

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--root', required=True)
    ap.add_argument('--check', action='store_true')
    ap.add_argument('--update')
    a = ap.parse_args()
    root = a.root
    lp = os.path.join(root, 'LAYOUT.md')
    if a.check:
        if not os.path.exists(lp):
            print('Немає LAYOUT.md'); return 1
        blocks = parse(open(lp, encoding='utf-8').read())
        bad = 0
        for f in tracked(root):
            if f not in blocks:
                print(f'Новий файл не в LAYOUT.md: {f}'); bad += 1; continue
            st, old = blocks[f]
            new = extract(os.path.join(root, f))
            if new != old:
                if st == '🔓':
                    print(f'🔓 {f}: змінено (дозволено)'); continue
                bad += 1
                print(f'🔒 {f}: ЗМІНЕНО БЕЗ ДОЗВОЛУ ({SCREENS.get(f, f)})')
                for d in difflib.unified_diff(old, new, 'було', 'стало', lineterm='', n=0):
                    if not d.startswith(('---', '+++', '@@')): print('   ' + d)
        print('Усе без змін.' if not bad else f'Заблоковано: {bad} файл(ів).')
        return 1 if bad else 0
    if a.update:
        text = open(lp, encoding='utf-8').read()
        f = a.update
        new_block = render_block(root, f)
        pat = re.compile(r'## Файл: ' + re.escape(f) + r' — [^\n]*\nСтатус: (?:🔒|🔓)\n\n```\n.*?\n```\n', re.S)
        text = pat.sub(lambda m: new_block, text) if pat.search(text) else text.rstrip('\n') + '\n\n' + new_block
        open(lp, 'w', encoding='utf-8').write(text)
        print(f'Оновлено й зафіксовано: {f}'); return 0
    out = HEAD
    for f in tracked(root):
        out += render_block(root, f) + '\n'
    open(lp, 'w', encoding='utf-8').write(out)
    print(f'LAYOUT.md: {len(tracked(root))} файлів')
    return 0

if __name__ == '__main__':
    sys.exit(main())
