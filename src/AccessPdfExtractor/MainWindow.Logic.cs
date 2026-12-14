// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Logica della finestra principale: database, profili, filtri, anteprima, generazione del PDF.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace AccessPdfExtractor;

public sealed partial class MainWindow
{
    internal static readonly string[] Orientations = { "auto", "verticale", "orizzontale" };

    // ================================================================== avvio e database
    async Task Startup()
    {
        _rules = _settings.List("equivalences");
        RefreshDbList();
        RefreshProfileList();
        var candidates = new List<string>();
        if (_settings.Str("last_db") != "") candidates.Add(_settings.Str("last_db"));
        candidates.AddRange(FixedDbPaths());
        try
        {
            candidates.AddRange(Directory.GetFiles(Settings.AppDir).Where(f =>
                f.EndsWith(".mdb", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".accdb", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f));
        }
        catch (IOException) { }
        var found = candidates.FirstOrDefault(File.Exists);
        if (found != null) await OpenDb(found, _settings.Str("last_table"));
    }

    internal async Task OpenDb(string path, string preferTable = null)
    {
        List<string> tables;
        try { tables = await Task.Run(() => Dataset.ListTables(path)); }
        catch (Exception e)
        {
            await Ui.Error(this, (e is MdbException or IOException ? Loc.T("Impossibile leggere il database:") : Loc.T("Errore imprevisto leggendo il database:")) + "\n\n" + e.Message, "problemi-database");
            RefreshDbList();
            return;
        }
        if (tables.Count == 0) { await Ui.Warn(this, Loc.T("Il database non contiene tabelle leggibili.")); RefreshDbList(); return; }
        path = Path.GetFullPath(path);
        _dbPath = path;
        RefreshDbList();
        _loading = true;
        _cbTable.ItemsSource = tables;
        _loading = false;
        _settings["last_db"] = path;
        var table = _pendingSpec?.Table is { Length: > 0 } pt && tables.Contains(pt) ? pt
            : preferTable != null && tables.Contains(preferTable) ? preferTable : tables[0];
        await LoadTable(table, _pendingSpec);
        _pendingSpec = null;
    }

    async Task ChooseDb()
    {
        var p = await Ui.OpenFile(this, Loc.T("Scegli il database Access"), _dbPath != "" ? Path.GetDirectoryName(_dbPath) : Settings.AppDir,
            Ui.Type(Loc.T("Database Access"), "*.mdb", "*.accdb"));
        if (p != null) await OpenDb(p);
    }

    /// Pulsante «Aggiorna»: rilegge database e profili mantenendo filtri e opzioni.
    async Task RefreshDatabase()
    {
        RefreshDbList();
        RefreshProfileList(_cbProfile.SelectedItem is ProfileItem pi ? pi.Path : null);
        if (_ds != null) await LoadTable(_ds.Table, CollectSpec());
        else if (_dbPath != "") await OpenDb(_dbPath);
    }

    internal async Task LoadTable(string table, ExtractionSpec keepSpec = null)
    {
        var path = _dbPath;
        if (path == "" || string.IsNullOrEmpty(table)) return;
        Dataset ds;
        Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Wait);
        try { ds = await Task.Run(() => Dataset.Load(path, table)); }
        catch (Exception e) { await Ui.Error(this, Loc.F("Impossibile leggere la tabella «{0}»:\n\n{1}", table, e.Message), "problemi-database"); return; }
        finally { Cursor = Avalonia.Input.Cursor.Default; }
        _ds = ds;
        _filt = null;
        _store = null;
        _loadedStamp = DbStamp.Of(path);
        _watchTimer.Start();
        try { await Task.Run(() => Snapshots.Take(ds, _settings)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        { SetStatus(Loc.T("Fotografia non salvata:") + " " + e.Message); }
        _loading = true;
        _cbTable.SelectedItem = table;
        _loading = false;
        _settings["last_table"] = table;
        Settings.Save(_settings);
        if (keepSpec != null)
        {
            keepSpec.Table = table;
            var warns = keepSpec.ValidateAgainst(ds);
            ApplySpec(keepSpec);
            if (warns.Count > 0) await Ui.Warn(this, string.Join("\n", warns));
        }
        else ApplySpec(DefaultSpec());
        SetStatus(Loc.F("{0} record letti dalla tabella «{1}» ({2}) alle {3:HH:mm:ss}.", ds.Rows.Count, table, Path.GetFileName(path), DateTime.Now));
    }

    ExtractionSpec DefaultSpec()
    {
        var spec = new ExtractionSpec
        {
            Table = _ds.Table,
            Columns = _ds.Columns.Where(c => !_ds.HyperlinkColumns.Contains(c) && !_ds.AutoNumberColumns.Contains(c)).Take(8).ToList(),
        };
        spec.Pdf.LogoPath = _settings.Str("logo_path");
        spec.Pdf.HeaderText = _settings.Str("header_text");
        spec.Pdf.Texts = _settings.Dict("pdf_texts");
        spec.Pdf.Colors = _settings.Dict("pdf_colors");
        spec.Pdf.ColumnTitles = _settings.Dict("column_titles");
        spec.MergeSimilar = _settings.Bool("merge_similar");
        spec.Equivalences = _settings.List("equivalences");
        return spec;
    }

    // ================================================================== spec <-> controlli
    internal ExtractionSpec CollectSpec()
    {
        var spec = new ExtractionSpec
        {
            Table = _ds?.Table ?? "",
            Columns = _cols.Where(c => c.On).Select(c => c.Name).ToList(),
            ValueFilters = _valueSel.Where(kv => kv.Value.Count > 0).ToDictionary(kv => kv.Key, kv => kv.Value.OrderBy(x => x, StringComparer.Ordinal).ToList()),
            Conditions = _condRows.Select(r => r.Get()).ToList(),
            MatchAll = _rbAnd.On(),
            Marker = _rbWith.On() ? K.MarkerWith : _rbWithout.On() ? K.MarkerWithout : K.MarkerAll,
            Search = _txtSearch.Text ?? "",
            Sort = _sortRows.Where(r => r.Field.SelectedIndex > 0).Select(r => new SortSpec((string)r.Field.SelectedItem, r.Desc.On())).ToList(),
            GroupBy = _cbGroup.SelectedIndex > 0 ? (string)_cbGroup.SelectedItem : "",
            MergeSimilar = _chkSimilar.On(),
            Equivalences = _rules.ToList(),
        };
        var p = spec.Pdf;
        p.Title = (_txtTitle.Text ?? "").Trim();
        p.Notes = (_txtNotes.Text ?? "").Trim();
        p.Orientation = Orientations[Math.Max(0, _cbOrientation.SelectedIndex)];
        p.FontSize = _cbFontSize.SelectedIndex > 0 && double.TryParse((string)_cbFontSize.SelectedItem, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var fs) ? fs : 0;
        p.StripMarkers = _chkStrip.On();
        p.CaseMode = K.CaseModes[Math.Max(0, _cbCase.SelectedIndex)].Key;
        p.AllowCopy = _chkCopy.On();
        p.AllowPrint = _chkPrint.On();
        p.OpenPassword = _pwd1.Text ?? "";
        p.ShowFilters = _chkShowFilters.On();
        p.ShowOrigin = _chkShowOrigin.On();
        p.PageBreakGroups = _chkPageBreak.On();
        p.RowNumbers = _chkRowNumbers.On();
        p.LogoPath = _txtLogo.Text ?? "";
        p.HeaderText = (_txtHeader.Text ?? "").Trim();
        p.HeaderField = _cbHeaderField.SelectedIndex > 0 ? (string)_cbHeaderField.SelectedItem : "";
        var hv = (_cbHeaderValue.Text ?? "").Trim();
        p.HeaderValue = p.HeaderField == "" || hv == Loc.T(K.HeaderValueAuto) ? "" : hv;
        p.HeaderOnlyFiltered = _chkHeaderFiltered.On();
        p.Texts = new(_pdfTexts);
        p.ColumnTitles = new(_colTitles);
        p.Colors = new(_pdfColors);
        CollectHighlight(spec.Highlight);
        return spec;
    }

    void ApplySpec(ExtractionSpec spec)
    {
        var ds = _ds;
        _loading = true;
        try
        {
            if (_filt == null || _filt.Ds != ds || !_filt.SameGrouping(spec.MergeSimilar, spec.Equivalences))
                _filt = new Filterer(ds, spec.MergeSimilar, spec.Equivalences);
            _chkSimilar.IsChecked = spec.MergeSimilar;
            _rules = spec.Equivalences.ToList();
            UpdateRulesLabel();
            _valueSel = spec.ValueFilters.Where(kv => ds.Columns.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value.ToHashSet());

            var chosen = spec.Columns.Where(ds.Columns.Contains).ToList();
            _cols = chosen.Concat(ds.Columns.Where(c => !chosen.Contains(c))).Select(c => new ColItem { Name = c, On = chosen.Contains(c) }).ToList();
            _lbCols.ItemsSource = _cols;

            _condRows.Clear();
            _condPanel.Children.Clear();
            foreach (var c in spec.Conditions) AddCondition(c, refresh: false);
            (spec.MatchAll ? _rbAnd : _rbOr).IsChecked = true;
            (spec.Marker == K.MarkerWith ? _rbWith : spec.Marker == K.MarkerWithout ? _rbWithout : _rbAll).IsChecked = true;
            _txtSearch.Text = spec.Search;

            var choices = new object[] { Loc.T("(nessuno)") }.Concat(ds.Columns).ToList();
            for (int i = 0; i < _sortRows.Count; i++)
            {
                var (cb, desc) = _sortRows[i];
                Ui.Fill(cb, choices, i < spec.Sort.Count ? spec.Sort[i].Field : null);
                desc.IsChecked = i < spec.Sort.Count && spec.Sort[i].Descending;
            }
            Ui.Fill(_cbGroup, choices, spec.GroupBy != "" ? spec.GroupBy : null);

            ApplyPdf(spec.Pdf);
            ApplyHighlight(spec.Highlight, ds);
        }
        finally { _loading = false; }

        _currentField = _currentField != null && ds.Columns.Contains(_currentField) ? _currentField : ds.Columns[0];
        UpdateFieldList(select: true);
        RefreshAll();
    }

    /// Applica le opzioni del PDF (aspetto esportato o profilo aperto senza database), lasciando i dati scelti.
    void ApplyAppearance(PdfOptions p)
    {
        _loading = true;
        try { ApplyPdf(p); }
        finally { _loading = false; }
        if (_ds != null) RefreshAll();
    }

    /// Controlli delle schede 4 e 5 (intestazione e opzioni del PDF).
    void ApplyPdf(PdfOptions p)
    {
        var choices = new object[] { Loc.T("(nessuno)") }.Concat(_ds?.Columns ?? new List<string>()).ToList();
        _txtTitle.Text = p.Title;
        _txtNotes.Text = p.Notes;
        _cbOrientation.SelectedIndex = Math.Max(0, Array.IndexOf(Orientations, p.Orientation));
        _cbFontSize.SelectedItem = p.FontSize > 0 ? p.FontSize.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : null;
        if (_cbFontSize.SelectedIndex < 0) _cbFontSize.SelectedIndex = 0;
        _chkStrip.IsChecked = p.StripMarkers;
        _cbCase.SelectedIndex = Math.Max(0, Array.FindIndex(K.CaseModes, m => m.Key == p.EffectiveCase));
        _chkCopy.IsChecked = p.AllowCopy;
        _chkPrint.IsChecked = p.AllowPrint;
        _chkShowFilters.IsChecked = p.ShowFilters;
        _chkShowOrigin.IsChecked = p.ShowOrigin;
        _chkPageBreak.IsChecked = p.PageBreakGroups;
        _chkRowNumbers.IsChecked = p.RowNumbers;
        SetLogo(p.LogoPath, quiet: true);
        _txtHeader.Text = p.HeaderText;
        _pdfTexts = new(p.Texts);
        _colTitles = new(p.ColumnTitles);
        _pdfColors = new(p.Colors);
        UpdateTextsLabel();
        Ui.Fill(_cbHeaderField, choices, p.HeaderField != "" ? p.HeaderField : null);
        _chkHeaderFiltered.IsChecked = p.HeaderOnlyFiltered;
        FillHeaderValues(reset: true);
        _cbHeaderValue.Text = p.HeaderValue != "" ? p.HeaderValue : Loc.T(K.HeaderValueAuto);
    }

    // ================================================================== aggiornamenti
    void ScheduleRefresh()
    {
        if (_loading || _ds == null) return;
        _refreshTimer.Stop();
        _refreshTimer.Start();
    }

    internal void RefreshAll()
    {
        if (_ds == null) return;
        var spec = CollectSpec();
        UpdateFieldList();
        FillValues(spec);
        UpdatePreview(spec);
        if (_chkHeaderFiltered.On() && _cbHeaderField.SelectedIndex > 0 && !_cbHeaderValue.IsKeyboardFocusWithin) FillHeaderValues(spec);
    }

    void UpdateFieldList(bool select = false)
    {
        if (_ds == null) return;
        var items = _ds.Columns.Select(c => new FieldItem { Name = c, Selected = _valueSel.TryGetValue(c, out var s) ? s.Count : 0 }).ToList();
        var was = _loading;
        _loading = true;
        _lbFields.ItemsSource = items;
        _lbFields.SelectedIndex = _ds.Columns.IndexOf(_currentField);
        _loading = was;
        if (select && _lbFields.SelectedItem != null) _lbFields.ScrollIntoView(_lbFields.SelectedItem);
    }

    void FillValues(ExtractionSpec spec = null)
    {
        if (_ds == null || _currentField == null || _loading) return;
        var f = _currentField;
        spec ??= CollectSpec();
        var counts = _filt.FacetCounts(spec, f);
        var all = _filt.AllValues(f);
        var selected = _valueSel.GetValueOrDefault(f) ?? new HashSet<string>();
        var needle = (_txtValueSearch.Text ?? "").Trim().ToUpperInvariant();
        var items = new List<ValueItem>();
        foreach (var k in all.Keys)
        {
            int n = counts.GetValueOrDefault(k);
            if (_chkOnlyPresent.On() && n == 0 && !selected.Contains(k)) continue;
            var label = _filt.Label(f, k);
            if (needle != "" && !label.ToUpperInvariant().Contains(needle)) continue;
            var variants = _filt.Variants(f, k);
            items.Add(new ValueItem
            {
                Key = k, Count = n, Checked = selected.Contains(k),
                Text = variants.Count > 1 ? label + "   " + Loc.N(variants.Count - 1, "(+{0} variante)", "(+{0} varianti)") : label,
                Tip = variants.Count > 1 ? Loc.T("Valori uniti:") + "\n" + string.Join("\n", variants) : null,
            });
        }
        items = _sortByCount
            ? items.OrderByDescending(x => x.Count).ThenBy(x => Txt.SortKey.Of(x.Text)).ToList()
            : items.OrderBy(x => x.Key == K.EmptyKey).ThenBy(x => Txt.SortKey.Of(x.Text)).ToList();
        _lbValues.ItemsSource = items;
        _lblValues.Text = Loc.F("«{0}»: {1} valori distinti, {2} spuntati", Txt.PrettyName(f), all.Count, selected.Count);
    }

    void OnValueChecked(ValueItem v, bool on)
    {
        if (_currentField == null || v.Checked == on) return;
        v.Checked = on;
        if (!_valueSel.TryGetValue(_currentField, out var sel)) _valueSel[_currentField] = sel = new HashSet<string>();
        if (on) sel.Add(v.Key); else sel.Remove(v.Key);
        _lblValues.Text = Loc.F("«{0}»: {1} valori distinti, {2} spuntati", Txt.PrettyName(_currentField), _filt.AllValues(_currentField).Count, sel.Count);
        // i conteggi di questo campo non dipendono dalle sue spunte: basta aggiornare elenco campi e anteprima
        _refreshTimer.Stop();
        Dispatcher.UIThread.Post(() => { UpdateFieldList(); UpdatePreview(CollectSpec()); });
    }

    void SelectVisible()
    {
        if (_currentField == null || _lbValues.ItemsSource is not List<ValueItem> items) return;
        if (!_valueSel.TryGetValue(_currentField, out var sel)) _valueSel[_currentField] = sel = new HashSet<string>();
        foreach (var it in items) sel.Add(it.Key);
        RefreshAll();
    }

    void ClearField()
    {
        if (_currentField == null) return;
        _valueSel.Remove(_currentField);
        RefreshAll();
    }

    internal void AddCondition(Condition c = null, bool refresh = true)
    {
        if (_ds == null) return;
        var row = new CondRow(_ds.Columns, c, ScheduleRefresh, r => { _condRows.Remove(r); _condPanel.Children.Remove(r); ScheduleRefresh(); });
        _condRows.Add(row);
        _condPanel.Children.Add(row);
        if (refresh) ScheduleRefresh();
    }

    void MoveCol(int delta)
    {
        if (_lbCols.SelectedItem is not ColItem it) return;
        int i = _cols.IndexOf(it), j = Math.Clamp(i + delta, 0, _cols.Count - 1);
        if (i == j) return;
        _cols.RemoveAt(i);
        _cols.Insert(j, it);
        _lbCols.ItemsSource = null;
        _lbCols.ItemsSource = _cols;
        _lbCols.SelectedItem = it;
        ScheduleRefresh();
    }

    void SetAllCols(bool on)
    {
        foreach (var c in _cols) c.On = on;
        _lbCols.ItemsSource = null;
        _lbCols.ItemsSource = _cols;
        ScheduleRefresh();
    }

    /// Valori proposti per l'intestazione: tutti quelli della colonna o solo quelli dei record filtrati.
    void FillHeaderValues(ExtractionSpec spec = null, bool reset = false)
    {
        var cur = _cbHeaderValue.Text;
        var items = new List<object> { Loc.T(K.HeaderValueAuto) };
        if (_ds != null && _filt != null && _cbHeaderField.SelectedIndex > 0)
        {
            var field = (string)_cbHeaderField.SelectedItem;
            items.AddRange(_chkHeaderFiltered.On() ? _filt.DistinctLabels(field, _filt.FilterIndices(spec ?? CollectSpec())) : _filt.DistinctLabels(field));
        }
        if (!reset && _cbHeaderValue.ItemsSource is List<object> old && old.SequenceEqual(items)) return;
        _cbHeaderValue.ItemsSource = items;
        _cbHeaderValue.Text = reset || string.IsNullOrEmpty(cur) ? Loc.T(K.HeaderValueAuto) : cur;
        _cbHeaderValue.IsEnabled = _cbHeaderField.SelectedIndex > 0;
    }

    async Task ChooseLogo()
    {
        var p = await Ui.OpenFile(this, Loc.T("Scegli il logo per l'intestazione"), (_txtLogo.Text ?? "") != "" ? Path.GetDirectoryName(_txtLogo.Text) : null,
            Ui.Type(Loc.T("Immagini"), "*.png", "*.jpg", "*.jpeg", "*.bmp"));
        if (p != null) SetLogo(p);
    }

    async void SetLogo(string path, bool quiet = false)
    {
        _txtLogo.Text = "";
        try { SetLogoImage(""); } catch (IOException) { }
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            SetLogoImage(path);
            _txtLogo.Text = path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            if (quiet) SetStatus(Loc.F("Logo non trovato: {0}", path));
            else await Ui.Error(this, Loc.F("Impossibile usare questa immagine come logo:\n{0}\n\n{1}", path, e.Message), "problemi-logo");
        }
    }

    // ================================================================== anteprima
    void UpdatePreview(ExtractionSpec spec)
    {
        if (_ds == null) return;
        var cols = spec.Columns;
        var cidx = cols.Select(_ds.ColIndex).ToArray();
        var indices = _filt.FilterIndices(spec);
        ApplyPreviewColors(spec.Pdf);
        EnsureHighlights(spec);
        if (spec.Highlight.Enabled && spec.Highlight.OnlyHighlighted) indices = indices.Where(_hl.Has).ToList();
        var groups = _filt.Grouped(indices, spec);
        var rows = new List<PreviewRow>();
        var widths = cols.Select(c => spec.Pdf.ColumnName(c).Length).ToArray();
        int shown = 0;
        foreach (var (label, idxs) in groups)
        {
            if (shown >= PreviewLimit) break;
            if (spec.GroupBy != "" && cols.Count > 0)
            {
                var g = new string[cols.Count];
                for (int k = 0; k < g.Length; k++) g[k] = "";
                g[0] = $"» {Txt.ApplyCase(label, spec.Pdf.EffectiveCase)} ({idxs.Count})";
                if (cols.Count > 1) g[1] = spec.Pdf.ColumnName(spec.GroupBy);
                rows.Add(new PreviewRow { Cells = g, Group = true, Bg = Enumerable.Repeat(Ui.GroupBg, cols.Count).ToArray(), Tips = new string[cols.Count] });
            }
            foreach (var i in idxs)
            {
                if (shown++ >= PreviewLimit) break;
                var vals = cidx.Select(j => Txt.FormatCell(_ds.Rows[i][j].Replace("\n", " "), spec.Pdf)).ToArray();
                for (int k = 0; k < vals.Length; k++) widths[k] = Math.Max(widths[k], Math.Min(vals[k].Length, 40));
                var (bg, tips) = RowColors(i, cidx);
                rows.Add(new PreviewRow { Cells = vals, Row = i, Bg = bg, Tips = tips });
            }
        }
        _preview = rows;
        _previewCols = cols.ToList();
        _grid.ItemsSource = null;
        _grid.Columns.Clear();
        for (int k = 0; k < cols.Count; k++) _grid.Columns.Add(PreviewColumn(k, spec.Pdf.ColumnName(cols[k]), Math.Min(Math.Max(90, widths[k] * 8 + 34), 340)));
        _grid.ItemsSource = rows;
        string extra = indices.Count > PreviewLimit ? " " + Loc.F("(anteprima dei primi {0})", PreviewLimit) : "";
        _lblCount.Text = cols.Count == 0
            ? Loc.T("Nessuna colonna scelta: spunta le colonne nella scheda 3.")
            : Loc.F("{0} record su {1} corrispondono ai filtri", indices.Count, _ds.Rows.Count) + extra
              + (spec.GroupBy != "" ? " · " + Loc.F("{0} gruppi", groups.Count) : "")
              + (spec.Highlight.Enabled ? " · " + Loc.F("{0} evidenziati", indices.Count(_hl.Has)) : "");
        _legend.IsVisible = spec.Highlight.Enabled;
    }

    (IBrush[] Bg, string[] Tips) RowColors(int row, int[] cidx)
    {
        var bg = new IBrush[cidx.Length];
        var tips = new string[cidx.Length];
        var rh = _hl.Get(row);
        if (rh == null) return (bg, tips);
        IBrush rowBrush = rh.New ? NewBrush : rh.Manual ? ManualBrush : _hl.ShowRowChanges && rh.Changed ? ChangedBrush : null;
        string rowTip = rh.New ? Loc.T("Riga nuova") : rh.Manual ? Loc.T("Evidenziata a mano") : rh.Changed ? Loc.T("Riga modificata") : null;
        for (int k = 0; k < cidx.Length; k++)
        {
            if (_hl.ShowCellChanges && rh.OldValues.TryGetValue(cidx[k], out var old))
            {
                bg[k] = CellBrush;
                tips[k] = Loc.F("Prima: {0}", old == "" ? K.EmptyLabel : old);
            }
            else { bg[k] = rowBrush; tips[k] = rowTip; }
        }
        return (bg, tips);
    }

    IBrush NewBrush, ChangedBrush, CellBrush, ManualBrush;

    void ApplyPreviewColors(PdfOptions o)
    {
        IBrush C(string key) { var (r, g, b) = PdfTexts.Color(o, key); return new SolidColorBrush(Color.FromRgb(r, g, b)); }
        (NewBrush, ChangedBrush, CellBrush, ManualBrush) = (C("nuove"), C("modificate"), C("caselle"), C("manuali"));
        var brushes = new[] { NewBrush, ChangedBrush, CellBrush, ManualBrush };
        for (int i = 0; i < _legend.Children.Count && i < brushes.Length; i++) ((Border)_legend.Children[i]).Background = brushes[i];
    }

    // ================================================================== valori simili
    void UpdateRulesLabel() =>
        _lblRules.Text = _rules.Count == 0 ? Loc.T("nessuna equivalenza scritta a mano") : Loc.N(_rules.Count, "{0} equivalenza", "{0} equivalenze");

    void RegroupValues()
    {
        if (_ds == null) { UpdateRulesLabel(); return; }
        var old = _filt;
        _filt = new Filterer(_ds, _chkSimilar.On(), _rules);
        if (old != null) _valueSel = _filt.Remap(old, _valueSel);
        _settings["merge_similar"] = _chkSimilar.On();
        _settings.SetList("equivalences", _rules);
        Settings.Save(_settings);
        UpdateRulesLabel();
        FillHeaderValues();
        RefreshAll();
    }

    async Task EditEquivalences()
    {
        if (_ds == null) { await Ui.Message(this, Loc.T("Apri prima un database.")); return; }
        var d = new EquivalenceDialog(_filt, _currentField, _rules);
        if (!await d.ShowDialog<bool>(this)) return;
        _rules = d.Rules;
        RegroupValues();
    }

    // ================================================================== testi del PDF
    void UpdateTextsLabel()
    {
        var parts = new List<string>();
        if (_pdfTexts.Count > 0) parts.Add(Loc.N(_pdfTexts.Count, "{0} testo", "{0} testi"));
        if (_colTitles.Count > 0) parts.Add(Loc.N(_colTitles.Count, "{0} nome di colonna", "{0} nomi di colonna"));
        if (_pdfColors.Count > 0) parts.Add(Loc.N(_pdfColors.Count, "{0} colore", "{0} colori"));
        _lblTexts.Text = parts.Count == 0 ? Loc.T("tutto come predefinito") : Loc.T("personalizzati:") + " " + string.Join(", ", parts);
    }

    async Task EditTexts()
    {
        var d = new TextsDialog(CollectSpec().Pdf, _ds?.Columns ?? new List<string>());
        if (!await d.ShowDialog<bool>(this)) return;
        (_pdfTexts, _colTitles, _pdfColors) = (d.Texts, d.ColumnTitles, d.Colors);
        UpdateTextsLabel();
        RememberHeader(CollectSpec());
        RefreshAll();
    }

    void RememberHeader(ExtractionSpec spec)
    {
        _settings["logo_path"] = spec.Pdf.LogoPath;
        _settings["header_text"] = spec.Pdf.HeaderText;
        _settings.SetDict("pdf_texts", spec.Pdf.Texts);
        _settings.SetDict("pdf_colors", spec.Pdf.Colors);
        _settings.SetDict("column_titles", spec.Pdf.ColumnTitles);
        Settings.Save(_settings);
    }

    async Task ResetAll()
    {
        if (_ds != null && await Ui.Ask(this, Loc.T("Azzerare filtri, colonne e opzioni?")))
        {
            _valueSel.Clear();
            ApplySpec(DefaultSpec());
        }
    }

    // ================================================================== PDF
    internal async Task GeneratePdf()
    {
        if (_ds == null || _busy) return;
        var spec = CollectSpec();
        if (spec.Columns.Count == 0) { await Ui.Warn(this, Loc.T("Scegli almeno una colonna (scheda 3).")); _tabs.SelectedIndex = 2; return; }
        if ((_pwd1.Text ?? "") != (_pwd2.Text ?? "")) { await Ui.Warn(this, Loc.T("Le due password di apertura non coincidono.")); _tabs.SelectedIndex = 4; return; }
        int n = _filt.FilterIndices(spec).Count;
        if (n == 0 && !await Ui.Ask(this, Loc.T("Nessun record corrisponde ai filtri. Generare comunque il PDF?"))) return;
        var start = _settings.Str("last_out_dir") is { Length: > 0 } od ? od : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var path = await Ui.SaveFile(this, Loc.T("Salva il PDF"), start,
            $"{Ui.SafeFilename(spec.Pdf.Title != "" ? spec.Pdf.Title : Loc.T("estrazione"))} {DateTime.Now:yyyy-MM-dd}.pdf", "pdf", Ui.Type(Loc.T("Documento PDF"), "*.pdf"));
        if (path == null) return;
        _settings["last_out_dir"] = Path.GetDirectoryName(path);
        RememberHeader(spec);

        _busy = true;
        _btnPdf.IsEnabled = false;
        _progress.IsVisible = true;
        SetStatus(Loc.F("Generazione del PDF in corso ({0} record)…", n));
        var (ds, filt, hl) = (_ds, _filt, spec.Highlight.Enabled ? _hl : null);
        try
        {
            var (count, pages) = await Task.Run(() => PdfExport.Export(ds, spec, path, filt, hl));
            SetStatus(Loc.F("PDF creato: {0} — {1} record, {2} pagine.", Path.GetFileName(path), count, pages));
            var open = Loc.T("Apri");
            if (await Ui.Message(this, Loc.F("PDF protetto creato:\n{0}\n\n{1} record, {2} pagine.", path, count, pages), Ui.Kind.Info, new[] { open, Loc.T("Chiudi") }) == open)
            {
                try { Platform.Open(path); }
                catch (Exception e) { await Ui.Error(this, Loc.T("Impossibile aprire il PDF:") + "\n" + e.Message); }
            }
        }
        catch (Exception e)
        {
            SetStatus(Loc.T("Generazione non riuscita."));
            if (e is IOException or UnauthorizedAccessException)
                await Ui.Error(this, Loc.T("Impossibile scrivere il file: forse è aperto in un altro programma (es. il lettore PDF). Chiudilo e riprova.") + "\n\n" + e.Message, "problemi-pdf-aperto");
            else
                await Ui.Error(this, Loc.T("Errore durante la generazione del PDF:") + "\n\n" + e.Message, e.Message.Contains("font") ? "problemi-font" : "problemi");
        }
        finally
        {
            _busy = false;
            _progress.IsVisible = false;
            _btnPdf.IsEnabled = true;
        }
    }
}
