"""Recreate the checked-in Mandarin pronunciations with pypinyin 0.55.0 (MIT).
Normal builds use the checked-in table. Only regeneration needs pypinyin.
"""
from pathlib import Path
from pypinyin import pinyin
from pypinyin.contrib.tone_convert import to_initials, to_finals_tone

base = Path(__file__).resolve().parent
valid = {row.split()[0] for row in
         (base.parent / '运行库' / 'Voice' / 'tokens.txt').read_text(encoding='utf-8').splitlines()}

def syllable(py):
    return ' '.join(v for v in (to_initials(py, strict=False), to_finals_tone(py, strict=False)) if v)

rows = []
for n in range(0x4e00, 0xa000):
    ch = chr(n)
    readings = pinyin(ch, heteronym=True)[0]
    options = []
    for py in readings:
        code = syllable(py)
        if code and all(v in valid for v in code.split()) and code not in options:
            options.append(code)
    if options:
        rows.append(ch + '=' + '|'.join(options[:2]))

(base / '普通话读音.txt').write_bytes(('\n'.join(rows)+'\n').encode('utf-8'))
