#!/usr/bin/env python3
# Facoltativo, per chi aggiorna il manuale: trasforma i PDF di esempio creati da tools/DocsGenerator
# (docs/images/<lingua>/pdf-esempio.pdf) nell'immagine pdf-esempio.png usata dal manuale, poi cancella i PDF.
# Optional, for maintainers: renders docs/images/<lang>/pdf-esempio.pdf to pdf-esempio.png. Needs: pip install pymupdf
import pathlib
import pymupdf

root = pathlib.Path(__file__).resolve().parent.parent
for lang in ("it", "en"):
    pdf = root / "docs" / "images" / lang / "pdf-esempio.pdf"
    if not pdf.exists():
        continue
    doc = pymupdf.open(pdf)
    doc.authenticate("")                                   # cifrato senza password di apertura
    page = doc[0]
    clip = pymupdf.Rect(0, 0, page.rect.width, page.rect.height * 0.62)
    page.get_pixmap(dpi=110, clip=clip).save(pdf.with_suffix(".png"))
    doc.close()
    pdf.unlink()
    print("ok", pdf.with_suffix(".png"))
