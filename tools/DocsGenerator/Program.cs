// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Genera le immagini del manuale facendo girare la vera interfaccia senza schermo (Avalonia Headless),
// un PDF di esempio e i manuali PDF.  Uso, dalla cartella principale del repository:
//   dotnet run --project tools/DocsGenerator -c Release            (immagini + PDF di esempio + manuali)
//   dotnet run --project tools/DocsGenerator -c Release -- --pdf   (solo i manuali PDF)
// Usa cartelle temporanee per impostazioni e storico: non tocca quelle dell'utente.
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AccessPdfExtractor;
#pragma warning disable CS0618 // Bitmap.Save(string): va bene il formato PNG predefinito

static class Gen
{
    const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    static string Root = "";

    static int Main(string[] args)
    {
        Root = FindRoot();
        var tmp = Path.Combine(Path.GetTempPath(), "accesspdf-docs-" + Guid.NewGuid().ToString("N")[..8]);
        Environment.SetEnvironmentVariable("ACCESSPDF_SETTINGS_DIR", Path.Combine(tmp, "settings"));
        Environment.SetEnvironmentVariable("ACCESSPDF_DATA_DIR", Path.Combine(tmp, "data"));
        if (!args.Contains("--pdf"))
        {
            AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
            var cts = new CancellationTokenSource();
            Exception error = null;
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    // icona PNG per il menu delle applicazioni di Linux
                    using (var ico = new Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://AccessPdfExtractor/Assets/app.ico"))))
                        ico.Save(Path.Combine(Root, "packaging", "linux", "accesspdf-extractor.png"));
                    foreach (var lang in new[] { "it", "en" }) await Screens(lang, tmp);
                }
                catch (Exception e) { error = e; }
                finally { cts.Cancel(); }
            });
            Dispatcher.UIThread.MainLoop(cts.Token);
            if (error != null) { Console.Error.WriteLine(error); return 1; }
        }
        foreach (var lang in new[] { "it", "en" }) BuildManual(lang);
        try { Directory.Delete(tmp, true); } catch (IOException) { }
        return 0;
    }

    static string FindRoot()
    {
        var d = AppContext.BaseDirectory;
        while (d != null && !File.Exists(Path.Combine(d, "Directory.Build.props"))) d = Path.GetDirectoryName(d);
        return d ?? throw new InvalidOperationException("repository non trovato");
    }

    static T Get<T>(object o, string name) =>
        o.GetType().GetField(name, F) is { } f ? (T)f.GetValue(o) : (T)o.GetType().GetProperty(name, F)!.GetValue(o);
    static object Call(object o, string name, params object[] a) => o.GetType().GetMethod(name, F)!.Invoke(o, a);
    static async Task CallAsync(object o, string name, params object[] a) => await (Task)Call(o, name, a);

    static async Task Pause(int ms = 400)
    {
        await Task.Delay(ms);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();
    }

    /// Nelle immagini pubblicate non devono comparire percorsi, utente o computer reali: li sostituisce con un esempio generico.
    static List<Action> Mask(Window w, string lang)
    {
        var generic = lang == "it" ? @"C:\Users\utente\Documenti\AccessPDF\esempi" : @"C:\Users\user\Documents\AccessPDF\samples";
        var real = Path.Combine(Root, "samples");
        string Fix(string t) => t == null ? null : t
            .Replace(Settings.Dir, @"C:\Users\USER\AppData\Roaming\AccessPDF-Extractor", StringComparison.OrdinalIgnoreCase)
            .Replace(Settings.DataDir, @"C:\Users\USER\AppData\Local\AccessPDF-Extractor", StringComparison.OrdinalIgnoreCase)
            .Replace(@"C:\Users\USER\", lang == "it" ? @"C:\Users\utente\" : @"C:\Users\user\")
            .Replace(Settings.AppDir.TrimEnd('\\', '/'), @"C:\Program Files\AccessPDF Extractor", StringComparison.OrdinalIgnoreCase)
            .Replace(real, generic, StringComparison.OrdinalIgnoreCase)
            .Replace(Root.TrimEnd('\\', '/'), generic, StringComparison.OrdinalIgnoreCase)
            .Replace(Path.GetTempPath().TrimEnd('\\'), generic, StringComparison.OrdinalIgnoreCase)
            .Replace(Environment.MachineName, lang == "it" ? "PC-UFFICIO" : "OFFICE-PC", StringComparison.OrdinalIgnoreCase)
            .Replace(Environment.UserName, lang == "it" ? "utente" : "user", StringComparison.OrdinalIgnoreCase);
        var undo = new List<Action>();
        foreach (var v in w.GetVisualDescendants())
        {
            if (v is TextBlock tb && tb.Text is { } t1 && Fix(t1) != t1) { tb.Text = Fix(t1); undo.Add(() => tb.Text = t1); }
            else if (v is TextBox box && box.Text is { } t2 && Fix(t2) != t2) { box.Text = Fix(t2); undo.Add(() => box.Text = t2); }
        }
        return undo;
    }

    static async Task Shot(Window w, string lang, string name)
    {
        await Pause();
        var undo = Mask(w, lang);
        await Pause(150);
        var frame = w.CaptureRenderedFrame() ?? throw new InvalidOperationException("nessuna immagine per " + name);
        foreach (var u in undo) u();
        var dir = Path.Combine(Root, "docs", "images", lang);
        Directory.CreateDirectory(dir);
        frame.Save(Path.Combine(dir, name));
        Console.WriteLine($"  {lang}/{name}");
    }

    static async Task Until(Func<bool> cond, int timeoutMs = 20000)
    {
        for (int t = 0; t < timeoutMs && !cond(); t += 100) await Task.Delay(100);
        if (!cond()) throw new TimeoutException("condizione non raggiunta");
    }

    /// Logo d'esempio per l'intestazione (organizzazione inventata).
    static string MakeLogo(string lang)
    {
        var path = Path.Combine(Root, "samples", lang == "it" ? "logo-esempio.png" : "sample-logo.png");
        var rtb = new RenderTargetBitmap(new PixelSize(480, 140));
        using (var ctx = rtb.CreateDrawingContext())
        {
            ctx.FillRectangle(Brushes.White, new Rect(0, 0, 480, 140));
            ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#0B5394")), null, new Point(70, 70), 56, 56);
            ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#7FB3E6")), null, new Point(70, 70), 30, 30);
            var tf = new Typeface("Arial", FontStyle.Normal, FontWeight.Bold);
            ctx.DrawText(new FormattedText(lang == "it" ? "Centro Sportivo" : "Sports Centre", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 36, new SolidColorBrush(Color.Parse("#1F3B5C"))), new Point(145, 30));
            ctx.DrawText(new FormattedText(lang == "it" ? "Esempio" : "Example", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Arial"), 30, new SolidColorBrush(Color.Parse("#4A5560"))), new Point(147, 76));
        }
        rtb.Save(path);
        return path;
    }

    static async Task Screens(string lang, string tmp)
    {
        Console.WriteLine($"Immagini ({lang})");
        var db = Path.Combine(Root, "samples", lang == "it" ? "esempio_iscrizioni.mdb" : "sample_members.mdb");
        var table = lang == "it" ? "iscritti" : "members";
        string Col(string it, string en) => lang == "it" ? it : en;
        var logo = MakeLogo(lang);
        Directory.CreateDirectory(Path.Combine(tmp, "settings"));
        var settings = new System.Text.Json.Nodes.JsonObject
        {
            ["language"] = lang, ["history_place"] = "local", ["last_db"] = db, ["last_table"] = table, ["window"] = "0,0,1340,860,",
        };
        Settings.Save(settings);
        Loc.Set(lang);
        HistoryStore.Place = HistoryPlace.Local;

        // storico finto di 20 giorni fa: senza le ultime 6 iscrizioni e con due valori diversi
        var ds = Dataset.Load(db, table);
        var old = new Dataset { Path = ds.Path, Table = ds.Table, Columns = ds.Columns, AutoNumberColumns = ds.AutoNumberColumns, HyperlinkColumns = ds.HyperlinkColumns,
                                Rows = ds.Rows.Take(ds.Rows.Count - 6).Select(r => (string[])r.Clone()).ToList() };
        old.Rows[2][ds.ColIndex(Col("livello", "level"))] = Col("Base", "Beginner") == old.Rows[2][ds.ColIndex(Col("livello", "level"))] ? Col("Avanzato", "Advanced") : Col("Base", "Beginner");
        old.Rows[5][ds.ColIndex(Col("scadenza", "expires"))] = "01/2026";
        var store = new HistoryStore(db, table);
        store.Clear();
        store.Take(old, 6, DateTime.Now.AddDays(-20));

        var w = new MainWindow { Width = 1340, Height = 860 };
        w.Show();
        await Until(() => Get<Dataset>(w, "_ds") != null);
        await Pause(800);
        var tabs = Get<TabControl>(w, "_tabs");
        var fields = Get<ListBox>(w, "_lbFields");

        // 1. categorie
        SelectField(w, fields, Col("corso", "course"));
        await Pause();
        CheckValues(w, Col("Nuoto", "Swimming"), "Yoga");
        await Pause();
        await Shot(w, lang, "finestra-principale.png");
        await Shot(w, lang, "categorie.png");
        // valori simili
        Get<CheckBox>(w, "_chkSimilar").IsChecked = true;
        await Pause();
        SelectField(w, fields, Col("sede", "branch"));
        await Pause();
        await Shot(w, lang, "valori-simili.png");
        var eq = new EquivalenceDialog(Get<Filterer>(w, "_filt"), Col("sede", "branch"), Array.Empty<string>()) { Width = 860, Height = 640 };
        eq.Show(w);
        Call(eq, "FindSimilar");
        await Shot(eq, lang, "equivalenze.png");
        eq.Close();
        Get<CheckBox>(w, "_chkSimilar").IsChecked = false;
        Call(w, "ClearField");
        SelectField(w, fields, Col("corso", "course"));
        await Pause();

        // 2. condizioni
        tabs.SelectedIndex = 1;
        Call(w, "AddCondition", new Condition(Col("data_iscrizione", "enrolled_on"), K.OpGe, "2026"), true);
        Call(w, "AddCondition", new Condition(Col("scadenza", "expires"), K.OpLe, "12/2026"), true);
        await Pause(600);
        await Shot(w, lang, "condizioni.png");
        foreach (var r in Get<System.Collections.IList>(w, "_condRows").Cast<Control>().ToList()) { }
        // 3. colonne e ordine
        tabs.SelectedIndex = 2;
        var sorts = Get<List<(ComboBox Field, CheckBox Desc)>>(w, "_sortRows");
        sorts[0].Field.SelectedItem = Col("cognome", "last_name");
        sorts[1].Field.SelectedItem = Col("nome", "first_name");
        Get<ComboBox>(w, "_cbGroup").SelectedItem = Col("corso", "course");
        await Pause(600);
        await Shot(w, lang, "colonne.png");
        // 4. intestazione
        tabs.SelectedIndex = 3;
        Call(w, "SetLogo", logo, false);
        Get<TextBox>(w, "_txtTitle").Text = Col("Iscritti ai corsi", "Course members");
        Get<TextBox>(w, "_txtHeader").Text = Col("Centro Sportivo Esempio\nUfficio iscrizioni", "Example Sports Centre\nEnrollment office");
        Get<ComboBox>(w, "_cbHeaderField").SelectedItem = Col("corso", "course");
        await Pause(600);
        await Shot(w, lang, "intestazione.png");
        var spec = (ExtractionSpec)Call(w, "CollectSpec");
        var texts = new TextsDialog(spec.Pdf, Get<Dataset>(w, "_ds").Columns) { Width = 980, Height = 680 };
        texts.Show(w);
        await Shot(texts, lang, "testi.png");
        Get<TabControl>(texts, "_tabs").SelectedIndex = 2;
        await Shot(texts, lang, "colori.png");
        texts.Close();
        // 5. opzioni PDF
        tabs.SelectedIndex = 4;
        Get<ComboBox>(w, "_cbCase").SelectedIndex = 3;
        await Pause();
        await Shot(w, lang, "opzioni-pdf.png");
        // 6. novità
        tabs.SelectedIndex = 5;
        Get<CheckBox>(w, "_chkHl").IsChecked = true;
        Get<NumericUpDown>(w, "_numHlDays").Value = 14;
        Call(w, "RefreshAll");
        await Pause(800);
        await Shot(w, lang, "novita.png");
        var scroll = ((TabItem)tabs.Items[5]!).Content as ScrollViewer;
        scroll!.Offset = new Vector(0, 10000);
        await Pause(600);
        await Shot(w, lang, "storico.png");
        // percorsi fissi
        var paths = new PathsDialog(new[] { db, Col(@"\\nas\ufficio\iscrizioni.mdb", @"\\nas\office\members.mdb") }, new[] { Col(@"\\nas\ufficio\Profili", @"\\nas\office\Profiles") }, db, Settings.SharedFile, 0) { Width = 820, Height = 600 };
        paths.Show(w);
        await Shot(paths, lang, "percorsi.png");
        paths.Close();
        // impostazioni
        var settingsPage = new SettingsDialog("", "", Col(@"C:\Users\utente\Documenti\AccessPDF Extractor\Profiles", @"C:\Users\user\Documents\AccessPDF Extractor\Profiles"), () => Task.CompletedTask) { Width = 820, Height = 640 };
        settingsPage.Show(w);
        await Shot(settingsPage, lang, "impostazioni.png");
        settingsPage.Close();
        // messaggio d'errore con «Come risolvere»
        var msg = Ui.Message(w, Loc.T("Impossibile leggere il database:") + "\n\n" + Loc.T("Il file non sembra un database Microsoft Access (.mdb/.accdb)."), Ui.Kind.Error, helpAnchor: "problemi-database");
        await Pause(600);
        var dialog = w.OwnedWindows.LastOrDefault();
        if (dialog != null) { await Shot(dialog, lang, "errore.png"); dialog.Close(); }
        await msg;
        // guida
        HelpWindow.Show(w, null);
        await Pause(600);
        var help = Application.Current!.ApplicationLifetime is null ? null : Window.GetTopLevel(w) as Window;
        foreach (var win in HeadlessWindows()) if (win is HelpWindow hw) { hw.Width = 1180; hw.Height = 800; await Shot(hw, lang, "guida.png"); hw.Close(); }

        // PDF di esempio (con evidenziazione, logo e intestazione): reso come immagine da tools/render-pdf-preview.py
        spec = (ExtractionSpec)Call(w, "CollectSpec");
        spec.Pdf.CaseMode = K.CaseAsIs;
        PdfExport.Export(Get<Dataset>(w, "_ds"), spec, Path.Combine(Root, "docs", "images", lang, "pdf-esempio.pdf"), Get<Filterer>(w, "_filt"), Get<Highlights>(w, "_hl"));
        w.Close();
        store.Clear();
        await Pause();
    }

    static IEnumerable<Window> HeadlessWindows() =>
        typeof(HelpWindow).GetField("_open", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is Window w ? new[] { w } : Array.Empty<Window>();

    static void SelectField(MainWindow w, ListBox fields, string name)
    {
        var items = fields.ItemsSource!.Cast<object>().ToList();
        fields.SelectedItem = items.First(i => (string)i.GetType().GetField("Name")!.GetValue(i)! == name);
    }

    static void CheckValues(MainWindow w, params string[] labels)
    {
        var values = Get<ListBox>(w, "_lbValues");
        foreach (var it in values.ItemsSource!.Cast<object>().ToList())
        {
            var text = (string)it.GetType().GetField("Text")!.GetValue(it)!;
            if (labels.Any(l => text.StartsWith(l, StringComparison.OrdinalIgnoreCase))) Call(w, "OnValueChecked", it, true);
        }
        Call(w, "RefreshAll");
    }

    static void BuildManual(string lang)
    {
        Loc.Set(lang);
        var md = File.ReadAllText(Path.Combine(Root, "docs", "manual", lang + ".md"));
        byte[] Image(string name)
        {
            foreach (var l in new[] { lang, lang == "it" ? "en" : "it" })
            {
                var p = Path.Combine(Root, "docs", "images", l, name);
                if (File.Exists(p)) return File.ReadAllBytes(p);
            }
            return null;
        }
        var pdf = ManualPdf.Build(ManualDoc.Parse(md), Image, lang);
        var outp = Path.Combine(Root, "docs", lang == "it" ? "AccessPDF-Extractor-Manuale.pdf" : "AccessPDF-Extractor-Manual.pdf");
        File.WriteAllBytes(outp, pdf);
        Console.WriteLine($"Manuale: {outp}");
    }
}
