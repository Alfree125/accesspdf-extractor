// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Scheda 6: evidenziazione delle novità, storico (in comune o locale), servizio di controllo.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace AccessPdfExtractor;

public sealed partial class MainWindow
{
    internal Highlights _hl = new();
    string _hlSig = "";
    HistoryStore _store;
    CheckBox _chkHl, _chkHlNew, _chkHlRows, _chkHlCells, _chkHlOnly, _chkHlHistory, _chkHlDateCol, _chkHlManual, _chkHistory, _chkWatch, _chkAutostart;
    RadioButton _rbHlDays, _rbHlDate, _rbShared, _rbLocal;
    NumericUpDown _numHlDays, _numMonths;
    CalendarDatePicker _dtHlSince;
    ComboBox _cbHlKey, _cbHlDateCol, _cbHlModCol;
    List<string> _keyChoices = new(), _dateChoices = new();
    TextBlock _lblHlSince, _lblHlInfo, _lblHistInfo, _lblManual, _lblService;
    readonly DbWatcher _watcher = new();
    readonly DispatcherTimer _watchTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    DbStamp _loadedStamp;
    bool _watching;

    TabItem TabNews()
    {
        _chkHl = new CheckBox { Content = Loc.T("Evidenzia le righe nuove o modificate"), FontWeight = Avalonia.Media.FontWeight.SemiBold };
        _rbHlDays = new RadioButton { Content = Loc.T("negli ultimi"), GroupName = "hlwhen", IsChecked = true };
        _numHlDays = new NumericUpDown { Minimum = 0, Maximum = 3650, Value = 7, Width = 120, FormatString = "0" };
        _rbHlDate = new RadioButton { Content = Loc.T("dal giorno"), GroupName = "hlwhen" };
        _dtHlSince = new CalendarDatePicker { SelectedDate = DateTime.Today.AddDays(-7), Width = 140 };
        _lblHlSince = new TextBlock { Foreground = Ui.HintBrush, VerticalAlignment = VerticalAlignment.Center };
        _chkHlNew = Ui.Check(Loc.T("righe nuove"), true);
        _chkHlRows = Ui.Check(Loc.T("righe modificate"), true);
        _chkHlCells = Ui.Check(Loc.T("caselle modificate"), true);
        _chkHlOnly = Ui.Check(Loc.T("Mostra solo le righe evidenziate"));

        _chkHlHistory = Ui.Check(Loc.T("Confrontando il database con le fotografie dello storico (più preciso)"), true);
        _cbHlKey = Ui.Combo(240);
        _chkHlDateCol = Ui.Check(Loc.T("Usando una colonna con la data di inserimento (meno preciso)"));
        _cbHlDateCol = Ui.Combo(240);
        _cbHlModCol = Ui.Combo(240);
        _lblHlInfo = Ui.Hint("");

        _chkHlManual = Ui.Check(Loc.T("Usa le evidenziazioni fatte a mano"), true);
        _lblManual = new TextBlock { Foreground = Ui.HintBrush, VerticalAlignment = VerticalAlignment.Center };

        _chkHistory = Ui.Check(Loc.T("Conserva lo storico: a ogni lettura del database salva una fotografia, solo se è cambiato"), true);
        _numMonths = new NumericUpDown { Minimum = 1, Maximum = 120, Value = 6, Width = 120, FormatString = "0" };
        _rbShared = new RadioButton { Content = Loc.T("Accanto al database, in comune con chi lo usa (cartella nascosta)"), GroupName = "place", IsChecked = true };
        _rbLocal = new RadioButton { Content = Loc.T("Solo su questo computer (cifrato)"), GroupName = "place" };
        _chkWatch = Ui.Check(Loc.T("Controlla questo database in background, anche a programma chiuso (servizio)"));
        _chkAutostart = Ui.Check(Loc.T("Avvia il servizio all'accesso"));
        _lblService = new TextBlock { Foreground = Ui.HintBrush, VerticalAlignment = VerticalAlignment.Center };
        _lblHistInfo = Ui.Hint("");

        var content = Ui.Stack(0,
            Ui.Group(Loc.T("Righe da evidenziare"), _chkHl,
                Ui.Row(_rbHlDays, _numHlDays, Ui.Label(Loc.T("giorni")), _rbHlDate, _dtHlSince, _lblHlSince),
                Ui.Row(Ui.Label(Loc.T("Evidenzia:")), _chkHlNew, _chkHlRows, _chkHlCells), _chkHlOnly),
            Ui.Group(Loc.T("Come riconoscere le novità"), _chkHlHistory,
                Ui.Row(Ui.Label(Loc.T("Colonna che identifica la riga:"), 24), _cbHlKey),
                _chkHlDateCol,
                Ui.Row(Ui.Label(Loc.T("Data di inserimento:"), 24), _cbHlDateCol),
                Ui.Row(Ui.Label(Loc.T("Data di modifica (facoltativa):"), 24), _cbHlModCol),
                _lblHlInfo),
            Ui.Group(Loc.T("Evidenziazione manuale"), _chkHlManual,
                Ui.Hint(Loc.T("Nell'anteprima, clic destro su una o più righe: «Evidenzia», «Non evidenziare» oppure «Evidenziazione automatica».")),
                Ui.Row(Ui.Btn(Loc.T("Togli tutte le scelte manuali"), async () => await ClearManual()), _lblManual)),
            Ui.Group(Loc.T("Storico (fotografie del database)"), _chkHistory,
                Ui.Row(Ui.Label(Loc.T("Mesi di fotografie da conservare per il confronto:"), 24), _numMonths),
                Ui.Label(Loc.T("Dove salvare lo storico:"), 24),
                new StackPanel { Margin = new Thickness(40, 0, 0, 0), Children = { _rbShared, _rbLocal } },
                _chkWatch,
                Ui.Row(new Border { Width = 24 }, _chkAutostart, _lblService,
                    Ui.Btn(Loc.T("Avvia"), async () => { BackgroundService.Start(); await ShowServiceState(1500); }),
                    Ui.Btn(Loc.T("Ferma"), async () => { BackgroundService.Stop(); await ShowServiceState(2500); })),
                Ui.Row(Ui.Btn(Loc.T("Fotografa adesso"), async () => await SnapshotNow()), Ui.Btn(Loc.T("Apri il registro"), async () => await OpenHistoryLog()),
                    Ui.Btn(Loc.T("Cancella lo storico di questa tabella"), async () => await ClearHistory())),
                _lblHistInfo,
                Ui.Hint(Loc.T("In comune: lo storico sta in una cartella nascosta accanto al database («.NOME.mdb.accesspdf»), con le stesse autorizzazioni del database; più computer, anche Windows e Linux insieme, possono usarlo contemporaneamente. Il servizio controlla il database ogni minuto e lo fotografa poco dopo ogni modifica: più è frequente, più è precisa la data delle novità."))));

        foreach (var c in new CheckBox[] { _chkHl, _chkHlNew, _chkHlRows, _chkHlCells, _chkHlOnly, _chkHlHistory, _chkHlDateCol, _chkHlManual })
            c.IsCheckedChanged += (_, _) => ScheduleRefresh();
        foreach (var r in new[] { _rbHlDays, _rbHlDate }) r.IsCheckedChanged += (_, _) => ScheduleRefresh();
        _numHlDays.ValueChanged += (_, _) => ScheduleRefresh();
        _dtHlSince.SelectedDateChanged += (_, _) => ScheduleRefresh();
        foreach (var cb in new[] { _cbHlKey, _cbHlDateCol, _cbHlModCol }) cb.SelectionChanged += (_, _) => ScheduleRefresh();
        _chkHistory.IsCheckedChanged += (_, _) => { if (!_loading) SaveHistorySettings(); };
        _numMonths.ValueChanged += (_, _) => { if (!_loading) SaveHistorySettings(); };
        _rbShared.IsCheckedChanged += (_, _) => { if (!_loading) ChangeHistoryPlace(); };
        _chkWatch.IsCheckedChanged += async (_, _) => { if (!_loading) await UpdateWatch(); };
        _chkAutostart.IsCheckedChanged += async (_, _) =>
        {
            if (_loading) return;
            try { Platform.Autostart = _chkAutostart.On(); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            { await Ui.Error(this, Loc.T("Impossibile impostare l'avvio automatico:") + "\n" + e.Message); }
        };
        _watchTimer.Tick += (_, _) => WatchTick();
        return Tab(Loc.T("6. Novità"), Ui.Scroll(content));
    }

    void CollectHighlight(HighlightOptions h)
    {
        h.Enabled = _chkHl.On();
        h.UseDays = _rbHlDays.On();
        h.Days = (int)(_numHlDays.Value ?? 7);
        h.Since = (_dtHlSince.SelectedDate ?? DateTime.Today).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        h.NewRows = _chkHlNew.On();
        h.ChangedRows = _chkHlRows.On();
        h.ChangedCells = _chkHlCells.On();
        h.OnlyHighlighted = _chkHlOnly.On();
        h.FromHistory = _chkHlHistory.On();
        h.KeyColumn = _cbHlKey.SelectedIndex <= 0 ? "" : _keyChoices[_cbHlKey.SelectedIndex];
        h.FromDateColumn = _chkHlDateCol.On();
        h.DateColumn = _cbHlDateCol.SelectedIndex <= 0 ? "" : _dateChoices[_cbHlDateCol.SelectedIndex];
        h.ModifiedColumn = _cbHlModCol.SelectedIndex <= 0 ? "" : _dateChoices[_cbHlModCol.SelectedIndex];
        h.Manual = _chkHlManual.On();
    }

    void ApplyHighlight(HighlightOptions hl, Dataset ds)
    {
        _chkHl.IsChecked = hl.Enabled;
        (hl.UseDays ? _rbHlDays : _rbHlDate).IsChecked = true;
        _numHlDays.Value = Math.Clamp(hl.Days, 0, 3650);
        _dtHlSince.SelectedDate = hl.UseDays ? DateTime.Today.AddDays(-hl.Days) : hl.SinceDate(DateTime.Today);
        _chkHlNew.IsChecked = hl.NewRows;
        _chkHlRows.IsChecked = hl.ChangedRows;
        _chkHlCells.IsChecked = hl.ChangedCells;
        _chkHlOnly.IsChecked = hl.OnlyHighlighted;
        _chkHlHistory.IsChecked = hl.FromHistory;
        _chkHlDateCol.IsChecked = hl.FromDateColumn;
        _chkHlManual.IsChecked = hl.Manual;
        // menu: la prima voce è sempre "automatica"/"nessuna"; i valori interni stanno in _keyChoices/_dateChoices
        _keyChoices = new List<string> { "", HistoryKeys.WholeRow }.Concat(ds.Columns).ToList();
        var keyLabels = new List<object> { Loc.F("(automatica): {0}", Loc.T(HistoryKeys.Resolve(ds, ""))), Loc.T(HistoryKeys.WholeRow) }.Concat(ds.Columns).ToList();
        _cbHlKey.ItemsSource = keyLabels;
        _cbHlKey.SelectedIndex = Math.Max(0, _keyChoices.IndexOf(hl.KeyColumn));
        _dateChoices = new List<string> { "" }.Concat(ds.Columns).ToList();
        var dateLabels = new List<object> { Loc.T("(nessuno)") }.Concat(ds.Columns).ToList();
        _cbHlDateCol.ItemsSource = dateLabels;
        _cbHlModCol.ItemsSource = dateLabels;
        var guess = hl.DateColumn != "" ? hl.DateColumn : ds.Columns.FirstOrDefault(c => c.ToLowerInvariant() is var l && (l.Contains("inser") || l.Contains("creat") || l.Contains("iscri") || l.Contains("enroll"))) ?? "";
        _cbHlDateCol.SelectedIndex = Math.Max(0, _dateChoices.IndexOf(guess));
        _cbHlModCol.SelectedIndex = Math.Max(0, _dateChoices.IndexOf(hl.ModifiedColumn));
        _chkHistory.IsChecked = _settings.HistoryEnabled();
        (HistoryStore.Place == HistoryPlace.Shared ? _rbShared : _rbLocal).IsChecked = true;
        _numMonths.Value = Store.Months(_settings.HistoryMonths());
        _chkWatch.IsChecked = _settings.List("watched_dbs").Contains(Path.GetFullPath(ds.Path), StringComparer.OrdinalIgnoreCase);
        try { _chkAutostart.IsChecked = Platform.Autostart; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        _ = ShowServiceState();
        _hlSig = "";
    }

    HistoryStore Store => _ds == null ? null
        : _store != null && _store.Table == _ds.Table && string.Equals(_store.DbPath, Path.GetFullPath(_ds.Path), StringComparison.OrdinalIgnoreCase) ? _store
        : _store = new HistoryStore(_ds.Path, _ds.Table);

    /// Ricalcola le righe da evidenziare solo se è cambiato qualcosa (opzioni, dati, storico, scelte manuali).
    void EnsureHighlights(ExtractionSpec spec, bool force = false)
    {
        var o = spec.Highlight;
        SnapshotInfo last = null;
        try { last = o.Enabled ? Store.List().LastOrDefault() : null; } catch (IOException) { }
        var sig = System.Text.Json.JsonSerializer.Serialize(o) + "|" + o.SinceDate(DateTime.Today).ToString("yyyyMMdd") + "|" +
                  System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_ds) + "|" + last?.File + last?.Verified.Ticks;
        if (!force && sig == _hlSig) return;
        _hlSig = sig;
        try { _hl = Highlights.Compute(_ds, o, Store, DateTime.Now); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            _hl = new Highlights();
            SetStatus(Loc.T("Storico non leggibile:") + " " + e.Message);
        }
        _lblHlSince.Text = Loc.F("(dal {0:dd/MM/yyyy})", o.SinceDate(DateTime.Today));
        var lines = new List<string>();
        if (o.Enabled) lines.Add(Loc.F("{0} righe nuove, {1} modificate, {2} evidenziate a mano.", _hl.NewCount, _hl.ChangedCount, _hl.ManualCount));
        lines.AddRange(_hl.Info);
        _lblHlInfo.Text = string.Join("\n", lines);
        UpdateHistoryInfo();
    }

    void UpdateHistoryInfo()
    {
        if (_ds == null) return;
        try
        {
            var list = Store.List();
            var text = list.Count == 0 ? Loc.T("Nessuna fotografia di questa tabella.")
                : Loc.N(list.Count, "{0} fotografia", "{0} fotografie") + ": " +
                  Loc.F("dal {0:dd/MM/yyyy HH:mm} al {1:dd/MM/yyyy HH:mm}; ultima verifica {2:dd/MM/yyyy HH:mm}.", list[0].Taken, list[^1].Taken, list.Max(x => x.Verified));
            if (Store.Shared)
            {
                var cfg = Store.ReadConfig();
                var others = cfg.Instances.Values.Where(i => DateTime.Now - i.LastSeen < TimeSpan.FromMinutes(15)).OrderBy(i => i.Computer)
                    .Select(i => $"{i.Computer} ({i.User}{(i.Service ? ", " + Loc.T("servizio") : "")})").ToList();
                if (others.Count > 0) text += "\n" + Loc.F("In uso negli ultimi 15 minuti da: {0}.", string.Join(", ", others));
                text += "\n" + Loc.F("Cartella: {0}", Store.Base);
            }
            else if (Store.FallbackReason != null) text += "\n" + Store.FallbackReason;
            _lblHistInfo.Text = text;
            int manual = Store.LoadManual(HistoryKeys.Resolve(_ds, CollectSpec().Highlight.KeyColumn)).Count;
            _lblManual.Text = manual == 0 ? Loc.T("nessuna scelta manuale") : Loc.N(manual, "{0} riga scelta a mano", "{0} righe scelte a mano");
        }
        catch (IOException e) { _lblHistInfo.Text = e.Message; }
    }

    async Task MarkRows(bool? on)
    {
        if (_ds == null) return;
        var rows = (_grid.SelectedItems?.OfType<PreviewRow>() ?? Enumerable.Empty<PreviewRow>()).Where(r => r.Row >= 0).Select(r => r.Row).ToList();
        if (rows.Count == 0) return;
        if (!_chkHl.On() || !_chkHlManual.On())
        {
            _loading = true;                                  // basta un aggiornamento alla fine
            _chkHl.IsChecked = true;
            _chkHlManual.IsChecked = true;
            _loading = false;
        }
        var spec = CollectSpec();
        var keyCol = HistoryKeys.Resolve(_ds, spec.Highlight.KeyColumn);
        var keys = HistoryKeys.Keys(_ds.Columns, _ds.Rows, keyCol, _ds.Columns);
        try
        {
            await Task.Run(() => Store.UpdateManual(keyCol, marks =>      // parte dalle scelte più recenti, anche di altri computer
            {
                foreach (var r in rows)
                    if (on == null) marks.Remove(keys[r]); else marks[keys[r]] = on.Value;
            }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Ui.Error(this, Loc.T("Impossibile salvare la scelta:") + "\n" + e.Message, "problemi-storico-occupato"); return; }
        if (keyCol == HistoryKeys.WholeRow) SetStatus(Loc.T("Nota: senza colonna identificativa, se la riga viene modificata la scelta manuale si perde."));
        EnsureHighlights(spec, force: true);
        RefreshAll();
    }

    async Task ClearManual()
    {
        if (_ds == null) return;
        var keyCol = HistoryKeys.Resolve(_ds, CollectSpec().Highlight.KeyColumn);
        try { await Task.Run(() => Store.UpdateManual(keyCol, m => m.Clear())); }
        catch (IOException e) { await Ui.Error(this, e.Message, "problemi-storico-occupato"); return; }
        EnsureHighlights(CollectSpec(), force: true);
        RefreshAll();
    }

    async Task SnapshotNow()
    {
        if (_ds == null) return;
        try
        {
            var (store, ds, months) = (Store, _ds, (int)(_numMonths.Value ?? 6));
            bool written = await Task.Run(() => store.Take(ds, store.Months(months)));
            SetStatus(written ? Loc.F("Fotografia salvata alle {0:HH:mm:ss}.", DateTime.Now) : Loc.T("Il database non è cambiato dall'ultima fotografia: aggiornata la data di verifica."));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        { await Ui.Error(this, Loc.T("Fotografia non salvata:") + "\n" + e.Message, "problemi-storico-occupato"); }
        EnsureHighlights(CollectSpec(), force: true);
        RefreshAll();
    }

    async Task ClearHistory()
    {
        if (_ds == null) return;
        var who = Store.Shared ? "\n" + Loc.T("Lo storico è in comune: viene cancellato per tutti quelli che usano questo database.") : "";
        if (!await Ui.Ask(this, Loc.F("Cancellare tutte le fotografie e le scelte manuali della tabella «{0}»? Non si possono recuperare.", _ds.Table) + who)) return;
        try { await Task.Run(() => Store.Clear()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Ui.Error(this, Loc.T("Impossibile cancellare lo storico:") + "\n" + e.Message); return; }
        SetStatus(Loc.T("Storico cancellato."));
        EnsureHighlights(CollectSpec(), force: true);
        RefreshAll();
    }

    void SaveHistorySettings()
    {
        _settings["history_enabled"] = _chkHistory.On();
        _settings["history_months"] = (int)(_numMonths.Value ?? 6);
        Settings.Save(_settings);
        if (_ds != null && Store.Shared)
        {
            try { Store.UpdateConfig(c => c.Months = (int)(_numMonths.Value ?? 6)); }       // vale per tutti quelli che usano il database
            catch (IOException e) { SetStatus(e.Message); }
        }
    }

    void ChangeHistoryPlace()
    {
        HistoryStore.Place = _rbShared.On() ? HistoryPlace.Shared : HistoryPlace.Local;
        _settings["history_place"] = _rbShared.On() ? "shared" : "local";
        Settings.Save(_settings);
        _store = null;
        if (_ds == null) return;
        if (Store.FallbackReason != null) SetStatus(Store.FallbackReason);
        try { Snapshots.Take(_ds, _settings); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus(e.Message); }
        EnsureHighlights(CollectSpec(), force: true);
        RefreshAll();
    }

    /// Aggiunge o toglie il database dall'elenco controllato dal servizio, e avvia il servizio se serve.
    async Task UpdateWatch()
    {
        if (_ds == null) return;
        var path = Path.GetFullPath(_ds.Path);
        var list = _settings.List("watched_dbs").Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)).ToList();
        if (_chkWatch.On()) list.Add(path);
        _settings.SetList("watched_dbs", list);
        if (_chkWatch.On() && !_chkHistory.On()) { _loading = true; _chkHistory.IsChecked = true; _loading = false; }
        SaveHistorySettings();
        if (_chkWatch.On())
        {
            if (!_chkAutostart.On()) _chkAutostart.IsChecked = true;
            BackgroundService.Start();
        }
        else if (list.Count == 0) BackgroundService.Stop();
        await ShowServiceState(1500);
    }

    async Task ShowServiceState(int delayMs = 0)
    {
        if (delayMs > 0) await Task.Delay(delayMs);
        int n = _settings.List("watched_dbs").Count;
        _lblService.Text = BackgroundService.IsRunning() ? Loc.N(n, "servizio in esecuzione ({0} database)", "servizio in esecuzione ({0} database)") : Loc.T("servizio fermo");
    }

    async Task OpenHistoryLog()
    {
        if (_ds == null) return;
        var log = Store.LogPath;
        if (File.Exists(log)) Platform.Open(log);
        else await Ui.Message(this, Loc.T("Il registro è ancora vuoto."));
    }

    /// A programma aperto il database viene controllato ogni minuto (come fa il servizio): così ci si accorge
    /// delle modifiche fatte da altri e lo storico resta preciso anche senza servizio.
    void WatchTick()
    {
        if (_ds == null || _watching || !_settings.HistoryEnabled()) return;
        _watching = true;
        var (db, months) = (_ds.Path, (int)(_numMonths.Value ?? 6));
        Task.Run(() =>
        {
            try { return _watcher.Check(db, months, isService: false, DateTime.Now); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or MdbException) { return e.Message; }
        }).ContinueWith(_ => Dispatcher.UIThread.Post(() =>
        {
            _watching = false;
            if (_ds == null) return;
            var now = DbStamp.Of(_ds.Path);
            if (now != null && _loadedStamp != null && !now.SameAs(_loadedStamp))
                SetStatus(Loc.F("Il database è stato modificato (controllo delle {0:HH:mm}): premi «⟳ Aggiorna» per vedere i dati nuovi.", DateTime.Now));
            UpdateHistoryInfo();
        }));
    }
}
