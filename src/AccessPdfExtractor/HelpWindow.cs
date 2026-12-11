// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Guida integrata: manuale completo con indice, ricerca, immagini e risoluzione dei problemi; apertura del manuale PDF.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AccessPdfExtractor;

/// Testo e immagini del manuale, inclusi nel programma come risorse .NET (funziona anche da riga di comando).
public static class Manual
{
    static readonly System.Reflection.Assembly Asm = typeof(Manual).Assembly;
    static readonly Dictionary<string, string> Names =
        Asm.GetManifestResourceNames().ToDictionary(n => n.Replace('\\', '/'), n => n, StringComparer.OrdinalIgnoreCase);

    static Stream Open(string name) => Names.TryGetValue(name, out var real) ? Asm.GetManifestResourceStream(real) : null;

    public static List<ManualBlock> Load(string lang)
    {
        using var s = Open($"Docs/{(lang == "en" ? "en" : "it")}.md") ?? throw new FileNotFoundException("manual");
        return ManualDoc.Parse(new StreamReader(s).ReadToEnd());
    }

    public static byte[] Image(string name)
    {
        foreach (var lang in new[] { Loc.Lang, Loc.En ? "it" : "en" })
        {
            using var s = Open($"Docs/images/{lang}/{name}");
            if (s == null) continue;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
        return null;
    }
}

public sealed class HelpWindow : Window
{
    static HelpWindow _open;
    readonly List<ManualBlock> _blocks = Manual.Load(Loc.Lang);
    readonly Dictionary<string, Control> _anchors = new();
    readonly ListBox _toc = new();
    readonly StackPanel _content = new() { Spacing = 8, Margin = new Thickness(24, 16, 30, 40), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
    readonly ScrollViewer _scroll = new();
    readonly TextBox _search = new() { PlaceholderText = Loc.T("Cerca nel manuale…") };
    int _lastHit = -1;

    sealed record TocItem(string Text, string Id, int Level)
    {
        public override string ToString() => (Level == 1 ? "" : Level == 2 ? "    " : "        ") + Text;
    }

    /// Apre la guida (una sola finestra) e va alla sezione indicata.
    public static void Show(Window owner, string anchor)
    {
        if (_open == null) { _open = new HelpWindow(); _open.Closed += (_, _) => _open = null; _open.Show(); }
        else _open.Activate();
        if (anchor != null) _open.GoTo(anchor);
    }

    HelpWindow()
    {
        Title = $"{K.AppName} – {Loc.T("Guida")}";
        Width = 1180; Height = 860; MinWidth = 700; MinHeight = 480;
        try { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://AccessPdfExtractor/Assets/app.ico"))); } catch { /* icona facoltativa */ }
        Render();
        var items = _blocks.Where(b => b.Kind == BlockKind.Heading).Select(b => new TocItem(b.Text, b.Id, b.Level)).ToList();
        _toc.ItemsSource = items;
        _toc.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<TocItem>((t, _) => t == null ? new TextBlock() : new TextBlock
        {
            Text = t.Text, Margin = new Thickness((t.Level - 1) * 14, 0, 0, 0), TextWrapping = TextWrapping.Wrap,
            FontWeight = t.Level == 1 ? FontWeight.SemiBold : FontWeight.Normal, Foreground = t.Level == 1 ? Ui.Accent : Ui.Text,
        });
        _toc.SelectionChanged += (_, _) => { if (_toc.SelectedItem is TocItem t) GoTo(t.Id, fromToc: true); };
        _search.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Find(); };
        _scroll.Content = _content;

        var bar = Ui.Row(_search, Ui.Btn(Loc.T("Cerca"), Find),
            Ui.Btn(Loc.T("Risoluzione dei problemi"), () => GoTo("problemi")),
            Ui.Btn(Loc.T("Apri il manuale in PDF"), async () => await OpenPdf(this)),
            Ui.Btn(Loc.T("Salva il manuale in PDF…"), async () => await SavePdf(this)));
        _search.Width = 260;
        bar.Margin = new Thickness(10, 8);
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("300,4,*") };
        g.Children.Add(new Border { BorderBrush = Ui.Border, BorderThickness = new Thickness(0, 0, 1, 0), Child = _toc });
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(splitter, 1); g.Children.Add(splitter);
        Grid.SetColumn(_scroll, 2); g.Children.Add(_scroll);
        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        root.Children.Add(g);
        Content = root;
    }

    void Render()
    {
        foreach (var b in _blocks)
        {
            Control c = b.Kind switch
            {
                BlockKind.Heading => new SelectableTextBlock
                {
                    Text = b.Text, FontWeight = FontWeight.Bold, Foreground = b.Level <= 2 ? Ui.Accent : Brushes.Black, TextWrapping = TextWrapping.Wrap,
                    FontSize = b.Level == 1 ? 26 : b.Level == 2 ? 19 : 15.5, Margin = new Thickness(0, b.Level == 1 ? 28 : 14, 0, 2),
                },
                BlockKind.Paragraph => Rich(b.Text),
                BlockKind.Bullets or BlockKind.Numbered => List(b),
                BlockKind.Note => new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#EEF3F9")), BorderBrush = Ui.Accent, BorderThickness = new Thickness(4, 0, 0, 0),
                    Padding = new Thickness(14, 10), Child = Rich(b.Text),
                },
                BlockKind.Code => new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#F3F4F6")), Padding = new Thickness(12, 8),
                    Child = new SelectableTextBlock { Text = string.Join("\n", b.Items), FontFamily = new FontFamily("Consolas, Cascadia Mono, DejaVu Sans Mono, Liberation Mono, monospace"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap },
                },
                BlockKind.Image => Picture(b),
                BlockKind.Link => LinkButton(b),
                _ => new TextBlock(),
            };
            if (b.Kind == BlockKind.Heading) _anchors[b.Id] = c;
            _content.Children.Add(c);
        }
    }

