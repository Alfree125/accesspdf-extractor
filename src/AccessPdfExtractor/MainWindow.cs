// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Finestra principale: struttura, barra superiore, anteprima, barra inferiore.
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AccessPdfExtractor;

public sealed partial class MainWindow : Window
{
    const int PreviewLimit = 1000;
    internal readonly JsonObject _settings = Settings.Load();
    internal Dataset _ds;
    internal Filterer _filt;
    Dictionary<string, HashSet<string>> _valueSel = new();
    string _currentField;
    bool _sortByCount, _loading, _busy;
    readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    string _dbPath = "";
    List<string> _rules = new();

    // barra superiore e inferiore
    ComboBox _cbDb, _cbProfile, _cbTable;
    TextBlock _status;
    ProgressBar _progress;
    Button _btnPdf;
    internal TabControl _tabs;
    DataGrid _grid;
    TextBlock _lblCount;
    WrapPanel _legend;
    List<PreviewRow> _preview = new();
    List<string> _previewCols = new();

    internal sealed class PreviewRow
    {
        public string[] Cells;
        public IBrush[] Bg;
        public string[] Tips;
        public bool Group;
        public int Row = -1;
    }

    public MainWindow()
    {
        Loc.Set(_settings.Str("language"));
        Title = K.AppName;
        Width = 1340; Height = 880;
        MinWidth = 1000; MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://AccessPdfExtractor/Assets/app.ico"))); } catch { /* icona facoltativa */ }
        RestoreWindow();
        Content = BuildUi();
        _refreshTimer.Tick += (_, _) => { _refreshTimer.Stop(); RefreshAll(); };
        Closing += (_, _) => SaveWindow();
        Opened += async (_, _) => await Startup();
        KeyDown += (_, e) => { if (e.Key == Key.F1) HelpWindow.Show(this, null); };
    }

