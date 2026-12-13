// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Storico del database (fotografie cifrate) ed evidenziazione delle righe nuove o modificate.
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AccessPdfExtractor;

/// Chiavi che identificano una riga tra una fotografia e l'altra.
public static class HistoryKeys
{
    public const string WholeRow = "(riga intera)";                 // valore interno; mostrato con Loc.T
    static readonly string[] IdNames = { "id", "codice", "cod", "n", "numero", "progressivo" };

    /// Colonna identificativa: quella scelta, altrimenti il contatore di Access, altrimenti una colonna "id"
    /// con valori tutti presenti e diversi; se non c'è, la riga intera (le modifiche allora non si riconoscono).
    public static string Resolve(Dataset ds, string choice)
    {
        if (choice == WholeRow) return WholeRow;
        if (choice != "" && ds.Columns.Contains(choice)) return choice;
        var auto = ds.AutoNumberColumns.FirstOrDefault(ds.Columns.Contains);
        if (auto != null) return auto;
        foreach (var c in ds.Columns.Where(c => IdNames.Contains(c.Trim().ToLowerInvariant())))
        {
            int ci = ds.ColIndex(c);
            var vals = ds.Rows.Select(r => r[ci].Trim()).ToList();
            if (vals.All(v => v != "") && vals.Distinct().Count() == vals.Count) return c;
        }
        return WholeRow;
    }

    /// Una chiave per riga; i duplicati ricevono un suffisso (#2, #3…) nell'ordine in cui compaiono.
    public static string[] Keys(IList<string> columns, IList<string[]> rows, string keyCol, IList<string> wholeRowColumns)
    {
        Func<string[], string> raw;
        if (keyCol != WholeRow && columns.IndexOf(keyCol) is int ki and >= 0) raw = r => r[ki].Trim();
        else
        {
            var idx = wholeRowColumns.Select(c => columns.IndexOf(c)).Where(i => i >= 0).ToArray();
            raw = r => string.Join("\u001f", idx.Select(i => r[i]));
        }
        var seen = new Dictionary<string, int>();
        return rows.Select(r =>
        {
            var k = raw(r);
            int n = seen[k] = seen.GetValueOrDefault(k) + 1;
            return n == 1 ? k : $"{k}#{n}";
        }).ToArray();
    }
}

public sealed class SnapshotInfo
{
    public string File { get; set; } = "";
    public DateTime Taken { get; set; }
    public DateTime Verified { get; set; }       // ultima volta in cui il database era ancora uguale
    public int Rows { get; set; }
    public string Hash { get; set; } = "";
}

public sealed class Snapshot
{
    public List<string> Columns { get; set; } = new();
    public List<string[]> Rows { get; set; } = new();
}

public enum HistoryPlace { Shared, Local }

/// Data e dimensione del file del database: cambiano quando qualcuno salva in Access.
public sealed class DbStamp
{
    public DateTime WriteUtc { get; set; }
    public long Size { get; set; }
    public static DbStamp Of(string db) { var fi = new FileInfo(db); return fi.Exists ? new DbStamp { WriteUtc = fi.LastWriteTimeUtc, Size = fi.Length } : null; }
    public bool SameAs(DbStamp o) => o != null && o.WriteUtc == WriteUtc && o.Size == Size;
}

/// Un computer (utente) che usa o controlla il database.
public sealed class InstanceInfo
{
    public string Computer { get; set; } = "";
    public string User { get; set; } = "";
    public string Version { get; set; } = "";
    public bool Service { get; set; }
    public DateTime LastSeen { get; set; }
}

/// Configurazione comune a tutti quelli che usano lo stesso database (file config.json nella cartella dello storico).
public sealed class SharedConfig
{
    public string Db { get; set; } = "";
    public int Months { get; set; } = 6;
    public DbStamp Stamp { get; set; }                       // stato del database già fotografato
    public string StampBy { get; set; } = "";
    public Dictionary<string, InstanceInfo> Instances { get; set; } = new();
}

