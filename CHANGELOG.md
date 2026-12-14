# Changelog

## 3.1.0

- Settings page (⚙ Settings): language, profiles folder, saved paths, program folders, version.
- Saved profiles include a copy of the logo, so they work on another computer where the logo file is missing.
- «Export PDF appearance…»: a file with only header, logo, texts, column names, colours and PDF options, to apply to any database.
- Profiles can be opened and saved with no database open: the PDF options apply at once, the rest when a database is opened.

## 3.0.1

- Fix: changed cells were not highlighted when the snapshots of the original data had been saved by the previous version of the program. Those snapshots (and the manual highlighting choices) are now imported from the old hidden folder next to the database, also while some colleagues still use the old version.

## 3.0.0 — first public release

- Cross-platform: Windows and Linux (Avalonia user interface), single self-contained executable.
- English and Italian user interface, manual and PDF texts.
- Built-in help with complete manual, pictures and troubleshooting linked to error messages; PDF manual with table of contents and bookmarks.
- Built-in reader for Access `.mdb`/`.accdb` files (no drivers), read-only.
- Category filters, conditions on dates and texts, free search, sorting, grouping.
- Similar values and hand-written equivalences (experimental), with suggestions for typos.
- Highlighting of new and changed rows from a history of snapshots or from a date column; manual highlighting.
- History shared next to the database, safe for several computers (lock file, atomic writes); optional background service.
- Fully customisable PDF: logo, header, value from the data, every printed text, column names and colours; AES-256 protection.
- Profiles, saved paths, command line for scheduled jobs.
- Windows MSI installer, Linux package with desktop entry, GitHub Actions build and release.
