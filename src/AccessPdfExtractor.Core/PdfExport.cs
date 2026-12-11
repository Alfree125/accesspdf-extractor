// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Generazione del PDF protetto (non modificabile), con intestazione personalizzabile.
using System.Security.Cryptography;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Security;

namespace AccessPdfExtractor;

public static class PdfExport
{
    const double Mm = 72.0 / 25.4;
    const double MarginX = 12 * Mm, MarginBottom = 15 * Mm, CellPad = 2.5;
    const double LogoHeight = 15 * Mm, LogoMaxWidth = 50 * Mm;
    const string FontName = PdfFonts.Sans;

    static readonly XColor GridColor = XColor.FromArgb(0x9A, 0xA5, 0xB1);
    static readonly XColor Grey = XColor.FromArgb(0x4A, 0x55, 0x60);
    static readonly XColor InfoColor = XColor.FromArgb(0x33, 0x3B, 0x44);

    static XColor Col(PdfOptions o, string key) { var (r, g, b) = PdfTexts.Color(o, key); return XColor.FromArgb(r, g, b); }

    static void EnsureFonts() => PdfFonts.Ensure();

    static readonly XPdfFontOptions FontOpts = new(PdfFontEncoding.Unicode);
    static readonly Dictionary<(double, XFontStyleEx), XFont> Fonts = new();

    internal static XFont F(double size, XFontStyleEx style = XFontStyleEx.Regular)
    {
        lock (Fonts)
        {
            if (!Fonts.TryGetValue((size, style), out var f)) Fonts[(size, style)] = f = new XFont(FontName, size, style, FontOpts);
            return f;
        }
    }

    // ---------------------------------------------------------------------
    // Misura del testo (larghezze a corpo 10, poi scalate: la larghezza è proporzionale al corpo)
    // ---------------------------------------------------------------------
    internal sealed class Measurer
    {
        readonly XGraphics _g = XGraphics.CreateMeasureContext(new XSize(4000, 4000), XGraphicsUnit.Point, XPageDirection.Downwards);
        readonly Dictionary<(string, XFontStyleEx), double> _cache = new();

        public double W10(string s, XFontStyleEx st)
        {
            if (s.Length == 0) return 0;
            if (!_cache.TryGetValue((s, st), out var w))
            {
                w = _g.MeasureString(s, F(10, st)).Width;
                if (_cache.Count < 200_000) _cache[(s, st)] = w;
            }
            return w;
        }

        public double W(string s, double size, XFontStyleEx st) => W10(s, st) * size / 10;
        public double TextW10(string t, XFontStyleEx st) => t.Split('\n').Select(l => W10(l, st)).DefaultIfEmpty(0).Max();
        public double LongestWord10(string t, XFontStyleEx st) =>
            t.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(w => W10(w, st)).DefaultIfEmpty(0).Max();
    }

    // ---------------------------------------------------------------------
    // Calcolo larghezze colonne
    // ---------------------------------------------------------------------
    static double[] FitWidths(double[] natural, double[] minimum, double avail)
    {
        int n = natural.Length;
        double total = natural.Sum();
        if (total <= avail) return natural.Select(x => x + (avail - total) * x / total).ToArray();
        double lo = 0, hi = natural.Max();
        for (int it = 0; it < 40; it++)                    // ricerca del "tetto" per le colonne più larghe
        {
            double c = (lo + hi) / 2;
            if (Enumerable.Range(0, n).Sum(i => Math.Max(minimum[i], Math.Min(natural[i], c))) > avail) hi = c; else lo = c;
        }
        var widths = Enumerable.Range(0, n).Select(i => Math.Max(minimum[i], Math.Min(natural[i], lo))).ToArray();
        if (widths.Sum() > avail)
        {
            // Troppe colonne: si restringono per prime quelle con il minimo più grande, senza scendere sotto ~10 mm.
            var floor = natural.Select(x => Math.Min(x, 10 * Mm)).ToArray();
            lo = 0; hi = widths.Max();
            for (int it = 0; it < 40; it++)
            {
                double c = (lo + hi) / 2;
                if (Enumerable.Range(0, n).Sum(i => Math.Max(floor[i], Math.Min(widths[i], c))) > avail) hi = c; else lo = c;
            }
            widths = Enumerable.Range(0, n).Select(i => Math.Max(floor[i], Math.Min(widths[i], lo))).ToArray();
            double s = widths.Sum();
            if (s > avail) widths = widths.Select(w => w * avail / s).ToArray();   // ultima risorsa
        }
        return widths;
    }

