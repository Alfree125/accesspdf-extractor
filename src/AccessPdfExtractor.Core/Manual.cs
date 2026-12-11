// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Manuale: lettura del testo (Markdown semplice) e creazione del PDF con copertina, indice, segnalibri e immagini.
// Sintassi usata nei file docs/manual/*.md:
//   # Capitolo {#id}   ## Sezione {#id}   ### Sottosezione {#id}      (l'id è facoltativo)
//   paragrafi, - elenchi puntati, 1. elenchi numerati, > nota, ``` codice ```, ![didascalia](immagine.png)
//   → [testo](#id)  collegamento a un'altra parte del manuale
//   in linea: **grassetto**, `codice`
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace AccessPdfExtractor;

public enum BlockKind { Heading, Paragraph, Bullets, Numbered, Image, Note, Code, Link }

public sealed class ManualBlock
{
    public BlockKind Kind;
    public int Level;
    public string Text = "", Id = "", Target = "";
    public List<string> Items = new();
}

public static class ManualDoc
{
    static readonly Regex HeadingRe = new(@"^(#{1,3})\s+(.*?)(?:\s*\{#([\w-]+)\})?\s*$");
    static readonly Regex ImageRe = new(@"^!\[(.*?)\]\((.*?)\)\s*$");
    static readonly Regex LinkRe = new(@"^→\s*\[(.*?)\]\(#([\w-]+)\)\s*$");
    static readonly Regex NumRe = new(@"^\d+\.\s+(.*)$");

    public static List<ManualBlock> Parse(string md)
    {
        var blocks = new List<ManualBlock>();
        var lines = md.Replace("\r", "").Split('\n');
        var para = new List<string>();
        void Flush() { if (para.Count > 0) { blocks.Add(new ManualBlock { Kind = BlockKind.Paragraph, Text = string.Join(" ", para) }); para.Clear(); } }
        for (int i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var l = raw.Trim();
            if (l.StartsWith("<!--")) { while (i < lines.Length && !lines[i].Contains("-->")) i++; continue; }
            if (l == "") { Flush(); continue; }
            Match m;
            if ((m = HeadingRe.Match(l)).Success)
            {
                Flush();
                var text = m.Groups[2].Value;
                blocks.Add(new ManualBlock { Kind = BlockKind.Heading, Level = m.Groups[1].Value.Length, Text = text, Id = m.Groups[3].Success ? m.Groups[3].Value : Slug(text) });
            }
            else if ((m = ImageRe.Match(l)).Success) { Flush(); blocks.Add(new ManualBlock { Kind = BlockKind.Image, Text = m.Groups[1].Value, Target = m.Groups[2].Value }); }
            else if ((m = LinkRe.Match(l)).Success) { Flush(); blocks.Add(new ManualBlock { Kind = BlockKind.Link, Text = m.Groups[1].Value, Target = m.Groups[2].Value }); }
            else if (l.StartsWith("```"))
            {
                Flush();
                var code = new List<string>();
                for (i++; i < lines.Length && !lines[i].TrimStart().StartsWith("```"); i++) code.Add(lines[i].TrimEnd());
                blocks.Add(new ManualBlock { Kind = BlockKind.Code, Items = code });
            }
            else if (l.StartsWith("> "))
            {
                Flush();
                var note = new List<string> { l[2..] };
                while (i + 1 < lines.Length && lines[i + 1].Trim().StartsWith(">")) note.Add(lines[++i].Trim().TrimStart('>').Trim());
                blocks.Add(new ManualBlock { Kind = BlockKind.Note, Text = string.Join(" ", note) });
            }
            else if (l.StartsWith("- ") || NumRe.IsMatch(l))
            {
                Flush();
                bool numbered = !l.StartsWith("- ");
                var b = new ManualBlock { Kind = numbered ? BlockKind.Numbered : BlockKind.Bullets };
                for (; i < lines.Length; i++)
                {
                    var t = lines[i].Trim();
                    if (numbered ? NumRe.Match(t) is { Success: true } nm : t.StartsWith("- "))
                        b.Items.Add(numbered ? NumRe.Match(t).Groups[1].Value : t[2..]);
                    else if (t != "" && lines[i].StartsWith("  ") && b.Items.Count > 0) b.Items[^1] += " " + t;   // riga che continua la voce
                    else { i--; break; }
                }
                blocks.Add(b);
            }
            else para.Add(l);
        }
        Flush();
        return blocks;
    }