/// Blocco tra processi e tra computer diversi (Windows e Linux sulla stessa cartella di rete).
/// Il blocco è un file creato in modo esclusivo (operazione atomica anche su SMB/NFS): chi lo crea lo possiede.
/// Chi lo tiene ne aggiorna il contenuto ogni 5 secondi; se un computer si spegne o perde la rete, il file smette
/// di cambiare e dopo 30 secondi gli altri lo considerano abbandonato e lo tolgono (senza confrontare orologi diversi).
sealed class FileLock : IDisposable
{
    [ThreadStatic] static Dictionary<string, int> _held;
    static readonly TimeSpan Refresh = TimeSpan.FromSeconds(5);
    internal static TimeSpan Stale = TimeSpan.FromSeconds(30);              // modificabile dai test
    readonly FileStream _fs;
    readonly string _path;
    readonly Timer _timer;

    FileLock(string path, FileStream fs)
    {
        _path = path;
        _fs = fs;
        _timer = new Timer(_ => Touch(), null, Refresh, Refresh);
    }

    void Touch()
    {
        try
        {
            lock (_fs)
            {
                var who = Encoding.UTF8.GetBytes($"{Environment.MachineName} {Environment.UserName} {Environment.ProcessId} {DateTime.UtcNow:O}");
                _fs.SetLength(0); _fs.Position = 0; _fs.Write(who); _fs.Flush(true);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { /* rete assente: gli altri lo vedranno fermo */ }
    }

    public static IDisposable Acquire(string path, TimeSpan timeout)
    {
        _held ??= new(StringComparer.OrdinalIgnoreCase);
        if (_held.TryGetValue(path, out int n) && n > 0) { _held[path] = n + 1; return new Nested(path); }   // già nostro (stesso thread)
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var sw = Stopwatch.StartNew();
        var rnd = new Random();
        string seenContent = null;
        var seenSince = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                var fs = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 4096, FileOptions.DeleteOnClose);
                var l = new FileLock(path, fs);
                l.Touch();
                _held[path] = 1;
                return l;
            }
            catch (IOException) when (File.Exists(path) || sw.Elapsed < timeout)
            {
                // il blocco c'è: se il suo contenuto non cambia da 30 secondi, chi lo teneva non c'è più
                string content = null;
                try { content = File.ReadAllText(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                if (content != seenContent) { seenContent = content; seenSince.Restart(); }
                else if (content != null && seenSince.Elapsed > Stale) BreakStale(path);
                if (sw.Elapsed > timeout)
                    throw new IOException(Loc.T("Lo storico del database è occupato da un altro computer da troppo tempo; riprova tra poco."));
                Thread.Sleep(150 + rnd.Next(350));
            }
        }
    }

    /// Rinomina (operazione atomica: uno solo ci riesce) e poi cancella il blocco abbandonato.
    static void BreakStale(string path)
    {
        var aside = $"{path}.{Guid.NewGuid():N}.stale";
        try { File.Move(path, aside); File.Delete(aside); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* qualcun altro l'ha già tolto */ }
    }

    public void Dispose()
    {
        _held.Remove(_path);
        _timer.Dispose();
        lock (_fs) _fs.Dispose();                // DeleteOnClose: il file sparisce insieme alla chiusura
    }

    sealed class Nested : IDisposable
    {
        readonly string _p;
        public Nested(string p) => _p = p;
        public void Dispose() => _held[_p]--;
    }
}

/// Storico (fotografie) delle tabelle di un database.
/// Condiviso: cartella nascosta ".NOME.mdb.accesspdf" accanto al database, usata da tutti quelli che lo aprono
/// (stesse autorizzazioni del database sul NAS). Locale: cartella dei dati dell'utente, cifrato (Platform.Protect).
/// Più computer possono scrivere insieme: ogni modifica avviene sotto il file di blocco, rileggendo lo stato più recente,
/// e ogni file viene sostituito in un colpo solo (scrittura su file temporaneo e poi rinomina).
public sealed class HistoryStore
{
    sealed class Index
    {
        public string Db { get; set; } = "";
        public string Table { get; set; } = "";
        public List<SnapshotInfo> Snapshots { get; set; } = new();
    }

    public static HistoryPlace Place = HistoryPlace.Shared;           // scelta dell'utente, impostata all'avvio
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(90);

    public const string SharedSuffix = ".accesspdf";
    public static string LocalRoot => Path.Combine(Settings.DataDir, "history");
    public static string LocalLog => Path.Combine(LocalRoot, "log.txt");
    public static string SharedBase(string db) { var f = Path.GetFullPath(db); return Path.Combine(Path.GetDirectoryName(f)!, "." + Path.GetFileName(f) + SharedSuffix); }
    public static string Me => $"{Environment.MachineName}|{Environment.UserName}";

    public readonly string Base, Dir, DbPath, Table;
    public readonly bool Shared;
    public readonly string FallbackReason;                            // perché non è condiviso pur avendolo chiesto
    readonly string _root;

    public HistoryStore(string dbPath, string table, string root = null, bool? shared = null)
    {
        DbPath = Path.GetFullPath(dbPath);
        Table = table ?? "";
        _root = root;
        bool wantShared = shared ?? Place == HistoryPlace.Shared;
        string dbId = Hex(DbPath.ToLowerInvariant())[..16];
        if (root != null) Base = Path.Combine(root, wantShared ? "." + Path.GetFileName(DbPath) + SharedSuffix : dbId);
        else if (wantShared)
        {
            Base = SharedBase(DbPath);
            if (!EnsureSharedFolder(Base, out var why)) { FallbackReason = why; wantShared = false; Base = Path.Combine(LocalRoot, dbId); }
        }
        else Base = Path.Combine(LocalRoot, dbId);
        Shared = wantShared;
        Dir = Path.Combine(Base, string.Concat(Table.Select(c => char.IsLetterOrDigit(c) ? c : '_')) + "-" + Hex(Table)[..6]);
        if (Shared && Table != "") ImportOlderHistory();
    }

    /// Fotografie lasciate accanto al database da una versione precedente del programma (altra cartella ".NOME.mdb.*",
    /// stesso formato, indice «index.json» o «indice.json»): vengono copiate qui, così il confronto può partire
    /// da prima dell'aggiornamento. Si ripete a ogni apertura, perché chi usa ancora la versione vecchia continua a scriverle.
    void ImportOlderHistory()
    {
        try
        {
            var parent = Path.GetDirectoryName(Base)!;
            var cutoff = DateTime.Now.AddMonths(-Months(6));
            var mine = ReadJson<Index>(IndexPath).Snapshots.Select(s => s.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var todo = new List<(string OldDir, SnapshotInfo Info)>();
            var marks = new List<string>();
            foreach (var other in Directory.GetDirectories(parent, "." + Path.GetFileName(DbPath) + ".*"))
            {
                if (string.Equals(other, Base, StringComparison.OrdinalIgnoreCase)) continue;
                var old = Path.Combine(other, Path.GetFileName(Dir));
                var oldIndex = new[] { "index.json", "indice.json" }.Select(n => Path.Combine(old, n)).FirstOrDefault(File.Exists);
                if (oldIndex == null) continue;
                var snaps = ReadJson<Index>(oldIndex).Snapshots.OrderBy(s => s.Taken).ToList();
                var anchor = snaps.LastOrDefault(s => s.Taken < cutoff);       // come Prune: niente da copiare che verrebbe subito tolto
                todo.AddRange(snaps.Where(s => (s.Taken >= cutoff || s == anchor) && !mine.Contains(s.File) && File.Exists(Path.Combine(old, s.File)))
                                   .Select(s => (old, s)));
                marks.AddRange(new[] { "manual-marks.json", "manuali.json" }.Select(n => Path.Combine(old, n)).Where(File.Exists));
            }
            bool wantMarks = marks.Count > 0 && !File.Exists(ManualPath);
            if (todo.Count == 0 && !wantMarks) return;
            Directory.CreateDirectory(Dir);
            Locked(() =>
            {
                var ix = ReadJson<Index>(IndexPath);
                int added = 0;
                foreach (var (old, s) in todo)
                {
                    if (ix.Snapshots.Any(x => string.Equals(x.File, s.File, StringComparison.OrdinalIgnoreCase))) continue;
                    File.Copy(Path.Combine(old, s.File), Path.Combine(Dir, s.File), overwrite: true);
                    ix.Snapshots.Add(s);
                    added++;
                }
                if (added > 0)
                {
                    ix.Db = DbPath; ix.Table = Table;
                    WriteAtomic(IndexPath, JsonSerializer.SerializeToUtf8Bytes(ix, Json));
                    Log(Loc.F("tabella «{0}»: {1} fotografie importate dallo storico della versione precedente", Table, added));
                }
                if (wantMarks && !File.Exists(ManualPath)) File.Copy(marks[0], ManualPath);
                return added;
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* lo storico precedente resta dov'è */ }
    }

    static string Hex(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    static bool EnsureSharedFolder(string dir, out string why)
    {
        why = null;
        try
        {
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
                Platform.Hide(dir);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            why = Loc.F("Cartella accanto al database non scrivibile ({0}): storico salvato solo su questo computer.", e.Message);
            return false;
        }
    }

    string IndexPath => Path.Combine(Dir, "index.json");
    string ConfigPath => Path.Combine(Base, "config.json");
    public string LogPath => Path.Combine(Base, "log.txt");
    string ManualPath => Path.Combine(Dir, Shared ? "manual-marks.json" : "manual-marks.dat");

    T Locked<T>(Func<T> f)
    {
        using (FileLock.Acquire(Path.Combine(Base, "lock"), LockTimeout)) return f();
    }

    static T ReadJson<T>(string path) where T : new()
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) ?? new T() : new T(); }
            catch (JsonException) { return new T(); }
            catch (IOException) when (attempt < 5) { Thread.Sleep(100); }        // file in sostituzione da un altro computer
        }
    }

    static void WriteAtomic(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = $"{path}.{Environment.MachineName}.{Guid.NewGuid():N}.tmp";
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, path, overwrite: true);
    }

    byte[] Seal(object o)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true)) JsonSerializer.Serialize(gz, o);
        return Shared ? ms.ToArray() : Platform.Protect(ms.ToArray());
    }

    T Open<T>(byte[] data)
    {
        var plain = Shared ? data : Platform.Unprotect(data);
        using var gz = new GZipStream(new MemoryStream(plain), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<T>(gz);
    }

    public List<SnapshotInfo> List() => ReadJson<Index>(IndexPath).Snapshots.OrderBy(s => s.Taken).ToList();

    public SharedConfig ReadConfig() => ReadJson<SharedConfig>(ConfigPath);

    public void UpdateConfig(Action<SharedConfig> change) => Locked(() =>
    {
        var c = ReadConfig();
        c.Db = DbPath;
        change(c);
        WriteAtomic(ConfigPath, JsonSerializer.SerializeToUtf8Bytes(c, Json));
        return true;
    });

    /// Mesi da conservare: per lo storico condiviso decide la configurazione comune.
    public int Months(int fallback) => Shared && File.Exists(ConfigPath) ? Math.Clamp(ReadConfig().Months, 1, 120) : fallback;

    static string Hash(Dataset ds)
    {
        var sb = new StringBuilder(string.Join("\u001e", ds.Columns)).Append('\u001d');
        foreach (var r in ds.Rows.Select(r => string.Join("\u001f", r)).OrderBy(x => x, StringComparer.Ordinal)) sb.Append(r).Append('\u001e');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// Salva una fotografia se la tabella è cambiata dall'ultima, altrimenti ne aggiorna la data di verifica.
    /// Restituisce true se è stata scritta una fotografia nuova.
    public bool Take(Dataset ds, int keepMonths, DateTime? when = null) => Locked(() =>
    {
        var now = when ?? DateTime.Now;
        var ix = ReadJson<Index>(IndexPath);
        ix.Db = DbPath; ix.Table = Table;
        var hash = Hash(ds);
        var last = ix.Snapshots.OrderBy(s => s.Taken).LastOrDefault();
        bool written = false;
        if (last != null && last.Hash == hash && File.Exists(Path.Combine(Dir, last.File)))
            last.Verified = now > last.Verified ? now : last.Verified;
        else
        {
            var stamp = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var name = $"{stamp}-{Environment.MachineName}.snap";
            for (int n = 2; File.Exists(Path.Combine(Dir, name)); n++) name = $"{stamp}-{Environment.MachineName}-{n}.snap";
            WriteAtomic(Path.Combine(Dir, name), Seal(new Snapshot { Columns = ds.Columns.ToList(), Rows = ds.Rows }));
            ix.Snapshots.Add(new SnapshotInfo { File = name, Taken = now, Verified = now, Rows = ds.Rows.Count, Hash = hash });
            written = true;
            Log(Loc.F("fotografia della tabella «{0}»: {1} righe", Table, ds.Rows.Count));
        }
        Prune(ix, keepMonths, now);
        WriteAtomic(IndexPath, JsonSerializer.SerializeToUtf8Bytes(ix, Json));
        return written;
    });

    /// Tiene le fotografie degli ultimi N mesi più la più recente prima di quel limite (serve da confronto).
    void Prune(Index ix, int keepMonths, DateTime now)
    {
        var cutoff = now.AddMonths(-Math.Max(1, keepMonths));
        var ordered = ix.Snapshots.OrderBy(s => s.Taken).ToList();
        var anchor = ordered.LastOrDefault(s => s.Taken < cutoff);
        foreach (var s in ordered.Where(s => s.Taken < cutoff && s != anchor))
        {
            try { File.Delete(Path.Combine(Dir, s.File)); } catch (IOException) { continue; }
            ix.Snapshots.Remove(s);
        }
    }

    public Snapshot Load(SnapshotInfo info)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return Open<Snapshot>(File.ReadAllBytes(Path.Combine(Dir, info.File))); }
            catch (IOException) when (attempt < 5) { Thread.Sleep(100); }
        }
    }

    public void Clear() => Locked(() =>
    {
        if (Directory.Exists(Dir)) Directory.Delete(Dir, recursive: true);
        Log(Loc.F("storico della tabella «{0}» cancellato", Table));
        return true;
    });

    // --- evidenziazioni manuali: chiave di riga -> sì/no, per colonna identificativa ---
    Dictionary<string, Dictionary<string, bool>> ReadManual()
    {
        try { return File.Exists(ManualPath) ? Open<Dictionary<string, Dictionary<string, bool>>>(File.ReadAllBytes(ManualPath)) ?? new() : new(); }
        catch (Exception e) when (e is CryptographicException or JsonException or IOException or InvalidDataException) { return new(); }
    }

    public Dictionary<string, bool> LoadManual(string keyColumn) => ReadManual().GetValueOrDefault(keyColumn) ?? new();

    /// Modifica le scelte manuali partendo dalla versione più recente (anche se un altro computer l'ha appena cambiata).
    public void UpdateManual(string keyColumn, Action<Dictionary<string, bool>> change) => Locked(() =>
    {
        var all = ReadManual();
        var marks = all.GetValueOrDefault(keyColumn) ?? new();
        change(marks);
        if (marks.Count == 0) all.Remove(keyColumn); else all[keyColumn] = marks;
        WriteAtomic(ManualPath, Seal(all));
        return true;
    });

    /// Registro: nello storico condiviso è comune a tutti, con computer e utente di chi ha fatto l'operazione.
    public void Log(string line) => Locked(() => { Append(LogPath, line); return true; });

    public static void LogLocal(string line) => Append(LocalLog, line);

    static void Append(string path, string line)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var oneLine = string.Join(" ", line.Split('\r', '\n').Where(x => x.Trim() != ""));
            File.AppendAllText(path, $"{DateTime.Now:dd/MM/yyyy HH:mm:ss} {Environment.MachineName} {Environment.UserName}: {oneLine}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* registro facoltativo */ }
    }

    /// Fotografa tutte le tabelle del database, una sola volta per ogni stato del file (anche con più computer che controllano).
    /// Se il database cambia durante la lettura, la fotografia viene scartata e ritentata al controllo successivo.
    public string SnapshotAll(DbStamp stamp, int fallbackMonths) => Locked(() =>
    {
        var cfg = ReadConfig();
        if (stamp.SameAs(cfg.Stamp)) return Loc.F("già fotografato da {0}", cfg.StampBy.Replace('|', ' '));
        var tables = Dataset.ListTables(DbPath);
        var data = tables.Select(t => Dataset.Load(DbPath, t)).ToList();
        if (!stamp.SameAs(DbStamp.Of(DbPath))) return Loc.T("il database è cambiato durante la lettura: riprovo al prossimo controllo");
        int months = Months(fallbackMonths);
        int written = data.Count(ds => new HistoryStore(DbPath, ds.Table, _root, Shared).Take(ds, months));
        cfg = ReadConfig();
        cfg.Db = DbPath;
        cfg.Stamp = stamp;
        cfg.StampBy = Me;
        WriteAtomic(ConfigPath, JsonSerializer.SerializeToUtf8Bytes(cfg, Json));
        return written == 0 ? Loc.T("nessuna tabella cambiata") : Loc.N(written, "{0} tabella fotografata", "{0} tabelle fotografate");
    });
}

