// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Piccoli strumenti per costruire l'interfaccia da codice e finestre di messaggio.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;

namespace AccessPdfExtractor;

static class Ui
{
    public static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#1F3B5C"));
    public static readonly IBrush HintBrush = new SolidColorBrush(Color.Parse("#4A5560"));
    public static readonly IBrush Blue = new SolidColorBrush(Color.Parse("#0B5394"));
    public static readonly IBrush Grey = new SolidColorBrush(Color.Parse("#8A96A3"));
    public static readonly IBrush GroupBg = new SolidColorBrush(Color.Parse("#DCE6F1"));
    public static readonly IBrush Border = new SolidColorBrush(Color.Parse("#C9D1DA"));
    public static readonly IBrush Text = new SolidColorBrush(Color.Parse("#1B1F24"));

    /// Righe compatte per gli elenchi lunghi (campi, valori, colonne).
    public static T Compact<T>(T list) where T : ListBox
    {
        list.Styles.Add(new Avalonia.Styling.Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Avalonia.Styling.Setter(ListBoxItem.PaddingProperty, new Thickness(6, 1)), new Avalonia.Styling.Setter(ListBoxItem.MinHeightProperty, 0d) },
        });
        list.Styles.Add(new Avalonia.Styling.Style(x => x.OfType<CheckBox>())
        {
            Setters = { new Avalonia.Styling.Setter(CheckBox.MinHeightProperty, 26d) },
        });
        return list;
    }

    public static Button Btn(string text, Action click)
    {
        var b = new Button { Content = text, Padding = new Thickness(10, 4), VerticalAlignment = VerticalAlignment.Center };
        b.Click += (_, _) => click();
        return b;
    }

    public static TextBlock Label(string text, double left = 0) =>
        new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(left, 0, 6, 0) };

    public static TextBlock Hint(string text) =>
        new() { Text = text, Foreground = HintBrush, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 2, 0, 2) };

    public static TextBlock Bold(string text, double size = 13) =>
        new() { Text = text, FontWeight = FontWeight.SemiBold, Foreground = Accent, FontSize = size, TextWrapping = TextWrapping.Wrap };

    /// Riquadro con titolo (equivalente di un GroupBox).
    public static Border Group(string title, params Control[] content)
    {
        var sp = new StackPanel { Spacing = 6 };
        sp.Children.Add(Bold(title));
        foreach (var c in content) sp.Children.Add(c);
        return new Border
        {
            BorderBrush = Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5),
            Padding = new Thickness(12, 8), Margin = new Thickness(0, 0, 0, 10), Child = sp,
        };
    }

    public static WrapPanel Row(params Control[] cs)
    {
        var w = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var c in cs) { c.Margin = new Thickness(c.Margin.Left, 2, 8, 2); w.Children.Add(c); }
        return w;
    }

    public static StackPanel Stack(double spacing, params Control[] cs)
    {
        var s = new StackPanel { Spacing = spacing };
        foreach (var c in cs) s.Children.Add(c);
        return s;
    }

    public static ScrollViewer Scroll(Control c) => new() { Content = c, Padding = new Thickness(10, 8, 14, 8), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

    public static ComboBox Combo(double width = 240) => new() { MinWidth = width, MaxWidth = 520, VerticalAlignment = VerticalAlignment.Center };

    public static void Fill(ComboBox cb, IEnumerable<object> items, object select = null)
    {
        var list = items.ToList();
        cb.ItemsSource = list;
        cb.SelectedItem = select != null && list.Contains(select) ? select : list.FirstOrDefault();
    }

    public static CheckBox Check(string text, bool on = false) => new() { Content = text, IsChecked = on, VerticalAlignment = VerticalAlignment.Center };

    public static bool On(this CheckBox c) => c.IsChecked == true;
    public static bool On(this RadioButton c) => c.IsChecked == true;

    // ------------------------------------------------------------------ finestre di messaggio
    public enum Kind { Info, Warning, Error, Question }

    /// Messaggio con pulsanti; restituisce il pulsante scelto. helpAnchor: aggiunge «Come risolvere» che apre la guida.
    public static async Task<string> Message(Window owner, string text, Kind kind = Kind.Info, string[] buttons = null, string helpAnchor = null)
    {
        buttons ??= new[] { "OK" };
        string result = buttons.Last();
        var w = new Window
        {
            Title = K.AppName, SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, MaxWidth = 640,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
        };
        var icon = kind switch { Kind.Error => "⛔", Kind.Warning => "⚠", Kind.Question => "?", _ => "ℹ" };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        if (helpAnchor != null)
        {
            var h = Btn(Loc.T("Come risolvere…"), () => HelpWindow.Show(owner, helpAnchor));
            h.Margin = new Thickness(0, 0, 30, 0);
            bar.Children.Add(h);
        }
        foreach (var b in buttons)
        {
            var btn = Btn(b, () => { result = b; w.Close(); });
            btn.MinWidth = 90;
            btn.HorizontalContentAlignment = HorizontalAlignment.Center;
            if (b == buttons[0]) btn.IsDefault = true;
            if (b == buttons.Last()) btn.IsCancel = true;
            bar.Children.Add(btn);
        }
        w.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 14,
                    Children =
                    {
                        new TextBlock { Text = icon, FontSize = 26, VerticalAlignment = VerticalAlignment.Top },
                        new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 540, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
                bar,
            },
        };
        await w.ShowDialog(owner);
        return result;
    }

    public static Task Error(Window owner, string text, string helpAnchor = null) => Message(owner, text, Kind.Error, helpAnchor: helpAnchor);
    public static Task Warn(Window owner, string text) => Message(owner, text, Kind.Warning);
    public static async Task<bool> Ask(Window owner, string text) =>
        await Message(owner, text, Kind.Question, new[] { Loc.T("Sì"), Loc.T("No") }) == Loc.T("Sì");

    // ------------------------------------------------------------------ scelta dei file
    public static FilePickerFileType Type(string name, params string[] patterns) => new(name) { Patterns = patterns };

    public static async Task<string> OpenFile(Window owner, string title, string startDir, params FilePickerFileType[] types)
    {
        var opts = new FilePickerOpenOptions { Title = title, AllowMultiple = false, FileTypeFilter = types.Append(Type(Loc.T("Tutti i file"), "*")).ToList() };
        if (startDir != null && Directory.Exists(startDir)) opts.SuggestedStartLocation = await owner.StorageProvider.TryGetFolderFromPathAsync(startDir);
        var r = await owner.StorageProvider.OpenFilePickerAsync(opts);
        return r.Count > 0 ? r[0].TryGetLocalPath() : null;
    }

    public static async Task<List<string>> OpenFiles(Window owner, string title, params FilePickerFileType[] types)
    {
        var r = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = true, FileTypeFilter = types.ToList() });
        return r.Select(f => f.TryGetLocalPath()).Where(p => p != null).ToList();
    }

    public static async Task<string> SaveFile(Window owner, string title, string startDir, string fileName, string ext, FilePickerFileType type)
    {
        var opts = new FilePickerSaveOptions { Title = title, SuggestedFileName = fileName, DefaultExtension = ext, FileTypeChoices = new[] { type }, ShowOverwritePrompt = true };
        if (startDir != null && Directory.Exists(startDir)) opts.SuggestedStartLocation = await owner.StorageProvider.TryGetFolderFromPathAsync(startDir);
        var f = await owner.StorageProvider.SaveFilePickerAsync(opts);
        return f?.TryGetLocalPath();
    }

    public static async Task<string> PickFolder(Window owner, string title)
    {
        var r = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return r.Count > 0 ? r[0].TryGetLocalPath() : null;
    }

    public static string SafeFilename(string s)
    {
        s = System.Text.RegularExpressions.Regex.Replace(s, @"[\\/:*?""<>|]+", " ").Trim();
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ");
        return s.Length == 0 ? Loc.T("estrazione") : s[..Math.Min(80, s.Length)];
    }
}