    static (XSize page, double size, double[] widths) ChooseLayout(Measurer m, string[] header, List<string[]> rows,
                                                                   string orientation, double fontSize)
    {
        var sample = rows.Count <= 3000 ? rows : rows.GetRange(0, 3000);
        int n = header.Length;
        double[] hw = new double[n], hword = new double[n], cw = new double[n], word = new double[n];
        for (int j = 0; j < n; j++)
        {
            hw[j] = m.TextW10(header[j], XFontStyleEx.Bold);
            hword[j] = m.LongestWord10(header[j], XFontStyleEx.Bold);
            foreach (var r in sample)
            {
                cw[j] = Math.Max(cw[j], m.TextW10(r[j], XFontStyleEx.Regular));
                word[j] = Math.Max(word[j], m.LongestWord10(r[j], XFontStyleEx.Regular));
            }
        }
        var a4 = new XSize(595.28, 841.89);
        var land = new XSize(a4.Height, a4.Width);
        var pages = orientation == "verticale" ? new[] { a4 } : orientation == "orizzontale" ? new[] { land } : new[] { a4, land };
        var sizes = fontSize > 0 ? new[] { fontSize } : new[] { 9, 8.5, 8, 7.5, 7, 6.5 };
        (XSize, double, double[]) best = default;
        const double pad = 2 * CellPad + 1;
        foreach (var page in pages)
        {
            double avail = page.Width - 2 * MarginX;
            foreach (var size in sizes)
            {
                double k = size / 10;
                var natural = Enumerable.Range(0, n).Select(j => Math.Max(hw[j], cw[j]) * k + pad).ToArray();
                var minimum = Enumerable.Range(0, n).Select(j =>
                    Math.Min(natural[j], Math.Max(hword[j] * k + pad, Math.Min(word[j] * k + pad, 24 * Mm)))).ToArray();
                bool ok = minimum.Sum() <= avail && natural.Sum() <= avail * 1.6;
                best = (page, size, FitWidths(natural, minimum, avail));
                if (ok) return best;
            }
        }
        return best;
    }

    // ---------------------------------------------------------------------
    // Testo a capo automatico, anche con parti in grassetto
    // ---------------------------------------------------------------------
    internal record struct Tok(string Text, XFontStyleEx Style, bool SpaceBefore);

    internal static List<List<Tok>> Wrap(Measurer m, IEnumerable<(string text, XFontStyleEx style)> runs, double size, double width)
    {
        var lines = new List<List<Tok>> { new() };
        double x = 0, space = m.W(" ", size, XFontStyleEx.Regular);
        bool pendingSpace = false, prevEndsWithSpace = false;
        foreach (var (text, style) in runs)
        {
            var paras = text.Split('\n');
            for (int p = 0; p < paras.Length; p++)
            {
                if (p > 0) { lines.Add(new()); x = 0; pendingSpace = false; }
                var para = paras[p];
                // spazio tra una parte e la successiva solo se c'è nel testo (es. "grassetto:" resta attaccato)
                if (p == 0) pendingSpace = lines[^1].Count > 0 && (para.StartsWith(' ') || prevEndsWithSpace);
                else if (para.StartsWith(' ') && lines[^1].Count > 0) pendingSpace = true;
                var words = para.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (int wi = 0; wi < words.Length; wi++)
                {
                    var w = words[wi];
                    double ww = m.W(w, size, style);
                    bool sp = pendingSpace && lines[^1].Count > 0;
                    if (lines[^1].Count > 0 && x + (sp ? space : 0) + ww > width) { lines.Add(new()); x = 0; sp = false; }
                    while (ww > width && w.Length > 1)               // parola più larga della colonna: si spezza
                    {
                        int cut = w.Length - 1;
                        while (cut > 1 && m.W(w[..cut], size, style) > width) cut--;
                        if (lines[^1].Count > 0) { lines.Add(new()); x = 0; }
                        lines[^1].Add(new Tok(w[..cut], style, false));
                        lines.Add(new()); x = 0;
                        w = w[cut..]; ww = m.W(w, size, style); sp = false;
                    }
                    lines[^1].Add(new Tok(w, style, sp));
                    x += (sp ? space : 0) + ww;
                    pendingSpace = true;
                }
                if (para.EndsWith(' ')) pendingSpace = true;
            }
            prevEndsWithSpace = text.EndsWith(' ') || text.EndsWith('\n');
        }
        return lines;
    }

