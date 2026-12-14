// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Finestre secondarie: equivalenze tra valori (sperimentale), percorsi fissi, testi/nomi/colori del PDF.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace AccessPdfExtractor;

/// Base: finestra modale con OK/Annulla in basso; ShowDialog&lt;bool&gt; restituisce true con OK.
abstract class DialogWindow : Window
{
    protected DialogWindow(string title, double w, double h)
    {
        Title = title; Width = w; Height = h; MinWidth = 520; MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
    }

    protected void Build(Control body, params Control[] extraButtons)
    {
        var ok = Ui.Btn(Loc.T("OK"), () => { OnOk(); Close(true); });
        ok.IsDefault = true; ok.MinWidth = 90; ok.HorizontalContentAlignment = HorizontalAlignment.Center;
        var cancel = Ui.Btn(Loc.T("Annulla"), () => Close(false));
        cancel.IsCancel = true; cancel.MinWidth = 90; cancel.HorizontalContentAlignment = HorizontalAlignment.Center;
        var bar = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = false };
        foreach (var b in extraButtons) { DockPanel.SetDock(b, Dock.Left); b.Margin = new Thickness(0, 0, 8, 0); bar.Children.Add(b); }
        DockPanel.SetDock(cancel, Dock.Right); bar.Children.Add(cancel);
        DockPanel.SetDock(ok, Dock.Right); ok.Margin = new Thickness(0, 0, 8, 0); bar.Children.Add(ok);
        var root = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(body);
        Content = root;
    }

    protected virtual void OnOk() { }

    protected static List<string> Lines(TextBox t) => (t.Text ?? "").Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l != "").ToList();

    protected static void Append(TextBox t, string line)
    {
        var s = t.Text ?? "";
        t.Text = s + (s == "" || s.EndsWith('\n') ? "" : "\n") + line + "\n";
    }
}

/// Regole "valore = valore" scritte a mano e proposte di valori simili da confermare.
sealed class EquivalenceDialog : DialogWindow
{
    readonly TextBox _rules = new() { AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap };
    readonly ListBox _sugg = new() { SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle };
    readonly ComboBox _field = Ui.Combo(220);
    readonly TextBlock _found = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.HintBrush };
    readonly Filterer _filt;

    public List<string> Rules => Lines(_rules);

    public EquivalenceDialog(Filterer filt, string currentField, IEnumerable<string> rules) : base(Loc.T("Valori equivalenti (sperimentale)"), 860, 680)
    {
        _filt = filt;
        _rules.Text = string.Join("\n", rules) + (rules.Any() ? "\n" : "");
        Ui.Fill(_field, filt.Ds.Columns, currentField);
        var top = new DockPanel();
        var th = Ui.Stack(4, Ui.Bold(Loc.T("Equivalenze")),
            Ui.Hint(Loc.T("Una regola per riga, con i valori separati da «=». I valori di una regola vengono trattati come uno solo in filtri, conteggi, raggruppamenti e intestazione, in tutte le colonne. Maiuscole, spazi e asterisco non contano.")),
            Ui.Hint(Loc.T("Esempio:  Via Pimo Maggio = Via 1 Maggio")));
        DockPanel.SetDock(th, Dock.Top);
        top.Children.Add(th);
        top.Children.Add(_rules);

        var bottom = new DockPanel();
        var bh = Ui.Stack(4, Ui.Bold(Loc.T("Proposte")),
            Ui.Row(Ui.Label(Loc.T("Colonna:")), _field, Ui.Btn(Loc.T("Trova valori simili"), FindSimilar), _found),
            Ui.Hint(Loc.T("Propone valori che differiscono per una lettera o per un numero scritto male (es. «pimo» e «1»). Controlla ogni proposta prima di aggiungerla: valori diversi con nomi simili vanno lasciati separati. Fai clic sulle proposte da accettare.")));
        DockPanel.SetDock(bh, Dock.Top);
        bottom.Children.Add(bh);
        var add = Ui.Row(Ui.Btn(Loc.T("Seleziona tutte"), () => _sugg.SelectAll()), Ui.Btn(Loc.T("Aggiungi le selezionate alle equivalenze"), AddSelected));
        DockPanel.SetDock(add, Dock.Bottom);
        bottom.Children.Add(add);
        bottom.Children.Add(new Border { BorderBrush = Ui.Border, BorderThickness = new Thickness(1), Child = _sugg });

        var g = new Grid { RowDefinitions = new RowDefinitions("*,12,*") };
        g.Children.Add(top);
        Grid.SetRow(bottom, 2);
        g.Children.Add(bottom);
        Build(g);
    }

    internal void FindSimilar()
    {
        if (_field.SelectedItem is not string f) return;
        var s = Equivalence.Suggest(_filt.DistinctLabels(f));
        _sugg.ItemsSource = s;
        _found.Text = s.Count == 0 ? Loc.T("nessuna proposta") : Loc.N(s.Count, "{0} proposta", "{0} proposte");
    }

    void AddSelected()
    {
        var chosen = _sugg.SelectedItems?.OfType<string>().ToList() ?? new();
        foreach (var it in chosen) Append(_rules, it);
        _sugg.ItemsSource = (_sugg.ItemsSource as IEnumerable<string> ?? Enumerable.Empty<string>()).Except(chosen).ToList();
    }
}