    public static string Slug(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s.ToLowerInvariant().Normalize(NormalizationForm.FormKD))
        {
            if (char.IsLetterOrDigit(ch) && ch < 128) sb.Append(ch);
            else if ((ch == ' ' || ch == '-') && sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        return sb.ToString().Trim('-');
    }

    public enum Run { Plain, Bold, Italic, Code }

    /// Parti di testo in linea: **grassetto**, *corsivo*, `codice`, \* asterisco vero, il resto normale.
    public static List<(Run Kind, string Text)> Inlines(string text)
    {
        var outp = new List<(Run, string)>();
        foreach (Match m in Regex.Matches(text, @"\\\*|\*\*(.+?)\*\*|\*([^*\s][^*]*?)\*|`([^`]+)`|([^*`\\]+|[*`\\])"))
        {
            if (m.Value == @"\*") outp.Add((Run.Plain, "*"));
            else if (m.Groups[1].Success) outp.Add((Run.Bold, Unescape(m.Groups[1].Value)));
            else if (m.Groups[2].Success) outp.Add((Run.Italic, Unescape(m.Groups[2].Value)));
            else if (m.Groups[3].Success) outp.Add((Run.Code, m.Groups[3].Value));
            else outp.Add((Run.Plain, m.Groups[4].Value));
        }
        // parti normali consecutive unite, così il testo va a capo correttamente
        var merged = new List<(Run Kind, string Text)>();
        foreach (var r in outp)
            if (merged.Count > 0 && merged[^1].Kind == r.Item1 && r.Item1 == Run.Plain) merged[^1] = (Run.Plain, merged[^1].Text + r.Item2);
            else merged.Add(r);
        return merged;
    }

    static string Unescape(string s) => s.Replace(@"\*", "*");
}

/// PDF del manuale.
public static class ManualPdf
{
    const double Mm = 72.0 / 25.4;
    const double PageW = 595.28, PageH = 841.89, Left = 22 * Mm, Right = 22 * Mm, Top = 24 * Mm, Bottom = 22 * Mm;
    static readonly XColor Accent = XColor.FromArgb(0x1F, 0x3B, 0x5C), Grey = XColor.FromArgb(0x55, 0x60, 0x6B),
        NoteBg = XColor.FromArgb(0xEE, 0xF3, 0xF9), CodeBg = XColor.FromArgb(0xF3, 0xF4, 0xF6), Rule = XColor.FromArgb(0xC9, 0xD1, 0xDA);