    // ================================================================== struttura
    Control BuildUi()
    {
        var root = new DockPanel();
        var top = BuildTop();
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        var bottom = BuildBottom();
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        _tabs = new TabControl { Margin = new Thickness(6, 0, 0, 0) };
        foreach (var t in new[] { TabCategories(), TabConditions(), TabColumns(), TabHeader(), TabPdf(), TabNews() }) _tabs.Items.Add(t);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("660,6,*"), Margin = new Thickness(6, 0, 8, 0) };
        grid.Children.Add(_tabs);
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Background = Brushes.Transparent };
        Grid.SetColumn(splitter, 1);
        grid.Children.Add(splitter);
        var preview = BuildPreview();
        Grid.SetColumn(preview, 2);
        grid.Children.Add(preview);
        root.Children.Add(grid);
        return root;
    }

    Control BuildTop()
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto,Auto,Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto"), Margin = new Thickness(10, 8, 10, 4) };
        void Put(Control c, int col, int row, int span = 1) { Grid.SetColumn(c, col); Grid.SetRow(c, row); Grid.SetColumnSpan(c, span); c.Margin = new Thickness(0, 2, 6, 2); g.Children.Add(c); }

        _cbDb = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = Loc.T("Scegli il database Access (.mdb / .accdb) con «Sfoglia…»") };
        _cbDb.SelectionChanged += async (_, _) =>
        {
            if (!_loading && _cbDb.SelectedItem is string p && !string.Equals(p, _dbPath, StringComparison.OrdinalIgnoreCase)) await OpenDb(p);
        };
        _cbProfile = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _cbProfile.SelectionChanged += async (_, _) =>
        {
            if (!_loading && _cbProfile.SelectedItem is ProfileItem { Path: not "" } pi) await LoadProfileFile(pi.Path);
        };
        _cbTable = Ui.Combo(200);
        _cbTable.SelectionChanged += async (_, _) => { if (!_loading && _cbTable.SelectedItem is string t && t != _ds?.Table) await LoadTable(t); };

        var refresh = Ui.Btn("⟳ " + Loc.T("Aggiorna"), async () => await RefreshDatabase());
        ToolTip.SetTip(refresh, Loc.T("Rilegge il database (per vedere le modifiche fatte in Access) e l'elenco dei profili, mantenendo filtri e opzioni."));

        Put(Ui.Label(Loc.T("Database:")), 0, 0);
        Put(_cbDb, 1, 0);
        Put(Ui.Btn(Loc.T("Sfoglia…"), async () => await ChooseDb()), 2, 0);
        Put(Ui.Label(Loc.T("Tabella:"), 8), 3, 0);
        Put(_cbTable, 4, 0);
        Put(refresh, 5, 0);
        Put(Ui.Btn(Loc.T("Percorsi fissi…"), async () => await EditPaths()), 6, 0);
        Put(BuildHelpButton(), 7, 0);
        Put(Ui.Label(Loc.T("Profilo:")), 0, 1);
        Put(_cbProfile, 1, 1);
        Put(Ui.Btn(Loc.T("Apri…"), async () => await LoadProfile()), 2, 1);
        Put(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children =
            {
                Ui.Btn(Loc.T("Salva profilo…"), async () => await SaveProfile()),
                Ui.Btn(Loc.T("Esporta aspetto PDF…"), async () => await SaveProfile(appearance: true)),
                Ui.Btn(Loc.T("Azzera tutto"), async () => await ResetAll()),
            },
        }, 3, 1, 4);
        Put(Ui.Btn("⚙ " + Loc.T("Impostazioni"), async () => await EditSettings()), 7, 1);
        return g;
    }

    /// Menu «Guida»: manuale, risoluzione dei problemi, manuale PDF, lingua, informazioni.
    Control BuildHelpButton()
    {
        var help = new Button { Content = "? " + Loc.T("Guida"), Padding = new Thickness(10, 4), FontWeight = FontWeight.SemiBold };
        var menu = new MenuFlyout();
        void Add(string text, Action a) { var mi = new MenuItem { Header = text }; mi.Click += (_, _) => a(); menu.Items.Add(mi); }
        Add(Loc.T("Manuale (F1)"), () => HelpWindow.Show(this, null));
        Add(Loc.T("Risoluzione dei problemi"), () => HelpWindow.Show(this, "problemi"));
        Add(Loc.T("Manuale in PDF"), async () => await HelpWindow.OpenPdf(this));
        menu.Items.Add(new Separator());
        var lang = new MenuItem { Header = Loc.T("Lingua / Language") };
        foreach (var (code, label) in new[] { ("", Loc.T("Automatica (lingua del sistema)")), ("it", "Italiano"), ("en", "English") })
        {
            var mi = new MenuItem { Header = (_settings.Str("language") == code ? "✓ " : "    ") + label };
            mi.Click += (_, _) => ChangeLanguage(code);
            lang.Items.Add(mi);
        }
        menu.Items.Add(lang);
        Add(Loc.T("Informazioni su AccessPDF Extractor"), async () => await Ui.Message(this,
            $"{K.AppName} {K.AppVersion}\n\n" + Loc.T("Estrazione filtrata da database Access (.mdb/.accdb) a PDF protetto, per Windows e Linux.") +
            $"\n\n{K.RepoUrl}\n\n" + Loc.T("Software libero distribuito con licenza GNU GPL versione 3. Nessuna garanzia.")));
        help.Flyout = menu;
        return help;
    }

    void ChangeLanguage(string code)
    {
        _settings["language"] = code;
        SaveWindow();
        Loc.Set(code);
        // ricrea la finestra con la nuova lingua, sullo stesso database e con le stesse scelte
        var spec = _ds != null ? CollectSpec() : null;
        var next = new MainWindow();
        next._pendingSpec = spec;
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d) d.MainWindow = next;
        next.Show();
        Close();
    }

    ExtractionSpec _pendingSpec;

    Control BuildBottom()
    {
        _status = new TextBlock { Text = Loc.T("Scegli il database Access (.mdb / .accdb) con «Sfoglia…»."), Foreground = Ui.HintBrush, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        _progress = new ProgressBar { IsIndeterminate = true, Width = 160, IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0) };
        _btnPdf = new Button { Content = Loc.T("Genera PDF…"), FontSize = 15, FontWeight = FontWeight.Bold, Padding = new Thickness(22, 8), Classes = { "accent" } };
        _btnPdf.Click += async (_, _) => await GeneratePdf();
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(12, 6, 12, 10) };
        g.Children.Add(_status);
        Grid.SetColumn(_progress, 1); g.Children.Add(_progress);
        Grid.SetColumn(_btnPdf, 2); g.Children.Add(_btnPdf);
        return g;
    }

    Control BuildPreview()
    {
        _lblCount = new TextBlock { FontWeight = FontWeight.Bold, FontSize = 14, Foreground = Ui.Accent, Margin = new Thickness(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap };
        _legend = new WrapPanel { IsVisible = false, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var t in new[] { "nuova", "modificata", "casella modificata", "evidenziata a mano" })
            _legend.Children.Add(new Border { BorderBrush = Ui.Border, BorderThickness = new Thickness(1), Padding = new Thickness(6, 1), Margin = new Thickness(0, 0, 6, 0), Child = new TextBlock { Text = Loc.T(t), FontSize = 12 } });
        _grid = new DataGrid
        {
            IsReadOnly = true, AutoGenerateColumns = false, SelectionMode = DataGridSelectionMode.Extended, HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.All, CanUserReorderColumns = false, CanUserSortColumns = false, RowHeight = 26,
            HorizontalGridLinesBrush = Ui.Border, VerticalGridLinesBrush = Ui.Border, BorderBrush = Ui.Border, BorderThickness = new Thickness(1),
        };
        var menu = new ContextMenu();
        void Add(string text, bool? on) { var mi = new MenuItem { Header = text }; mi.Click += async (_, _) => await MarkRows(on); menu.Items.Add(mi); }
        Add(Loc.T("Evidenzia"), true);
        Add(Loc.T("Non evidenziare"), false);
        Add(Loc.T("Evidenziazione automatica"), null);
        _grid.ContextMenu = menu;
        var panel = new DockPanel();
        var head = Ui.Stack(0, new TextBlock { Text = Loc.T("Anteprima dei dati estratti"), FontWeight = FontWeight.SemiBold }, _lblCount, _legend);
        DockPanel.SetDock(head, Dock.Top);
        panel.Children.Add(head);
        panel.Children.Add(_grid);
        return panel;
    }

    /// Una colonna dell'anteprima: sfondo e suggerimento per ogni casella (colori delle novità).
    DataGridColumn PreviewColumn(int k, string header, double width) => new DataGridTemplateColumn
    {
        Header = header,
        Width = new DataGridLength(width),
        CellTemplate = new FuncDataTemplate<PreviewRow>((r, _) =>
        {
            if (r == null) return new TextBlock();
            var tb = new TextBlock
            {
                Text = k < r.Cells.Length ? r.Cells[k] : "", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                FontWeight = r.Group ? FontWeight.Bold : FontWeight.Normal, Margin = new Thickness(6, 0),
            };
            var b = new Border { Background = r.Bg[k], Child = tb };
            if (r.Tips[k] is { Length: > 0 } tip) ToolTip.SetTip(b, tip);
            return b;
        }),
    };

    // ================================================================== finestra
    void RestoreWindow()
    {
        var parts = _settings.Str("window").Split(',');
        if (parts.Length != 5 || !parts.Take(4).All(p => int.TryParse(p, out _))) return;
        var (x, y, w, h) = (int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]));
        if (w < 600 || h < 400) return;
        Width = w; Height = h;
        if (x > -100 && y > -100) { WindowStartupLocation = WindowStartupLocation.Manual; Position = new PixelPoint(x, y); }
        if (parts[4] == "max") WindowState = WindowState.Maximized;
    }

    void SaveWindow()
    {
        _settings["window"] = $"{Position.X},{Position.Y},{(int)Width},{(int)Height},{(WindowState == WindowState.Maximized ? "max" : "")}";
        Settings.Save(_settings);
    }

    internal void SetStatus(string text) => _status.Text = text;
}
