// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Impostazioni dell'utente: Windows %APPDATA%\AccessPDF-Extractor, Linux ~/.config/AccessPDF-Extractor.
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AccessPdfExtractor;

public static class Settings
{
    public const string FolderName = "AccessPDF-Extractor";

    public static string AppDir => AppContext.BaseDirectory;

    /// Cartella delle impostazioni; ACCESSPDF_SETTINGS_DIR la sostituisce (uso portatile, test).
    public static string Dir => Environment.GetEnvironmentVariable("ACCESSPDF_SETTINGS_DIR") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName);

    /// Cartella dei dati locali (storico solo su questo computer, chiave); ACCESSPDF_DATA_DIR la sostituisce.
    public static string DataDir => Environment.GetEnvironmentVariable("ACCESSPDF_DATA_DIR") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName);

    static string FilePath => Path.Combine(Dir, "settings.json");

    public static JsonObject Load()
    {
        try { return JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject ?? new JsonObject(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new JsonObject(); }
    }

    public static void Save(JsonObject d)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, d.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* impostazioni non essenziali */ }
    }

    public static string Str(this JsonObject d, string key) =>
        d.TryGetPropertyValue(key, out var v) && v is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : "";

    public static bool Bool(this JsonObject d, string key) =>
        d.TryGetPropertyValue(key, out var v) && v is JsonValue jv && jv.TryGetValue<bool>(out var b) && b;

    public static int Int(this JsonObject d, string key, int fallback) =>
        d.TryGetPropertyValue(key, out var v) && v is JsonValue jv && jv.TryGetValue<int>(out var n) ? n : fallback;

    public static List<string> List(this JsonObject d, string key) =>
        d.TryGetPropertyValue(key, out var v) && v is JsonArray a
            ? a.Select(x => x is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : null).Where(s => !string.IsNullOrWhiteSpace(s)).ToList()
            : new List<string>();

    public static void SetList(this JsonObject d, string key, IEnumerable<string> items) =>
        d[key] = new JsonArray(items.Select(s => (JsonNode)JsonValue.Create(s)).ToArray());

    public static Dictionary<string, string> Dict(this JsonObject d, string key)
    {
        try { return d[key] is JsonObject o ? JsonSerializer.Deserialize<Dictionary<string, string>>(o) ?? new() : new(); }
        catch (JsonException) { return new(); }
    }

    public static void SetDict(this JsonObject d, string key, Dictionary<string, string> items) =>
        d[key] = JsonSerializer.SerializeToNode(items);

    /// Storico delle fotografie: attivo salvo scelta contraria; mesi da conservare (predefinito 6).
    public static bool HistoryEnabled(this JsonObject d) => !d.ContainsKey("history_enabled") || d.Bool("history_enabled");
    public static int HistoryMonths(this JsonObject d) => Math.Clamp(d.Int("history_months", 6), 1, 120);

    /// Dove sta lo storico: accanto al database (in comune, predefinito) o solo su questo computer.
    public static HistoryPlace HistoryPlace(this JsonObject d) =>
        d.Str("history_place") == "local" ? AccessPdfExtractor.HistoryPlace.Local : AccessPdfExtractor.HistoryPlace.Shared;

    /// Percorsi condivisi per tutti gli utenti: file accesspdf-paths.txt accanto al programma, sezioni [database] e [profiles].
    public static string SharedFile => Path.Combine(AppDir, "accesspdf-paths.txt");

    public static List<string> SharedPaths(string section)
    {
        var outp = new List<string>();
        try
        {
            if (!File.Exists(SharedFile)) return outp;
            string cur = "";
            foreach (var raw in File.ReadAllLines(SharedFile))
            {
                var l = raw.Trim();
                if (l == "" || l.StartsWith('#') || l.StartsWith(';')) continue;
                if (l.StartsWith('[') && l.EndsWith(']'))
                {
                    cur = l[1..^1].Trim().ToLowerInvariant();
                    if (cur == "profili") cur = "profiles";
                    continue;
                }
                if (cur == section) outp.Add(Environment.ExpandEnvironmentVariables(l));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* file condiviso facoltativo */ }
        return outp;
    }
}