    /// Crea il PDF. image(nome) restituisce i byte di un'immagine (o null). cover: immagine per la copertina (facoltativa).
    public static byte[] Build(List<ManualBlock> blocks, Func<string, byte[]> image, string lang, string cover = "finestra-principale.png")
    {
        PdfFonts.Ensure();
        var m = new PdfExport.Measurer();
        var headings = blocks.Where(b => b.Kind == BlockKind.Heading && b.Level <= 2).ToList();
        // 1° passaggio: impagina senza disegnare, per sapere a che pagina sta ogni titolo
        var dry = new Pass(null, m, image, blocks);
        dry.Run(0);
        int tocLines = headings.Count;
        int tocPages = Math.Max(1, (int)Math.Ceiling(tocLines * 17.0 / (PageH - Top - Bottom - 50)));
        int firstContent = 1 + tocPages;                                   // pagina 0 = copertina

        var doc = new PdfDocument();
        doc.Info.Title = $"{K.AppName} – {Loc.T("Manuale d'uso")}";
        doc.Info.Author = K.AppName;
        doc.Info.Creator = $"{K.AppName} {K.AppVersion}";
        for (int i = 0; i < firstContent + dry.Pages; i++) doc.AddPage().Size = PdfSharp.PageSize.A4;

        DrawCover(doc.Pages[0], m, image(cover));
        var real = new Pass(doc, m, image, blocks);
        real.Run(firstContent);
        DrawToc(doc, m, headings, real.HeadingPage, tocPages);

        // segnalibri: capitoli e sezioni
        PdfOutline chapter = null;
        foreach (var h in headings)
        {
            var page = doc.Pages[real.HeadingPage[h]];
            if (h.Level == 1) chapter = doc.Outlines.Add(h.Text, page, true);
            else if (chapter != null) chapter.Outlines.Add(h.Text, page, false);
        }
        // intestazione e piè di pagina
        for (int p = firstContent; p < doc.PageCount; p++)
        {
            using var g = XGraphics.FromPdfPage(doc.Pages[p], XGraphicsPdfPageOptions.Append);
            var title = real.ChapterOfPage.GetValueOrDefault(p, "");
            g.DrawString(PdfExport.Ellipsize(m, title, 8, XFontStyleEx.Regular, PageW - Left - Right - 100), PdfExport.F(8), new XSolidBrush(Grey), Left, 13 * Mm, XStringFormats.BaseLineLeft);
            g.DrawString(K.AppName, PdfExport.F(8, XFontStyleEx.Bold), new XSolidBrush(Accent), PageW - Right, 13 * Mm, XStringFormats.BaseLineRight);
            g.DrawLine(new XPen(Rule, 0.5), Left, 15 * Mm, PageW - Right, 15 * Mm);
            g.DrawString(Loc.F("Pagina {0}", p + 1), PdfExport.F(8), new XSolidBrush(Grey), PageW / 2, PageH - 11 * Mm, XStringFormats.BaseLineCenter);
        }
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    static void DrawCover(PdfPage page, PdfExport.Measurer m, byte[] coverImage)
    {
        using var g = XGraphics.FromPdfPage(page);
        g.DrawRectangle(new XSolidBrush(Accent), 0, 0, PageW, 95 * Mm);
        g.DrawString(K.AppName, PdfExport.F(34, XFontStyleEx.Bold), XBrushes.White, Left, 48 * Mm, XStringFormats.BaseLineLeft);
        g.DrawString(Loc.T("Manuale d'uso"), PdfExport.F(18), XBrushes.White, Left, 62 * Mm, XStringFormats.BaseLineLeft);
        g.DrawString(Loc.F("Versione {0} – {1:dd/MM/yyyy}", K.AppVersion, DateTime.Today), PdfExport.F(11), XBrushes.White, Left, 76 * Mm, XStringFormats.BaseLineLeft);
        double y = 110 * Mm;
        foreach (var line in PdfExport.Wrap(m, new[] { (Loc.T("Estrazione filtrata da database Microsoft Access (.mdb/.accdb) a PDF protetto, per Windows e Linux: filtri, valori simili, evidenziazione delle novità, storico condiviso tra più computer."), XFontStyleEx.Regular) }, 12, PageW - Left - Right))
        {
            PdfExport.DrawLine(g, m, line, Left, y, 12, new XSolidBrush(Grey));
            y += 17;
        }
        if (coverImage != null)
        {
            using var img = XImage.FromStream(new MemoryStream(coverImage));
            double w = PageW - Left - Right, h = w * img.PixelHeight / Math.Max(1, img.PixelWidth);
            double maxH = PageH - y - 45 * Mm;
            if (h > maxH) { w *= maxH / h; h = maxH; }
            double x = (PageW - w) / 2;
            y += 12;
            g.DrawImage(img, x, y, w, h);
            g.DrawRectangle(new XPen(Rule, 0.6), x, y, w, h);
        }
        g.DrawString(K.RepoUrl, PdfExport.F(9), new XSolidBrush(Grey), Left, PageH - 25 * Mm, XStringFormats.BaseLineLeft);
        g.DrawString(Loc.T("Software libero distribuito con licenza GNU GPL versione 3."), PdfExport.F(9), new XSolidBrush(Grey), Left, PageH - 19 * Mm, XStringFormats.BaseLineLeft);
    }

    static void DrawToc(PdfDocument doc, PdfExport.Measurer m, List<ManualBlock> headings, Dictionary<ManualBlock, int> pageOf, int tocPages)
    {
        int p = 1;
        var g = XGraphics.FromPdfPage(doc.Pages[p]);
        double y = Top;
        g.DrawString(Loc.T("Indice"), PdfExport.F(22, XFontStyleEx.Bold), new XSolidBrush(Accent), Left, y + 18, XStringFormats.BaseLineLeft);
        y += 42;
        foreach (var h in headings)
        {
            if (y > PageH - Bottom - 17)
            {
                g.Dispose();
                g = XGraphics.FromPdfPage(doc.Pages[Math.Min(++p, tocPages)]);
                y = Top;
            }
            bool chapter = h.Level == 1;
            double size = chapter ? 11 : 10, indent = chapter ? 0 : 14;
            if (chapter) y += 4;
            var st = chapter ? XFontStyleEx.Bold : XFontStyleEx.Regular;
            var num = (pageOf[h] + 1).ToString();
            double numW = m.W(num, size, st), avail = PageW - Left - Right - indent - numW - 10;
            var text = PdfExport.Ellipsize(m, h.Text, size, st, avail);
            var brush = new XSolidBrush(chapter ? Accent : XColors.Black);
            g.DrawString(text, PdfExport.F(size, st), brush, Left + indent, y + size, XStringFormats.BaseLineLeft);
            g.DrawString(num, PdfExport.F(size, st), brush, PageW - Right, y + size, XStringFormats.BaseLineRight);
            // puntini tra titolo e numero
            double dotsFrom = Left + indent + m.W(text, size, st) + 4, dotsTo = PageW - Right - numW - 4;
            for (double x = dotsFrom; x < dotsTo; x += 4) g.DrawString(".", PdfExport.F(size), new XSolidBrush(Grey), x, y + size, XStringFormats.BaseLineLeft);
            // area cliccabile: porta alla pagina del titolo (coordinate PDF con origine in basso)
            doc.Pages[p].AddDocumentLink(new PdfRectangle(new XRect(Left, PageH - (y + size + 4), PageW - Left - Right, size + 6)), pageOf[h] + 1);
            y += chapter ? 18 : 16;
        }
        g.Dispose();
    }

    /// Un passaggio di impaginazione: con doc == null misura soltanto.
    sealed class Pass
    {
        readonly PdfDocument _doc;
        readonly PdfExport.Measurer _m;
        readonly Func<string, byte[]> _image;
        readonly List<ManualBlock> _blocks;
        XGraphics _g;
        int _page = -1, _first;
        double _y;
        string _chapter = "";
        public int Pages => _page - _first + 1;
        public readonly Dictionary<ManualBlock, int> HeadingPage = new();
        public readonly Dictionary<int, string> ChapterOfPage = new();
        const double W = PageW - Left - Right;

        public Pass(PdfDocument doc, PdfExport.Measurer m, Func<string, byte[]> image, List<ManualBlock> blocks) { _doc = doc; _m = m; _image = image; _blocks = blocks; }

        void NewPage()
        {
            _g?.Dispose();
            _g = null;
            _page++;
            if (_doc != null) _g = XGraphics.FromPdfPage(_doc.Pages[_page]);
            ChapterOfPage[_page] = _chapter;
            _y = Top;
        }

        void Need(double h) { if (_y + h > PageH - Bottom) NewPage(); }

        public void Run(int firstPage)
        {
            _first = firstPage;
            _page = firstPage - 1;
            foreach (var b in _blocks)
            {
                switch (b.Kind)
                {
                    case BlockKind.Heading: Heading(b); break;
                    case BlockKind.Paragraph: Paragraph(b.Text, Left, W, 10.5, 15); _y += 5; break;
                    case BlockKind.Bullets:
                    case BlockKind.Numbered: List(b); break;
                    case BlockKind.Note: Note(b.Text); break;
                    case BlockKind.Code: Code(b.Items); break;
                    case BlockKind.Image: Image(b); break;
                    case BlockKind.Link: Paragraph("→ " + b.Text, Left, W, 10, 14, XColor.FromArgb(0x0B, 0x53, 0x94)); _y += 3; break;
                }
            }
            _g?.Dispose();
        }

        static IEnumerable<(string, XFontStyleEx)> Runs(string text) =>
            ManualDoc.Inlines(text).Select(r => (r.Text, r.Kind switch
            {
                ManualDoc.Run.Plain => XFontStyleEx.Regular,
                ManualDoc.Run.Italic => XFontStyleEx.Italic,
                _ => XFontStyleEx.Bold,
            }));

        void Paragraph(string text, double x, double width, double size, double lead, XColor? color = null)
        {
            var brush = new XSolidBrush(color ?? XColors.Black);
            foreach (var line in PdfExport.Wrap(_m, Runs(text), size, width))
            {
                Need(lead);
                if (_g != null) PdfExport.DrawLine(_g, _m, line, x, _y + size * 0.95, size, brush);
                _y += lead;
            }
        }

        void Heading(ManualBlock b)
        {
            if (b.Level == 1)
            {
                _chapter = b.Text;
                NewPage();
                HeadingPage[b] = _page;
                ChapterOfPage[_page] = _chapter;
                if (_g != null)
                {
                    _g.DrawRectangle(new XSolidBrush(Accent), Left, _y, 5, 26);
                    _g.DrawString(b.Text, PdfExport.F(20, XFontStyleEx.Bold), new XSolidBrush(Accent), Left + 14, _y + 20, XStringFormats.BaseLineLeft);
                }
                _y += 42;
                return;
            }
            double size = b.Level == 2 ? 14 : 11.5;
            Need(size * 2 + 40);                                  // il titolo non resta da solo in fondo alla pagina
            _y += b.Level == 2 ? 10 : 6;
            HeadingPage[b] = _page;
            if (_g != null) _g.DrawString(b.Text, PdfExport.F(size, XFontStyleEx.Bold), new XSolidBrush(b.Level == 2 ? Accent : XColors.Black), Left, _y + size, XStringFormats.BaseLineLeft);
            _y += size + 8;
            if (b.Level == 2 && _g != null) _g.DrawLine(new XPen(Rule, 0.5), Left, _y - 4, PageW - Right, _y - 4);
        }

        void List(ManualBlock b)
        {
            for (int i = 0; i < b.Items.Count; i++)
            {
                var mark = b.Kind == BlockKind.Numbered ? $"{i + 1}." : "•";
                Need(15);
                if (_g != null) _g.DrawString(mark, PdfExport.F(10.5, b.Kind == BlockKind.Numbered ? XFontStyleEx.Bold : XFontStyleEx.Regular), new XSolidBrush(Accent), Left + 6, _y + 10, XStringFormats.BaseLineLeft);
                Paragraph(b.Items[i], Left + 22, W - 22, 10.5, 15);
                _y += 2;
            }
            _y += 4;
        }

        void Note(string text)
        {
            var lines = PdfExport.Wrap(_m, Runs(text), 10, W - 28);
            double h = lines.Count * 14 + 14;
            Need(Math.Min(h, PageH - Top - Bottom));
            if (_g != null)
            {
                _g.DrawRectangle(new XSolidBrush(NoteBg), Left, _y, W, h);
                _g.DrawRectangle(new XSolidBrush(Accent), Left, _y, 3.5, h);
            }
            double y = _y + 7;
            foreach (var line in lines)
            {
                if (_g != null) PdfExport.DrawLine(_g, _m, line, Left + 16, y + 9.5, 10, new XSolidBrush(XColor.FromArgb(0x22, 0x2B, 0x35)));
                y += 14;
            }
            _y += h + 8;
        }

        void Code(List<string> lines)
        {
            const double size = 8.6, lead = 12;
            var font = new XFont(PdfFonts.Mono, size, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
            // le righe lunghe vanno a capo a una larghezza fissa in caratteri (carattere a spaziatura fissa)
            int maxChars = (int)((W - 16) / (size * 0.6));
            var wrapped = lines.SelectMany(l => l.Length <= maxChars ? new[] { l } : Enumerable.Range(0, (l.Length + maxChars - 1) / maxChars).Select(k => (k == 0 ? "" : "  ") + l.Substring(k * maxChars, Math.Min(maxChars, l.Length - k * maxChars)))).ToList();
            double h = wrapped.Count * lead + 12;
            Need(Math.Min(h, PageH - Top - Bottom));
            if (_g != null) _g.DrawRectangle(new XSolidBrush(CodeBg), Left, _y, W, h);
            double y = _y + 6;
            foreach (var l in wrapped)
            {
                if (_g != null) _g.DrawString(l, font, XBrushes.Black, Left + 8, y + size, XStringFormats.BaseLineLeft);
                y += lead;
            }
            _y += h + 8;
        }

        void Image(ManualBlock b)
        {
            var bytes = _image(b.Target);
            if (bytes == null) { Paragraph($"[{b.Target}]", Left, W, 9, 12, Grey); return; }
            using var img = XImage.FromStream(new MemoryStream(bytes));
            double w = Math.Min(W, img.PixelWidth * 0.75);       // schermate a 96 dpi: 1 pixel = 0,75 punti, senza ingrandire
            double h = w * img.PixelHeight / Math.Max(1, img.PixelWidth);
            double maxH = (PageH - Top - Bottom) * 0.62;
            if (h > maxH) { w *= maxH / h; h = maxH; }
            var captionLines = b.Text != "" ? PdfExport.Wrap(_m, new[] { (b.Text, XFontStyleEx.Italic) }, 9, W) : new();
            Need(h + 14 + captionLines.Count * 12);
            double x = Left + (W - w) / 2;
            if (_g != null)
            {
                _g.DrawImage(img, x, _y, w, h);
                _g.DrawRectangle(new XPen(Rule, 0.6), x, _y, w, h);
            }
            _y += h + 5;
            foreach (var line in captionLines)
            {
                double lw = line.Sum(t => _m.W(t.Text, 9, t.Style) + (t.SpaceBefore ? _m.W(" ", 9, XFontStyleEx.Regular) : 0));
                if (_g != null) PdfExport.DrawLine(_g, _m, line, Left + (W - lw) / 2, _y + 9, 9, new XSolidBrush(Grey));
                _y += 12;
            }
            _y += 8;
        }
    }
}
