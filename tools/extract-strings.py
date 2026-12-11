#!/usr/bin/env python3
# Elenca i testi passati a Loc.T / Loc.F / Loc.N nel codice e quelli senza traduzione inglese in Strings.cs.
# Lists the strings passed to Loc.T / Loc.F / Loc.N and those missing an English translation in Strings.cs.
#   python tools/extract-strings.py          -> riepilogo e testi mancanti (codice di uscita 1 se ne mancano)
#   python tools/extract-strings.py --list   -> tutti i testi
import re, sys, pathlib

root = pathlib.Path(__file__).resolve().parent.parent
LIT = r'"((?:[^"\\]|\\.)*)"'

def keys_in_code():
    keys = set()
    for f in (root / 'src').rglob('*.cs'):
        if f.name == 'Strings.cs' or 'obj' in f.parts or 'bin' in f.parts:
            continue
        s = f.read_text(encoding='utf-8')
        for m in re.finditer(r'Loc\.(?:T|F)\(\s*' + LIT, s):
            keys.add(m.group(1))
        for m in re.finditer(r'Loc\.N\([^,]+,\s*' + LIT + r'\s*,\s*' + LIT, s):
            keys.update([m.group(1), m.group(2)])
        if f.name == 'PdfTexts.cs':        # descrizioni mostrate nella finestra dei testi
            for m in re.finditer(r'\("\w+", "(?:[^"\\]|\\.)*", "(?:[^"\\]|\\.)*", ' + LIT + r'\)', s):
                keys.add(m.group(1))
            for m in re.finditer(r'\("\w+", "#[0-9A-F]{6}", ' + LIT + r'\)', s):
                keys.add(m.group(1))
        if f.name == 'DataModel.cs':       # valori interni mostrati tradotti
            for m in re.finditer(r'\(Case\w+, ' + LIT + r'\)', s):
                keys.add(m.group(1))
            ops = re.search(r'public const string OpContains = (.*?);', s, re.S)
            keys.update(re.findall(LIT, ops.group(1)))
            keys.update(['(qualsiasi campo)', '(valori dei record estratti)', '(vuoto)', 'da', 'fino a', ' E ', ' O '])
        if f.name == 'History.cs':
            keys.add('(riga intera)')
        if f.name == 'MainWindow.cs':
            keys.update(['nuova', 'modificata', 'casella modificata', 'evidenziata a mano'])
    return keys

def keys_translated():
    s = (root / 'src' / 'AccessPdfExtractor.Core' / 'Strings.cs').read_text(encoding='utf-8')
    return set(re.findall(r'\[' + LIT + r'\]\s*=', s))

if __name__ == '__main__':
    keys, have = keys_in_code(), keys_translated()
    if '--list' in sys.argv:
        for k in sorted(keys):
            print(k)
        sys.exit(0)
    missing, unused = sorted(keys - have), sorted(have - keys)
    print(f'{len(keys)} testi, {len(missing)} senza traduzione, {len(unused)} traduzioni non usate')
    for k in missing:
        print('MANCA:', k)
    for k in unused:
        print('NON USATA:', k)
    sys.exit(1 if missing else 0)