/// Controllo continuo di un database (servizio e programma aperto): appena il file resta fermo per un po'
/// dopo una modifica, fotografa le tabelle. Più computer possono controllare lo stesso database: fotografa il primo,
/// gli altri vedono nella configurazione comune che quello stato è già stato salvato.
public sealed class DbWatcher
{
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(45);        // il database deve restare fermo per…
    public static readonly TimeSpan Heartbeat = TimeSpan.FromMinutes(5);
    DbStamp _seen;
    DateTime _seenAt, _lastBeat;
    public string LastStatus = "";

    public string Check(string db, int fallbackMonths, bool isService, DateTime now, string root = null)
    {
        var stamp = DbStamp.Of(db);
        if (stamp == null) return LastStatus = Loc.T("database non trovato");
        var store = new HistoryStore(db, "", root, root == null ? null : true);
        if (now - _lastBeat > Heartbeat)
        {
            _lastBeat = now;
            store.UpdateConfig(c =>
            {
                c.Instances[HistoryStore.Me] = new InstanceInfo
                {
                    Computer = Environment.MachineName, User = Environment.UserName, Version = K.AppVersion,
                    Service = isService || (c.Instances.GetValueOrDefault(HistoryStore.Me)?.Service == true && now - c.Instances[HistoryStore.Me].LastSeen < Heartbeat * 3),
                    LastSeen = now,
                };
                foreach (var k in c.Instances.Where(kv => now - kv.Value.LastSeen > TimeSpan.FromDays(30)).Select(kv => kv.Key).ToList()) c.Instances.Remove(k);
            });
        }
        if (stamp.SameAs(store.ReadConfig().Stamp)) return LastStatus = Loc.T("nessuna modifica dall'ultima fotografia");
        if (!stamp.SameAs(_seen)) { _seen = stamp; _seenAt = now; return LastStatus = Loc.T("modifica rilevata: attendo che il database resti fermo"); }
        if (now - _seenAt < Quiet) return LastStatus = Loc.T("modifica rilevata: attendo che il database resti fermo");
        try { return LastStatus = store.SnapshotAll(stamp, fallbackMonths); }
        catch (MdbException e) { return LastStatus = Loc.F("lettura non riuscita, riprovo: {0}", e.Message); }
    }
}