/// Elenchi di percorsi fissi per i database e per i profili (file o cartelle).
sealed class PathsDialog : DialogWindow
{
    readonly TextBox _dbs = new() { AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap };
    readonly TextBox _profiles = new() { AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap };
    public List<string> Databases => Lines(_dbs);
    public List<string> Profiles => Lines(_profiles);

    public PathsDialog(IEnumerable<string> dbs, IEnumerable<string> profiles, string currentDb, string sharedFile, int sharedCount) : base(Loc.T("Percorsi fissi"), 820, 620)
    {
        _dbs.Text = string.Join("\n", dbs);
        _profiles.Text = string.Join("\n", profiles);
        Control Box(string title, TextBox t, params Control[] buttons)
        {
            var d = new DockPanel();
            var h = Ui.Bold(title);
            DockPanel.SetDock(h, Dock.Top);
            d.Children.Add(h);
            var bar = Ui.Row(buttons);
            DockPanel.SetDock(bar, Dock.Bottom);
            d.Children.Add(bar);
            d.Children.Add(t);
            return d;
        }
        var addCurrent = Ui.Btn(Loc.T("Aggiungi il database aperto"), () => { if (currentDb != "") Append(_dbs, currentDb); });
        addCurrent.IsEnabled = currentDb != "";
        var g = new Grid { RowDefinitions = new RowDefinitions("Auto,*,12,*") };
        g.Children.Add(Ui.Hint(Loc.F("Oltre a questi, valgono per tutti gli utenti i percorsi scritti nel file «{0}» (sezioni [database] e [profiles]).", sharedFile) + " " +
                               (sharedCount > 0 ? Loc.N(sharedCount, "Ora contiene {0} percorso.", "Ora contiene {0} percorsi.") : Loc.T("Al momento il file non c'è.")) + " " +
                               Loc.T("Sono ammessi percorsi di rete (\\\\server\\cartella su Windows, /mnt/nas su Linux).")));
        var b1 = Box(Loc.T("Database (uno per riga): compaiono nel menu a tendina «Database»"), _dbs,
            Ui.Btn(Loc.T("Aggiungi file…"), async () => { foreach (var f in await Ui.OpenFiles(this, Loc.T("Database da aggiungere"), Ui.Type(Loc.T("Database Access"), "*.mdb", "*.accdb"))) Append(_dbs, f); }),
            addCurrent);
        Grid.SetRow(b1, 1); g.Children.Add(b1);
        var b2 = Box(Loc.T("Profili: file .json o cartelle che li contengono (uno per riga)"), _profiles,
            Ui.Btn(Loc.T("Aggiungi file…"), async () => { foreach (var f in await Ui.OpenFiles(this, Loc.T("Profili da aggiungere"), Ui.Type(Loc.T("Profilo di estrazione"), "*.json"))) Append(_profiles, f); }),
            Ui.Btn(Loc.T("Aggiungi cartella…"), async () => { if (await Ui.PickFolder(this, Loc.T("Cartella con i profili (.json)")) is string d) Append(_profiles, d); }));
        Grid.SetRow(b2, 3); g.Children.Add(b2);
        Build(g);
    }
}

/// Personalizzazione di ciò che viene stampato: testi, nomi delle colonne, colori.
sealed class TextsDialog : DialogWindow
{
    sealed class Entry { public string Key, Label, Default; public TextBox Box; }
    readonly List<Entry> _texts = new(), _cols = new(), _colors = new();
    readonly TabControl _tabs = new();

