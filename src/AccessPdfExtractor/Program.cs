// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Punto di avvio. Senza argomenti apre l'interfaccia; con argomenti lavora da riga di comando:
//   AccessPdfExtractor --profile PROFILO.json --pdf USCITA.pdf [--db DATABASE.mdb] [--password PW] [--log FILE.txt] [--lang it|en]
//   AccessPdfExtractor --snapshot [--db DATABASE.mdb] [--table TABELLA]
//   AccessPdfExtractor --service
//   AccessPdfExtractor --manual-pdf USCITA.pdf [--lang it|en]
// (i nomi italiani --profilo, --fotografia, --tabella, --servizio sono accettati come sinonimi)
using System.Runtime.InteropServices;
using Avalonia;

namespace AccessPdfExtractor;

static partial class Program
{
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool AttachConsole(int pid);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int MessageBoxW(IntPtr h, string text, string caption, uint type);

    static bool _console, _silent;

    static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["profilo"] = "profile", ["fotografia"] = "snapshot", ["tabella"] = "table", ["servizio"] = "service", ["lingua"] = "lang",
    };

    [STAThread]
    public static int Main(string[] args)
    {
        var settings = Settings.Load();
        Loc.Set(settings.Str("language"));
        HistoryStore.Place = settings.HistoryPlace();
        if (args.Length > 0 && args[0].StartsWith("--"))
        {
            if (OperatingSystem.IsWindows()) _console = AttachConsole(-1);   // scrive nella finestra del prompt, se c'è
            try { return RunCli(args); }
            catch (Exception e)
            {
                Report(Loc.T("Errore:") + " " + (e is FileNotFoundException fnf ? Loc.F("file non trovato: {0}", fnf.FileName) : e.Message), error: true);
                return 1;
            }
        }
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    static void Report(string msg, bool error = false)
    {
        try { (error ? Console.Error : Console.Out).WriteLine(msg); } catch { /* nessuna console */ }
        if (error && !_console && !_silent && OperatingSystem.IsWindows() && !Console.IsErrorRedirected) MessageBoxW(IntPtr.Zero, msg, K.AppName, 0x10);
    }

    static Dictionary<string, string> Parse(string[] argv)
    {
        var a = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < argv.Length; i++)
        {
            if (!argv[i].StartsWith("--")) throw new ArgumentException(Loc.F("Argomento non riconosciuto: {0}", argv[i]));
            var name = argv[i][2..];
            name = Aliases.GetValueOrDefault(name, name);
            if (name is "snapshot" or "service" or "help") { a[name] = ""; continue; }
            if (i + 1 >= argv.Length) throw new ArgumentException(Loc.F("Manca il valore di {0}", argv[i]));
            a[name] = argv[++i];
        }
        return a;
    }

    static int RunCli(string[] argv)
    {
        var a = Parse(argv);
        if (a.TryGetValue("lang", out var lang)) Loc.Set(lang);
        if (a.ContainsKey("service")) { _silent = true; return BackgroundService.Run(Array.Empty<string>()); }
        if (a.ContainsKey("snapshot")) return RunSnapshot(a);
        if (a.TryGetValue("manual-pdf", out var manualOut))
        {
            File.WriteAllBytes(manualOut, ManualPdf.Build(Manual.Load(Loc.Lang), Manual.Image, Loc.Lang));
            Report(Loc.F("Manuale creato: {0}", manualOut));
            return 0;
        }
        if (a.ContainsKey("help") || !a.ContainsKey("profile") || !a.ContainsKey("pdf"))
        {
            Report($"{K.AppName} {K.AppVersion}\n" + Loc.T("Uso:") +
                   "\n  AccessPdfExtractor --profile PROFILE.json --pdf OUT.pdf [--db DB.mdb] [--password PW] [--log LOG.txt] [--lang it|en]" +
                   "\n  AccessPdfExtractor --snapshot [--db DB.mdb] [--table TABLE]" +
                   "\n  AccessPdfExtractor --service" +
                   "\n  AccessPdfExtractor --manual-pdf OUT.pdf [--lang it|en]", error: !a.ContainsKey("help"));
            return a.ContainsKey("help") ? 0 : 1;
        }
        var spec = ExtractionSpec.FromJson(File.ReadAllText(a["profile"]));
        var db = a.GetValueOrDefault("db");
        if (string.IsNullOrEmpty(db)) db = Settings.Load().Str("last_db");
        if (string.IsNullOrEmpty(db)) throw new ArgumentException(Loc.T("Manca --db"));
        var tables = Dataset.ListTables(db);
        if (tables.Count == 0) throw new MdbException(Loc.T("Il database non contiene tabelle leggibili."));
        var table = tables.Contains(spec.Table) ? spec.Table : tables[0];
        var ds = Dataset.Load(db, table);
        try { Snapshots.Take(ds, Settings.Load()); }                       // lo storico non deve bloccare il PDF
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        { Report(Loc.T("Avviso: fotografia non salvata:") + " " + e.Message, error: true); }
        foreach (var w in spec.ValidateAgainst(ds)) Report(Loc.T("Avviso:") + " " + w, error: true);
        spec.Pdf.OpenPassword = a.GetValueOrDefault("password") ?? "";
        var (count, pages) = PdfExport.Export(ds, spec, a["pdf"]);
        Report(Loc.F("PDF creato: {0} ({1} record, {2} pagine)", a["pdf"], count, pages));
        if (a.TryGetValue("log", out var log))
            File.AppendAllText(log, $"{DateTime.Now:yyyy-MM-dd HH:mm} OK {a["pdf"]} ({count} records, {pages} pages){Environment.NewLine}");
        return 0;
    }

    /// --snapshot: una fotografia e basta. Nessuna finestra: gli errori vanno nel registro.
    static int RunSnapshot(Dictionary<string, string> a)
    {
        _silent = true;
        var settings = Settings.Load();
        var db = a.GetValueOrDefault("db") is { Length: > 0 } d ? d : settings.Str("last_db");
        try
        {
            if (db == "") throw new ArgumentException(Loc.T("Manca --db"));
            var tables = Dataset.ListTables(db);
            var wanted = a.GetValueOrDefault("table") is { Length: > 0 } t ? new List<string> { t } : tables;
            foreach (var table in wanted)
            {
                var ds = Dataset.Load(db, table);
                Report($"{table}: {Snapshots.Take(ds, settings)}");
            }
            return 0;
        }
        catch (Exception e)
        {
            HistoryStore.LogLocal($"snapshot error {db}: {e.Message}");
            Report(Loc.T("Errore:") + " " + e.Message, error: true);
            return 1;
        }
    }
}
