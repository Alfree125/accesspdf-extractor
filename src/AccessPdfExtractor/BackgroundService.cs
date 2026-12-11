// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Servizio di controllo in background: un processo per utente (AccessPdfExtractor --service), con icona
// nell'area di notifica se c'è un desktop, che controlla di continuo i database scelti e li fotografa quando cambiano.
// Non è un servizio di sistema: quelli girano come utente di sistema, senza accesso alle cartelle di rete dell'utente.
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace AccessPdfExtractor;

public static class BackgroundService
{
    const string MutexName = @"Local\AccessPdfExtractor-Service";
    static string StopFile => Path.Combine(Settings.Dir, "service.stop");

    public static bool IsRunning()
    {
        try { if (Mutex.TryOpenExisting(MutexName, out var m)) { m.Dispose(); return true; } }
        catch (UnauthorizedAccessException) { return true; }
        return false;
    }

    public static void Start()
    {
        if (IsRunning()) return;
        try { File.Delete(StopFile); } catch (IOException) { }
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--service") { UseShellExecute = false });
    }

    /// Chiede al servizio di fermarsi (file di richiesta, controllato ogni 2 secondi: funziona su Windows e Linux).
    public static void Stop()
    {
        Directory.CreateDirectory(Settings.Dir);
        File.WriteAllText(StopFile, DateTime.Now.ToString("O"));
    }

    static bool HasDesktop() => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        || Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 } || Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };

    /// Corpo del servizio. Una sola copia per utente.
    public static int Run(string[] args)
    {
        using var single = new Mutex(true, MutexName, out bool first);
        if (!first) return 0;
        try { File.Delete(StopFile); } catch (IOException) { }
        var worker = new Worker();
        if (!HasDesktop())
        {
            // senza desktop (es. server Linux): ciclo semplice, si ferma con il file di richiesta o Ctrl+C
            Console.WriteLine($"{K.AppName} {K.AppVersion}: " + Loc.T("servizio di controllo avviato (senza interfaccia)."));
            var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
            while (!cts.IsCancellationRequested && !File.Exists(StopFile))
            {
                foreach (var line in worker.Poll()) Console.WriteLine($"{DateTime.Now:HH:mm:ss} {line}");
                for (int i = 0; i < worker.IntervalSeconds && !cts.IsCancellationRequested && !File.Exists(StopFile); i += 2) Thread.Sleep(2000);
            }
            return 0;
        }
        App.ServiceWorker = worker;
        return AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    /// Controlla i database dell'elenco (impostazioni dell'utente, letti a ogni giro).
    public sealed class Worker
    {
        readonly Dictionary<string, DbWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
        public int IntervalSeconds => Math.Clamp(Settings.Load().Int("watch_seconds", 60), 15, 3600);
        public string Status = "";

        public List<string> Poll()
        {
            var lines = new List<string>();
            var settings = Settings.Load();
            Loc.Set(settings.Str("language"));
            HistoryStore.Place = settings.HistoryPlace();
            var dbs = settings.HistoryEnabled() ? settings.List("watched_dbs") : new List<string>();
            foreach (var db in dbs)
            {
                if (!_watchers.TryGetValue(db, out var w)) _watchers[db] = w = new DbWatcher();
                string status;
                try { status = w.Check(db, settings.HistoryMonths(), isService: true, DateTime.Now); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or MdbException)
                {
                    status = Loc.T("errore:") + " " + e.Message;
                    HistoryStore.LogLocal($"service, {db}: {e.Message}");
                }
                lines.Add($"{Path.GetFileName(db)}: {status}");
            }
            if (dbs.Count == 0) lines.Add(settings.HistoryEnabled() ? Loc.T("nessun database da controllare") : Loc.T("storico disattivato"));
            Status = $"{K.AppName} {DateTime.Now:HH:mm} – " + string.Join("; ", lines);
            return lines;
        }
    }

    /// Icona nell'area di notifica con menu; il lavoro gira in un thread a parte.
    internal static void StartTray(Application app, IClassicDesktopStyleApplicationLifetime life, Worker worker)
    {
        var icon = new TrayIcon { ToolTipText = K.AppName, IsVisible = true };
        try { icon.Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://AccessPdfExtractor/Assets/app.ico"))); } catch { /* icona facoltativa */ }
        var menu = new NativeMenu();
        bool busy = false;
        void Poll()
        {
            if (busy) return;
            busy = true;
            Task.Run(worker.Poll).ContinueWith(_ => Dispatcher.UIThread.Post(() =>
            {
                icon.ToolTipText = worker.Status.Length > 120 ? worker.Status[..119] + "…" : worker.Status;
                busy = false;
            }));
        }
        void Item(string text, Action a) { var mi = new NativeMenuItem(text); mi.Click += (_, _) => a(); menu.Items.Add(mi); }
        Item(Loc.T("Controlla adesso"), Poll);
        Item(Loc.T("Apri AccessPDF Extractor"), () => Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false }));
        Item(Loc.T("Apri il registro"), () =>
        {
            var db = Settings.Load().List("watched_dbs").FirstOrDefault();
            var path = db != null ? new HistoryStore(db, "").LogPath : HistoryStore.LocalLog;
            if (File.Exists(path)) Platform.Open(path);
        });
        menu.Items.Add(new NativeMenuItemSeparator());
        Item(Loc.T("Ferma il servizio"), () => life.Shutdown());
        icon.Menu = menu;
        TrayIcon.SetIcons(app, new TrayIcons { icon });

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(worker.IntervalSeconds) };
        timer.Tick += (_, _) => Poll();
        timer.Start();
        var stopCheck = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        stopCheck.Tick += (_, _) => { if (File.Exists(StopFile)) { try { File.Delete(StopFile); } catch (IOException) { } life.Shutdown(); } };
        stopCheck.Start();
        Poll();
    }
}