    public Dictionary<string, string> Texts { get; } = new();
    public Dictionary<string, string> ColumnTitles { get; } = new();
    public Dictionary<string, string> Colors { get; } = new();

    static readonly string[] Palette =
    {
        "#1F3B5C", "#0B5394", "#2E7D32", "#6A1B9A", "#B71C1C", "#E65100", "#37474F", "#000000",
        "#DCE6F1", "#F5F7FA", "#D9F2DC", "#FFF2C2", "#FFD27A", "#E6DCFA", "#FDE2E2", "#E0F2F1",
        "#A0E0FF", "#C8E6C9", "#FFE0B2", "#F8BBD0", "#D1C4E9", "#FFFFFF", "#EEEEEE", "#CFD8DC",
    };

    public TextsDialog(PdfOptions o, IEnumerable<string> columns) : base(Loc.T("Testi, nomi delle colonne e colori del PDF"), 980, 720)
    {
        foreach (var t in PdfTexts.All)
            _texts.Add(new Entry { Key = t.Key, Label = Loc.T(t.Description), Default = PdfTexts.Default(t.Key), Box = new TextBox { Text = o.Texts.TryGetValue(t.Key, out var v) ? v : PdfTexts.Default(t.Key) } });
        foreach (var c in columns)
            _cols.Add(new Entry { Key = c, Label = c, Default = Txt.PrettyName(c), Box = new TextBox { Text = o.ColumnName(c) } });
        foreach (var c in PdfTexts.Colors)
        {
            var (r, g, b) = PdfTexts.Color(o, c.Key);
            _colors.Add(new Entry { Key = c.Key, Label = Loc.T(c.Description), Default = c.Default, Box = new TextBox { Text = $"#{r:X2}{g:X2}{b:X2}", Width = 100 } });
        }
        _tabs.Items.Add(new TabItem { Header = Loc.T("Testi"), Content = Page(_texts, Loc.T("Ogni testo stampato nel PDF. Le parole tra graffe, come {n} o {data}, vengono sostituite al momento della stampa. Lascia vuoto un testo per non stamparlo."), false) });
        _tabs.Items.Add(new TabItem { Header = Loc.T("Nomi delle colonne"), Content = Page(_cols, Loc.T("Il nome con cui ogni colonna compare nel PDF e nell'anteprima."), false) });
        _tabs.Items.Add(new TabItem { Header = Loc.T("Colori"), Content = Page(_colors, Loc.T("Colori di titoli, tabella e righe evidenziate: scrivi il codice #RRGGBB o scegli dalla tavolozza."), true) });
        Build(_tabs, Ui.Btn(Loc.T("Ripristina i predefiniti di questa scheda"), ResetPage));
    }

    Control Page(List<Entry> entries, string hint, bool colors)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(colors ? "*,Auto,Auto" : "*,*"), Margin = new Thickness(4) };
        int row = 0;
        foreach (var e in entries)
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = e.Label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 10, 3) };
            Grid.SetRow(label, row); g.Children.Add(label);
            e.Box.Margin = new Thickness(0, 3);
            Grid.SetRow(e.Box, row); Grid.SetColumn(e.Box, 1); g.Children.Add(e.Box);
            void MarkChanged() => e.Box.FontWeight = (e.Box.Text ?? "") != e.Default ? FontWeight.Bold : FontWeight.Normal;
            e.Box.TextChanged += (_, _) => MarkChanged();
            MarkChanged();
            if (colors)
            {
                var swatch = new Button { Width = 70, Height = 28, Margin = new Thickness(8, 3, 0, 3), BorderBrush = Ui.Border };
                void Paint() { try { swatch.Background = new SolidColorBrush(Color.Parse(e.Box.Text ?? "")); } catch (FormatException) { swatch.Background = Brushes.Transparent; } }
                e.Box.TextChanged += (_, _) => Paint();
                Paint();
                var wrap = new WrapPanel { Width = 8 * 30 };
                foreach (var hex in Palette)
                {
                    var p = new Button { Width = 26, Height = 22, Margin = new Thickness(2), Background = new SolidColorBrush(Color.Parse(hex)), BorderBrush = Ui.Border };
                    ToolTip.SetTip(p, hex);
                    p.Click += (_, _) => e.Box.Text = hex;
                    wrap.Children.Add(p);
                }
                swatch.Flyout = new Flyout { Content = wrap };
                Grid.SetRow(swatch, row); Grid.SetColumn(swatch, 2); g.Children.Add(swatch);
            }
            row++;
        }
        var dock = new DockPanel();
        var h = Ui.Hint(hint);
        DockPanel.SetDock(h, Dock.Top);
        dock.Children.Add(h);
        dock.Children.Add(new ScrollViewer { Content = g });
        return dock;
    }

    void ResetPage()
    {
        var list = _tabs.SelectedIndex switch { 0 => _texts, 1 => _cols, _ => _colors };
        foreach (var e in list) e.Box.Text = e.Default;
    }

    /// Salva solo ciò che differisce dai predefiniti (così i profili restano piccoli e leggibili).
    protected override void OnOk()
    {
        foreach (var e in _texts) if ((e.Box.Text ?? "") != e.Default) Texts[e.Key] = e.Box.Text ?? "";
        foreach (var e in _cols) { var v = (e.Box.Text ?? "").Trim(); if (v != "" && v != e.Default) ColumnTitles[e.Key] = v; }
        foreach (var e in _colors)
        {
            var v = (e.Box.Text ?? "").Trim();
            if (System.Text.RegularExpressions.Regex.IsMatch(v, "^#[0-9A-Fa-f]{6}$") && !string.Equals(v, e.Default, StringComparison.OrdinalIgnoreCase)) Colors[e.Key] = v.ToUpperInvariant();
        }
    }
}

