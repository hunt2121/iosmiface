#!/usr/bin/env python3
"""preview.lua → preview.h (скрипт усередині бібліотеки). Запускати після кожної зміни preview.lua."""
from pathlib import Path
d = Path(__file__).parent
b = (d / 'preview.lua').read_bytes()
rows = [','.join(map(str, b[i:i + 32])) for i in range(0, len(b), 32)]
(d / 'preview.h').write_text('// Створено embed.py з preview.lua, руками не змінювати\nstatic const unsigned char previewScript[] = {\n' + ',\n'.join(rows) + '\n};\n')