    internal static void DrawLine(XGraphics g, Measurer m, List<Tok> line, double x, double baseline, double size, XBrush brush)
    {
        double space = m.W(" ", size, XFontStyleEx.Regular);
        foreach (var t in line)
        {
            if (t.SpaceBefore) x += space;
            g.DrawString(t.Text, F(size, t.Style), brush, x, baseline, XStringFormats.BaseLineLeft);
            x += m.W(t.Text, size, t.Style);
        }
    }

    internal static string Ellipsize(Measurer m, string s, double size, XFontStyleEx st, double width)
    {
        if (m.W(s, size, st) <= width) return s;
        while (s.Length > 1 && m.W(s + "…", size, st) > width) s = s[..^1];
        return s.TrimEnd() + "…";
    }

    // ---------------------------------------------------------------------
    // Costruzione del documento
    // ---------------------------------------------------------------------
    sealed class Layout
    {
        public PdfDocument Doc;
        public XSize PageSize;
        public double ContentTop, ContentBottom;
        public XGraphics G;
        public double Y;

        public void NewPage()
        {
            G?.Dispose();
            var p = Doc.AddPage();
            p.Width = XUnit.FromPoint(PageSize.Width);
            p.Height = XUnit.FromPoint(PageSize.Height);
            G = XGraphics.FromPdfPage(p);
            Y = ContentTop;
        }

        public double Room => ContentBottom - Y;
    }