/// Impostazioni generali: lingua, cartella dei profili, percorsi fissi, cartelle del programma.
/// Storico, servizio ed evidenziazione restano nella scheda 6, perché dipendono dal database aperto.
sealed class SettingsDialog : DialogWindow
{
    static readonly string[] Langs = { "", "it", "en" };
    readonly ComboBox _lang = Ui.Combo(260);
    readonly TextBox _profiles = new() { MinWidth = 420 };
    public string Language => Langs[Math.Max(0, _lang.SelectedIndex)];
    public string ProfilesFolder => (_profiles.Text ?? "").Trim();

    public SettingsDialog(string language, string profilesFolder, string defaultProfiles, Func<Task> editPaths) : base(Loc.T("Impostazioni"), 760, 600)
    {
        _lang.ItemsSource = new[] { Loc.T("Automatica (lingua del sistema)"), "Italiano", "English" };
        _lang.SelectedIndex = Math.Max(0, Array.IndexOf(Langs, language));
        _profiles.Text = profilesFolder;
        _profiles.PlaceholderText = defaultProfiles;
        Control Folder(string label, string path) => Ui.Row(Ui.Label(label), new SelectableTextBlock { Text = path, VerticalAlignment = VerticalAlignment.Center },
            Ui.Btn(Loc.T("Apri"), () => { try { Directory.CreateDirectory(path); Platform.Open(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { } }));
        Build(Ui.Scroll(Ui.Stack(0,
            Ui.Group(Loc.T("Lingua"),
                Ui.Row(Ui.Label(Loc.T("Lingua del programma e dei testi predefiniti del PDF:")), _lang)),
            Ui.Group(Loc.T("Profili"),
                Ui.Label(Loc.T("Cartella dei profili (quelli che contiene compaiono nel menu «Profilo»):")),
                Ui.Row(_profiles, Ui.Btn(Loc.T("Sfoglia…"), async () => { if (await Ui.PickFolder(this, Loc.T("Cartella dei profili")) is string d) _profiles.Text = d; })),
                Ui.Hint(Loc.F("Se vuota: {0}", defaultProfiles)),
                Ui.Hint(Loc.T("I profili salvati contengono una copia del logo: funzionano anche su un altro computer. «Esporta aspetto PDF…» salva solo intestazione, logo, testi, colori e opzioni del PDF, da applicare a qualsiasi database con «Apri…».")),
                Ui.Row(Ui.Btn(Loc.T("Percorsi fissi di database e profili…"), async () => await editPaths()))),
            Ui.Group(Loc.T("Cartelle del programma"),
                Folder(Loc.T("Impostazioni:"), Settings.Dir),
                Folder(Loc.T("Dati di questo computer (storico locale, loghi dei profili):"), Settings.DataDir)),
            Ui.Hint(Loc.T("Storico, servizio di controllo ed evidenziazione delle novità si impostano nella scheda «6. Novità».")),
            Ui.Group(Loc.T("Informazioni"), Ui.Hint($"{K.AppName} {K.AppVersion} · {K.RepoUrl}")))));
    }
}