/// Informazioni di evidenziazione di una riga.
public sealed class RowHighlight
{
    public bool New, Changed, Manual;
    public readonly Dictionary<int, string> OldValues = new();      // colonna -> valore precedente
}

/// Righe da evidenziare in anteprima e nel PDF.
public sealed class Highlights
{
    public readonly Dictionary<int, RowHighlight> Rows = new();
    public string KeyColumn = HistoryKeys.WholeRow;
    public string[] Keys = Array.Empty<string>();
    public DateTime Since;
    public bool Enabled, ShowRowChanges, ShowCellChanges;
    public readonly List<string> Info = new();
    public int NewCount => Rows.Values.Count(r => r.New);
    public int ChangedCount => Rows.Values.Count(r => !r.New && (r.Changed || r.OldValues.Count > 0));
    public int ManualCount => Rows.Values.Count(r => r.Manual);

    public bool Has(int row) => Rows.ContainsKey(row);
    public RowHighlight Get(int row) => Rows.GetValueOrDefault(row);

    public static Highlights Compute(Dataset ds, HighlightOptions o, HistoryStore store, DateTime now)
    {
        var h = new Highlights { Since = o.SinceDate(now), Enabled = o.Enabled, ShowRowChanges = o.ChangedRows, ShowCellChanges = o.ChangedCells };
        if (!o.Enabled) return h;
        h.KeyColumn = HistoryKeys.Resolve(ds, o.KeyColumn);
        h.Keys = HistoryKeys.Keys(ds.Columns, ds.Rows, h.KeyColumn, ds.Columns);
        var found = new Dictionary<int, RowHighlight>();
        RowHighlight At(int i) => found.TryGetValue(i, out var r) ? r : found[i] = new RowHighlight();

        if (o.FromHistory && store != null && (o.NewRows || o.ChangedRows || o.ChangedCells))
            CompareWithHistory(ds, h, store, At);

        if (o.FromDateColumn)
        {
            foreach (var (col, isNew) in new[] { (o.DateColumn, true), (o.ModifiedColumn, false) })
            {
                if (col == "" || ds.ColIndex(col) is not (int ci and >= 0)) continue;
                int unreadable = 0;
                for (int i = 0; i < ds.Rows.Count; i++)
                {
                    var v = ds.Rows[i][ci];
                    var d = Txt.ParseDate(v);
                    if (d == null) { if (Txt.StripMarker(v) != "") unreadable++; continue; }
                    if (d.Value < h.Since) continue;
                    if (isNew) At(i).New = true; else At(i).Changed = true;
                }
                h.Info.Add(Loc.F("Colonna «{0}»: date dal {1:dd/MM/yyyy}", Txt.PrettyName(col), h.Since) + (unreadable > 0 ? " " + Loc.F("({0} valori non leggibili come data)", unreadable) : ""));
            }
        }

        if (o.Manual && store != null)
        {
            var marks = store.LoadManual(h.KeyColumn);
            for (int i = 0; i < h.Keys.Length; i++)
                if (marks.TryGetValue(h.Keys[i], out bool on))
                {
                    if (on) At(i).Manual = true;
                    else found.Remove(i);                        // "non evidenziare" vince sul resto
                }
            if (marks.Count > 0 && marks.Values.Any(x => !x)) h.Info.Add(Loc.F("{0} righe escluse a mano dall'evidenziazione", marks.Values.Count(x => !x)));
        }

        foreach (var (i, r) in found)
        {
            if (!o.NewRows) r.New = false;
            if (!o.ChangedCells) r.OldValues.Clear();
            bool visible = r.New || r.Manual || (o.ChangedRows && r.Changed) || (o.ChangedCells && r.OldValues.Count > 0);
            if (visible) h.Rows[i] = r;
        }
        return h;
    }

