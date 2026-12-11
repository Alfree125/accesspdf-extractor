#!/usr/bin/env python3
# Controllo prima della pubblicazione: nessun dato personale o riferimento specifico nei file del repository
# (testi e binari: immagini, PDF, database, eseguibili; in UTF-8 e UTF-16).
# Pre-publication check: no personal data or specific references in the repository files.
#   python tools/check-generic.py PAROLA [PAROLA...]      (oltre alle parole indicate controlla utente e nome del computer)
import os, pathlib, re, sys, zlib, getpass, socket

root = pathlib.Path(__file__).resolve().parent.parent
words = set(w for w in sys.argv[1:] if w)
words.update({getpass.getuser(), socket.gethostname()})
words = sorted(w for w in words if len(w) >= 3)
skip_dirs = {'.git', 'bin', 'obj', '.vs'}

def variants(data: bytes):
    yield data
    # i PDF comprimono testo e metadati: si controllano anche i flussi decompressi
    for m in re.finditer(rb'stream\r?\n(.*?)\r?\nendstream', data, re.S):
        try:
            yield zlib.decompress(m.group(1))
        except zlib.error:
            pass

found = 0
for dirpath, dirnames, filenames in os.walk(root):
    dirnames[:] = [d for d in dirnames if d not in skip_dirs]
    for name in filenames:
        path = pathlib.Path(dirpath) / name
        if path.resolve() == pathlib.Path(__file__).resolve():
            continue
        data = path.read_bytes()
        for w in words:
            needles = [w.encode('utf-8'), w.encode('utf-16-le'), w.lower().encode(), w.upper().encode()]
            if any(n in v for v in variants(data) for n in needles):
                print(f'TROVATO «{w}» in {path.relative_to(root)}')
                found += 1
print('nessun riferimento trovato' if found == 0 else f'{found} riferimenti trovati')
sys.exit(1 if found else 0)