    /// Crea il PDF (non cifrato se protect = false). Restituisce (byte, record, pagine).
    public static (byte[] Pdf, int Count, int Pages) Build(Dataset ds, ExtractionSpec spec, Filterer filt = null,
                                                          DateTime? now = null, bool protect = true, Highlights hl = null)
    {
        EnsureFonts();
        filt ??= new Filterer(ds, spec.MergeSimilar, spec.Equivalences);
        var o = spec.Pdf;
        var nowT = now ?? DateTime.Now;
        string T(string key, params (string, object)[] v) => PdfTexts.Get(o, key, v);
        var Accent = Col(o, "titoli");
        var HeaderBg = Col(o, "intestazione_tabella");
        var ZebraBg = Col(o, "righe_alterne");
        var NewBg = Col(o, "nuove");
        var ChangedBg = Col(o, "modificate");
        var CellBg = Col(o, "caselle");
        var ManualBg = Col(o, "manuali");
        var m = new Measurer();
        string title = o.Title.Trim() != "" ? o.Title.Trim() : "Estrazione dati";

        var cols = spec.Columns.Where(ds.Columns.Contains).ToList();
        if (cols.Count == 0) cols = ds.Columns.ToList();
        var cidx = cols.Select(ds.ColIndex).ToArray();
        var indices = filt.FilterIndices(spec);
        if (spec.Highlight.Enabled)
        {
            hl ??= Highlights.Compute(ds, spec.Highlight, new HistoryStore(ds.Path, ds.Table), now ?? DateTime.Now);
            if (spec.Highlight.OnlyHighlighted) indices = indices.Where(hl.Has).ToList();
        }
        else hl = null;
        var groups = filt.Grouped(indices, spec);
        string groupCol = ds.Columns.Contains(spec.GroupBy) ? spec.GroupBy : "";

        var header = cols.Select(o.ColumnName).ToList();
        if (o.RowNumbers) header.Insert(0, T("colonna_numero"));
        var allRows = new List<string[]>();
        var allIdx = new List<int>();
        foreach (var (_, idxs) in groups)
            for (int n = 0; n < idxs.Count; n++)
            {
                var r = cidx.Select(j => Txt.FormatCell(ds.Rows[idxs[n]][j], o));
                // nel numero di riga una lettera ripete il colore (utile in bianco e nero): N nuova, M modificata, E a mano
                var mark = hl?.Get(idxs[n]) is { } rh ? T(rh.New ? "lettera_nuova" : rh.Manual ? "lettera_manuale" : "lettera_modificata") : "";
                allRows.Add((o.RowNumbers ? new[] { ((n + 1) + " " + mark).Trim() }.Concat(r) : r).ToArray());
                allIdx.Add(idxs[n]);
            }
        var layoutRows = allRows.Count > 0 ? allRows : new List<string[]> { header.Select(_ => "").ToArray() };
        var (pageSize, size, widths) = ChooseLayout(m, header.ToArray(), layoutRows, o.Orientation, o.FontSize);
        double leading = size * 1.22;
        double contentW = pageSize.Width - 2 * MarginX;

        // --- intestazione di pagina: logo + testo, titolo, valore da colonna ---
        XImage logo = null;
        if (o.LogoPath.Trim() != "")
        {
            try { logo = XImage.FromFile(o.LogoPath.Trim()); }
            catch (Exception e) { throw new InvalidOperationException(Loc.F("Impossibile leggere il logo:\n{0}\n\n{1}", o.LogoPath, e.Message)); }
        }
        var headerLines = o.HeaderText.Replace("\r", "").Split('\n').Select(s => s.TrimEnd()).Where(s => s != "").ToList();
        string headerValue = filt.HeaderValue(spec, indices);
        double top = 8 * Mm;
        double logoW = 0, logoH = 0;
        if (logo != null)
        {
            logoH = LogoHeight;
            logoW = logoH * logo.PixelWidth / Math.Max(1, logo.PixelHeight);
            if (logoW > LogoMaxWidth) { logoH *= LogoMaxWidth / logoW; logoW = LogoMaxWidth; }
        }
        double bandH = Math.Max(logoH, headerLines.Count * 11.5);
        double titleBase = bandH > 0 ? top + bandH + 3 * Mm + 8 : 12 * Mm;
        double valueBase = headerValue != "" ? titleBase + 12 : titleBase;
        double ruleY = valueBase + 2 * Mm;

        var doc = new PdfDocument();
        doc.Info.Title = title;
        doc.Info.Author = K.AppName;
        doc.Info.Creator = $"{K.AppName} {K.AppVersion}";
        if (o.ShowOrigin) doc.Info.Subject = $"Estrazione da {Path.GetFileName(ds.Path)} ({ds.Table})";

        var L = new Layout { Doc = doc, PageSize = pageSize, ContentTop = ruleY + 6 * Mm, ContentBottom = pageSize.Height - MarginBottom };
        L.NewPage();

        var accent = new XSolidBrush(Accent);
        var info = new XSolidBrush(InfoColor);
        var black = XBrushes.Black;

        void Paragraph(IEnumerable<(string, XFontStyleEx)> runs, double sz, double lead, XBrush brush)
        {
            foreach (var line in Wrap(m, runs, sz, contentW))
            {
                if (L.Room < lead) L.NewPage();
                DrawLine(L.G, m, line, MarginX, L.Y + sz * 0.95, sz, brush);
                L.Y += lead;
            }
        }

        Paragraph(new[] { (title, XFontStyleEx.Bold) }, 15, 19, accent);
        L.Y += 4;
        if (o.Notes.Trim() != "")
        {
            Paragraph(new[] { (o.Notes.Trim(), XFontStyleEx.Regular) }, 8.5, 11.5, info);
            L.Y += 3;
        }
        var infoLines = new List<(string, XFontStyleEx)[]>();
        // una riga del riepilogo: etichetta in grassetto + testo; se entrambi sono vuoti non si stampa
        void Info(string label, string value)
        {
            if (label.Trim() == "" && value.Trim() == "") return;
            infoLines.Add(new[] { (label, XFontStyleEx.Bold), ((label.Trim() == "" ? "" : " ") + value, XFontStyleEx.Regular) });
        }
        Info(T("record_etichetta"), o.ShowOrigin ? T("record_valore", ("n", indices.Count), ("totale", ds.Rows.Count))
                                                : T("record_valore_senza_origine", ("n", indices.Count)));
        if (o.ShowOrigin)
            Info(T("origine_etichetta"), T("origine_valore", ("file", Path.GetFileName(ds.Path)), ("tabella", ds.Table)));
        if (o.ShowFilters)
        {
            var fl = Describe.Filters(spec, filt);
            Info(T("filtri_etichetta"), fl.Count > 0 ? string.Join("; ", fl) : T("filtri_nessuno"));
            if (spec.Sort.Count > 0)
                Info(T("ordinamento_etichetta"), string.Join(", ", spec.Sort.Select(s => o.ColumnName(s.Field) + (s.Descending ? " " + T("decrescente") : ""))));
        }
        if (hl != null && o.ShowOrigin)
            foreach (var i in hl.Info) Info(T("novita_etichetta"), i);
        foreach (var line in infoLines) Paragraph(line, 8.5, 11.5, info);
        if (hl != null) Legend();
        L.Y += 6;

        // legenda dei colori, con il numero di righe di ogni tipo
        void Legend()
        {
            var items = new List<(XColor c, string t)>();
            if (spec.Highlight.NewRows) items.Add((NewBg, T("legenda_nuove", ("lettera", T("lettera_nuova")), ("n", hl.NewCount))));
            if (spec.Highlight.ChangedRows) items.Add((ChangedBg, T("legenda_modificate", ("lettera", T("lettera_modificata")), ("n", hl.ChangedCount))));
            if (spec.Highlight.ChangedCells) items.Add((CellBg, T("legenda_caselle")));
            if (spec.Highlight.Manual && hl.ManualCount > 0) items.Add((ManualBg, T("legenda_manuali", ("lettera", T("lettera_manuale")), ("n", hl.ManualCount))));
            items = items.Where(i => i.t.Trim() != "").ToList();
            var lab = T("legenda_titolo", ("dal", hl.Since.ToString("dd/MM/yyyy")));
            if (items.Count == 0 && lab.Trim() == "") return;
            if (L.Room < 14) L.NewPage();
            double x = MarginX, b = L.Y + 8.5 * 0.95;
            L.G.DrawString(lab, F(8.5, XFontStyleEx.Bold), info, x, b, XStringFormats.BaseLineLeft);
            x += m.W(lab, 8.5, XFontStyleEx.Bold) + 8;
            foreach (var (c, t) in items)
            {
                if (x + 20 + m.W(t, 8.5, XFontStyleEx.Regular) > MarginX + contentW) { L.Y += 13; x = MarginX; b = L.Y + 8.5 * 0.95; }
                L.G.DrawRectangle(new XPen(GridColor, 0.4), new XSolidBrush(c), x, b - 7.5, 16, 9);
                x += 20;
                L.G.DrawString(t, F(8.5), info, x, b, XStringFormats.BaseLineLeft);
                x += m.W(t, 8.5, XFontStyleEx.Regular) + 12;
            }
            L.Y += 13;
        }

        if (indices.Count == 0 && T("nessun_record").Trim() != "")
            Paragraph(new[] { (T("nessun_record"), XFontStyleEx.Italic) }, 8.5, 11.5, info);

        // --- tabelle ---
        var gridPen = new XPen(GridColor, 0.25);
        var accentPen = new XPen(Accent, 0.8);
        var headerBrush = new XSolidBrush(HeaderBg);
        var zebraBrush = new XSolidBrush(ZebraBg);
        const double padTop = 1.6, padBottom = 2.2;

        List<List<Tok>>[] WrapRow(IList<string> cells, XFontStyleEx st) =>
            cells.Select((c, j) => Wrap(m, new[] { (c, st) }, size, widths[j] - 2 * CellPad)).ToArray();
        double RowH(List<List<Tok>>[] wrapped) => padTop + padBottom + wrapped.Max(c => c.Count) * leading;

        var headWrapped = WrapRow(header, XFontStyleEx.Bold);
        double headH = RowH(headWrapped);

        var newBrush = new XSolidBrush(NewBg);
        var changedBrush = new XSolidBrush(ChangedBg);
        var cellBrush = new XSolidBrush(CellBg);
        var manualBrush = new XSolidBrush(ManualBg);
        int firstDataCol = o.RowNumbers ? 1 : 0;

        XBrush RowBrush(RowHighlight rh, int k) =>
            rh == null ? (k % 2 == 1 ? zebraBrush : null)
            : rh.New ? newBrush : rh.Manual ? manualBrush : hl.ShowRowChanges && rh.Changed ? changedBrush : (k % 2 == 1 ? zebraBrush : null);

        void DrawRow(List<List<Tok>>[] wrapped, double h, XBrush bg, bool isHeader, RowHighlight rh = null)
        {
            double x = MarginX;
            for (int j = 0; j < wrapped.Length; j++)
            {
                var cellBg = rh != null && hl.ShowCellChanges && j >= firstDataCol && rh.OldValues.ContainsKey(cidx[j - firstDataCol]) ? cellBrush : bg;
                if (cellBg != null) L.G.DrawRectangle(cellBg, x, L.Y, widths[j], h);
                L.G.DrawRectangle(gridPen, x, L.Y, widths[j], h);
                double b = L.Y + padTop + size * 0.95;
                foreach (var line in wrapped[j]) { DrawLine(L.G, m, line, x + CellPad, b, size, black); b += leading; }
                x += widths[j];
            }
            if (isHeader) L.G.DrawLine(accentPen, MarginX, L.Y + h, MarginX + widths.Sum(), L.Y + h);
            L.Y += h;
        }

        int pos = 0;
        for (int gi = 0; gi < groups.Count; gi++)
        {
            var (label, idxs) = groups[gi];
            if (idxs.Count == 0) continue;
            var rows = allRows.GetRange(pos, idxs.Count);
            var rowIdx = allIdx.GetRange(pos, idxs.Count);
            pos += idxs.Count;
            var firstWrapped = WrapRow(rows[0], XFontStyleEx.Regular);
            if (groupCol != "")
            {
                if (gi > 0 && o.PageBreakGroups && L.Y > L.ContentTop) L.NewPage();
                else L.Y += 8;
                // il titolo del gruppo resta insieme all'intestazione e alla prima riga
                if (L.Room < 14 + 3 + headH + RowH(firstWrapped)) L.NewPage();
                var lab = Txt.ApplyCase(label, o.EffectiveCase);
                var groupTitle = T("gruppo", ("campo", o.ColumnName(groupCol)), ("valore", lab));
                L.G.DrawString(Ellipsize(m, groupTitle, 10.5, XFontStyleEx.Bold, contentW * 0.8), F(10.5, XFontStyleEx.Bold), accent,
                    MarginX, L.Y + 10.5 * 0.95, XStringFormats.BaseLineLeft);
                L.G.DrawString(T("gruppo_conteggio", ("n", idxs.Count)), F(8.5), new XSolidBrush(Grey),
                    MarginX + Math.Min(m.W(groupTitle + " ", 10.5, XFontStyleEx.Bold), contentW * 0.8 + 4), L.Y + 10.5 * 0.95, XStringFormats.BaseLineLeft);
                L.Y += 14 + 3;
            }
            else if (L.Room < headH + RowH(firstWrapped)) L.NewPage();

            DrawRow(headWrapped, headH, headerBrush, true);
            for (int k = 0; k < rows.Count; k++)
            {
                var wrapped = k == 0 ? firstWrapped : WrapRow(rows[k], XFontStyleEx.Regular);
                double h = RowH(wrapped);
                // shortcut: una riga più alta di un'intera pagina viene tagliata in fondo; non succede con dati normali
                if (L.Room < h && L.Y > L.ContentTop + headH + 1)
                {
                    L.NewPage();
                    DrawRow(headWrapped, headH, headerBrush, true);
                }
                var rh = hl?.Get(rowIdx[k]);
                DrawRow(wrapped, h, RowBrush(rh, k), false, rh);
            }
        }

        // --- intestazione e piè di pagina su ogni pagina ("Pagina X di Y") ---
        L.G.Dispose();
        int total = doc.PageCount;
        var greyBrush = new XSolidBrush(Grey);
        var accentLine = new XPen(Accent, 0.6);
        var thinLine = new XPen(Accent, 0.3);
        for (int p = 0; p < total; p++)
        {
            using var g = XGraphics.FromPdfPage(doc.Pages[p], XGraphicsPdfPageOptions.Append);
            double w = pageSize.Width, h = pageSize.Height;
            if (logo != null) g.DrawImage(logo, MarginX, top, logoW, logoH);
            double tx = MarginX + (logo != null ? logoW + 4 * Mm : 0);
            for (int i = 0; i < headerLines.Count; i++)
            {
                var st = i == 0 ? XFontStyleEx.Bold : XFontStyleEx.Regular;
                g.DrawString(Ellipsize(m, headerLines[i], 9, st, w - MarginX - tx), F(9, st), accent, tx, top + 9 + i * 11.5, XStringFormats.BaseLineLeft);
            }
            g.DrawString(Ellipsize(m, T("titolo_pagina", ("titolo", title)), 10, XFontStyleEx.Bold, w * 0.62), F(10, XFontStyleEx.Bold), accent, MarginX, titleBase, XStringFormats.BaseLineLeft);
            g.DrawString(T("generato", ("data", nowT.ToString("dd/MM/yyyy")), ("ora", nowT.ToString("HH:mm"))), F(8), greyBrush, w - MarginX, titleBase, XStringFormats.BaseLineRight);
            if (headerValue != "")
            {
                var lab = T("intestazione_campo", ("campo", o.ColumnName(o.HeaderField))) + " ";
                double lw = m.W(lab, 9, XFontStyleEx.Bold);
                g.DrawString(lab, F(9, XFontStyleEx.Bold), accent, MarginX, valueBase, XStringFormats.BaseLineLeft);
                g.DrawString(Ellipsize(m, headerValue, 9, XFontStyleEx.Regular, w - 2 * MarginX - lw), F(9), accent,
                    MarginX + lw, valueBase, XStringFormats.BaseLineLeft);
            }
            g.DrawLine(accentLine, MarginX, ruleY, w - MarginX, ruleY);
            g.DrawLine(thinLine, MarginX, h - 10 * Mm, w - MarginX, h - 10 * Mm);
            var foot = o.ShowOrigin ? T("piede_origine", ("programma", $"{K.AppName} {K.AppVersion}")) : T("piede");
            g.DrawString(Ellipsize(m, foot, 7.5, XFontStyleEx.Regular, w * 0.7), F(7.5), greyBrush, MarginX, h - 6.5 * Mm, XStringFormats.BaseLineLeft);
            g.DrawString(T("pagina", ("pagina", p + 1), ("pagine", total)), F(7.5), greyBrush, w - MarginX, h - 6.5 * Mm, XStringFormats.BaseLineRight);
        }

        if (protect) Protect(doc, o.AllowPrint, o.AllowCopy, o.OpenPassword);
        using var ms = new MemoryStream();
        doc.Save(ms);
        return (ms.ToArray(), indices.Count, total);
    }

