# Contributing

Thank you for your interest! Bug reports, translations and pull requests are welcome.

## Before you start

- Requirements: [.NET SDK 10](https://dotnet.microsoft.com/download). Python 3 is optional (translation check, manual picture of the sample PDF).
- Run the tests: `dotnet run --project tests/AccessPdfExtractor.Tests -c Release` — they must all pass on Windows and Linux.
- **Never attach real databases or personal data** to issues or pull requests: reproduce problems with the databases in `samples/` or with a test database (`samples/make-samples.ps1` shows how to create one on Windows).

## Code

- `src/AccessPdfExtractor.Core` must stay free of user-interface code and of unguarded Windows-only APIs (the build treats analyzer warning CA1416 as an error).
- Keep changes small and focused; add a check to `tests/AccessPdfExtractor.Tests/Tests.cs` for new logic.
- Comments may be in Italian or English.

## Translations

- User-visible strings in the code are Italian and wrapped in `Loc.T("…")`, `Loc.F("…", args)` or `Loc.N(n, "…", "…")` with a single string literal.
- Add the English text to `src/AccessPdfExtractor.Core/Strings.cs` (same key, exactly as written in the code).
- `python tools/extract-strings.py` lists missing translations; an automated test does the same.
- Defaults of the texts printed in the PDF are in `src/AccessPdfExtractor.Core/PdfTexts.cs` (Italian and English).

## Manual

- Sources: `docs/manual/it.md` and `docs/manual/en.md` (same section ids in both, see the syntax at the top of `src/AccessPdfExtractor.Core/Manual.cs`).
- Pictures and PDF manuals: `dotnet run --project tools/DocsGenerator -c Release` (renders the real user interface headlessly with the sample databases; personal paths, user and computer names are replaced by generic ones), then optionally `python tools/render-pdf-preview.py` (needs `pip install pymupdf`) for the sample PDF picture.

## Releases

Update `<Version>` in `Directory.Build.props` and `CHANGELOG.md`, then push a tag `vX.Y.Z`: GitHub Actions builds the Windows and Linux packages and publishes the release.