    static SelectableTextBlock Rich(string text)
    {
        var tb = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21 };
        foreach (var (kind, t) in ManualDoc.Inlines(text))
        {
            var run = new Run(t);
            if (kind == ManualDoc.Run.Bold) run.FontWeight = FontWeight.Bold;
            if (kind == ManualDoc.Run.Italic) run.FontStyle = FontStyle.Italic;
            if (kind == ManualDoc.Run.Code) { run.FontFamily = new FontFamily("Consolas, Cascadia Mono, DejaVu Sans Mono, Liberation Mono, monospace"); run.Background = new SolidColorBrush(Color.Parse("#EEF0F3")); }
            tb.Inlines!.Add(run);
        }
        return tb;
    }

    static Control List(ManualBlock b)
    {
        var sp = new StackPanel { Spacing = 4, Margin = new Thickness(6, 0, 0, 0) };
        for (int i = 0; i < b.Items.Count; i++)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("28,*") };
            g.Children.Add(new TextBlock { Text = b.Kind == BlockKind.Numbered ? $"{i + 1}." : "•", FontWeight = FontWeight.Bold, Foreground = Ui.Accent, FontSize = 14 });
            var t = Rich(b.Items[i]);
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            sp.Children.Add(g);
        }
        return sp;
    }

    static Control Picture(ManualBlock b)
    {
        var bytes = Manual.Image(b.Target);
        var sp = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) };
        if (bytes != null)
        {
            var bmp = new Bitmap(new MemoryStream(bytes));
            sp.Children.Add(new Border
            {
                BorderBrush = Ui.Border, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left,
                Child = new Image { Source = bmp, Stretch = Stretch.Uniform, MaxWidth = Math.Min(860, bmp.PixelSize.Width), MaxHeight = 640 },
            });
        }
        if (b.Text != "") sp.Children.Add(new TextBlock { Text = b.Text, FontStyle = FontStyle.Italic, Foreground = Ui.HintBrush, TextWrapping = TextWrapping.Wrap, MaxWidth = 860 });
        return sp;
    }

    Control LinkButton(ManualBlock b)
    {
        var btn = new Button { Content = "→ " + b.Text, Classes = { "link" }, Padding = new Thickness(0), Background = Brushes.Transparent, Foreground = Ui.Blue, BorderThickness = new Thickness(0), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
        btn.Click += (_, _) => GoTo(b.Target);
        return btn;
    }

    void GoTo(string id, bool fromToc = false)
    {
        if (!_anchors.TryGetValue(id, out var c))
            c = _anchors.FirstOrDefault(kv => kv.Key.StartsWith(id, StringComparison.OrdinalIgnoreCase)).Value;
        if (c == null) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var p = c.TranslatePoint(new Point(0, 0), _content);
            if (p != null) _scroll.Offset = new Vector(0, Math.Max(0, p.Value.Y - 8));
        }, Avalonia.Threading.DispatcherPriority.Background);
        if (!fromToc && _toc.ItemsSource is List<TocItem> items) _toc.SelectedItem = items.FirstOrDefault(t => _anchors.GetValueOrDefault(t.Id) == c);
    }

    /// Cerca il testo nel manuale e porta al blocco successivo che lo contiene.
    void Find()
    {
        var needle = (_search.Text ?? "").Trim();
        if (needle == "") return;
        for (int k = 1; k <= _blocks.Count; k++)
        {
            int i = (_lastHit + k) % _blocks.Count;
            var b = _blocks[i];
            var text = b.Text + " " + string.Join(" ", b.Items);
            if (!text.Contains(needle, StringComparison.CurrentCultureIgnoreCase)) continue;
            _lastHit = i;
            var c = _content.Children[i];
            var p = c.TranslatePoint(new Point(0, 0), _content);
            if (p != null) _scroll.Offset = new Vector(0, Math.Max(0, p.Value.Y - 40));
            return;
        }
        Title = $"{K.AppName} – {Loc.T("Guida")} – " + Loc.F("«{0}» non trovato", needle);
    }

    static byte[] BuildPdf() => ManualPdf.Build(Manual.Load(Loc.Lang), Manual.Image, Loc.Lang);

    static string PdfName => Loc.En ? "AccessPDF-Extractor-Manual.pdf" : "AccessPDF-Extractor-Manuale.pdf";

    /// Crea il manuale PDF nella cartella temporanea e lo apre con il lettore predefinito.
    public static async Task OpenPdf(Window owner)
    {
        try
        {
            var path = Path.Combine(Path.GetTempPath(), PdfName);
            var bytes = await Task.Run(BuildPdf);
            await File.WriteAllBytesAsync(path, bytes);
            Platform.Open(path);
        }
        catch (Exception e) { await Ui.Error(owner, Loc.T("Impossibile creare il manuale PDF:") + "\n" + e.Message, "problemi-font"); }
    }

    static async Task SavePdf(Window owner)
    {
        var path = await Ui.SaveFile(owner, Loc.T("Salva il manuale in PDF"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), PdfName, "pdf", Ui.Type(Loc.T("Documento PDF"), "*.pdf"));
        if (path == null) return;
        try { await File.WriteAllBytesAsync(path, await Task.Run(BuildPdf)); }
        catch (Exception e) { await Ui.Error(owner, Loc.T("Impossibile creare il manuale PDF:") + "\n" + e.Message); }
    }
}