    /// Cifra (AES-256) con password proprietario casuale e permessi ristretti.
    /// La password proprietario non viene salvata: nessuno può togliere le restrizioni con i normali lettori PDF.
    static void Protect(PdfDocument doc, bool allowPrint, bool allowCopy, string openPassword)
    {
        var s = doc.SecuritySettings;
        s.OwnerPassword = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        if (!string.IsNullOrEmpty(openPassword)) s.UserPassword = openPassword;
        doc.SecurityHandler.SetEncryptionToV5();
        s.PermitPrint = allowPrint;
        s.PermitFullQualityPrint = allowPrint;
        s.PermitExtractContent = allowCopy;
        s.PermitModifyDocument = false;
        s.PermitAnnotations = false;
        s.PermitFormsFill = false;
        s.PermitAssembleDocument = false;
    }

    /// Genera il PDF protetto in outPath (scrittura atomica). Restituisce (record, pagine).
    public static (int Count, int Pages) Export(Dataset ds, ExtractionSpec spec, string outPath, Filterer filt = null, Highlights hl = null)
    {
        var (pdf, count, pages) = Build(ds, spec, filt, hl: hl);
        var full = Path.GetFullPath(outPath);
        var tmp = Path.Combine(Path.GetDirectoryName(full)!, $".~{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(tmp, pdf);
            File.Move(tmp, full, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* il file temporaneo può mancare */ }
            throw;
        }
        return (count, pages);
    }
}