    static void CompareWithHistory(Dataset ds, Highlights h, HistoryStore store, Func<int, RowHighlight> at)
    {
        var snaps = store.List();
        if (snaps.Count == 0) { h.Info.Add(Loc.T("Storico vuoto: le novità si vedranno dalla prossima lettura del database")); return; }
        var baseInfo = snaps.LastOrDefault(s => s.Taken <= h.Since);
        if (baseInfo == null)
        {
            baseInfo = snaps[0];
            h.Info.Add(Loc.F("Storico disponibile solo dal {0:dd/MM/yyyy HH:mm}: le novità precedenti non si possono riconoscere", baseInfo.Taken));
        }
        Snapshot b;
        try { b = store.Load(baseInfo); }
        catch (Exception e) when (e is CryptographicException or IOException or JsonException or InvalidDataException)
        {
            h.Info.Add(Loc.T("Fotografia di confronto illeggibile (creata da un altro utente o su un altro computer?)"));
            return;
        }
        var common = ds.Columns.Where(b.Columns.Contains).ToList();
        string key = h.KeyColumn;
        if (key != HistoryKeys.WholeRow && !b.Columns.Contains(key))
        {
            h.Info.Add(Loc.F("La colonna identificativa «{0}» manca nella fotografia: confronto per riga intera", key));
            key = HistoryKeys.WholeRow;
        }
        var curKeys = key == h.KeyColumn ? h.Keys : HistoryKeys.Keys(ds.Columns, ds.Rows, key, common);
        var baseKeys = HistoryKeys.Keys(b.Columns, b.Rows, key, common);
        var baseMap = new Dictionary<string, int>();
        for (int i = 0; i < baseKeys.Length; i++) baseMap[baseKeys[i]] = i;
        var nowIdx = common.Select(ds.ColIndex).ToArray();
        var baseIdx = common.Select(c => b.Columns.IndexOf(c)).ToArray();
        for (int i = 0; i < ds.Rows.Count; i++)
        {
            if (!baseMap.TryGetValue(curKeys[i], out int bi)) { at(i).New = true; continue; }
            if (key == HistoryKeys.WholeRow) continue;
            for (int c = 0; c < nowIdx.Length; c++)
            {
                var before = b.Rows[bi][baseIdx[c]];
                if (ds.Rows[i][nowIdx[c]] != before) { var r = at(i); r.Changed = true; r.OldValues[nowIdx[c]] = before; }
            }
        }
        var verified = baseInfo.Verified > baseInfo.Taken ? Loc.F(", ancora uguale il {0:dd/MM/yyyy HH:mm}", baseInfo.Verified) : "";
        h.Info.Add(Loc.F("Confronto con il database del {0:dd/MM/yyyy HH:mm}", baseInfo.Taken) + verified);
        if (key == HistoryKeys.WholeRow) h.Info.Add(Loc.T("Senza colonna identificativa le righe modificate risultano come nuove"));
    }
}

/// Fotografia della tabella appena letta (se lo storico è attivo nelle impostazioni).
public static class Snapshots
{
    public static string Take(Dataset ds, System.Text.Json.Nodes.JsonObject settings)
    {
        if (!settings.HistoryEnabled()) return Loc.T("storico disattivato");
        var store = new HistoryStore(ds.Path, ds.Table);
        bool written = store.Take(ds, store.Months(settings.HistoryMonths()));
        return written ? Loc.T("fotografia salvata") : Loc.T("nessuna modifica dall'ultima fotografia");
    }
}
