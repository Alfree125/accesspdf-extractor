// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Caricamento dati, filtri, ordinamento, raggruppamento e profili (nessuna dipendenza dalla GUI).
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AccessPdfExtractor;

public static class K
{
    public const string AppName = "AccessPDF Extractor";
    public static readonly string AppVersion = typeof(K).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "3.0.0";
    public const string RepoUrl = "https://github.com/Alfree125/accesspdf-extractor";

    public const string EmptyKey = "\0(vuoto)";        // chiave interna dei valori vuoti nei filtri (non tradotta)
    public static string EmptyLabel => Loc.T("(vuoto)");
    public const string AnyField = "(qualsiasi campo)";     // valore salvato nei profili; mostrato con Loc.T

    public const string OpContains = "contiene", OpNotContains = "non contiene", OpEquals = "è uguale a",
        OpNotEquals = "è diverso da", OpStarts = "inizia con", OpEmpty = "è vuoto", OpNotEmpty = "non è vuoto",
        OpGe = "da (anno o mese/anno)", OpLe = "fino a (anno o mese/anno)";
    public static readonly string[] Operators =
        { OpContains, OpNotContains, OpEquals, OpNotEquals, OpStarts, OpEmpty, OpNotEmpty, OpGe, OpLe };
    public static bool OpWithoutValue(string op) => op == OpEmpty || op == OpNotEmpty;

    public const string MarkerAll = "tutti", MarkerWith = "con", MarkerWithout = "senza";

    // Maiuscole/minuscole dei valori nel PDF e nell'anteprima
    public const string CaseAsIs = "invariato", CaseUpper = "maiuscolo", CaseLower = "minuscolo", CaseTitle = "iniziali";
    public static readonly (string Key, string Label)[] CaseModes =
    {
        (CaseAsIs, "Come nel database"), (CaseUpper, "TUTTO MAIUSCOLO"),
        (CaseLower, "tutto minuscolo"), (CaseTitle, "Iniziali Maiuscole"),
    };

    public const string HeaderValueAuto = "(valori dei record estratti)";   // valore interno; mostrato con Loc.T
}

// ---------------------------------------------------------------------------
// Normalizzazione e conversioni
// ---------------------------------------------------------------------------
public static class Txt
{
    static readonly Regex Ws = new(@"\s+");
    static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    public static string ToText(object v, bool hyperlink = false)
    {
        switch (v)
        {
            case null: return "";
            case bool b: return b ? "Sì" : "No";
            case DateTime d:
                return d.TimeOfDay == TimeSpan.Zero ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                                                   : d.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
            case float f: return TrimNum(((double)f).ToString("F6", CultureInfo.InvariantCulture));
            case double f: return TrimNum(f.ToString("F6", CultureInfo.InvariantCulture));
            case decimal m: return m.ToString("0.############################", CultureInfo.InvariantCulture);
        }
        var s = System.Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
        if (hyperlink) s = CleanHyperlink(s);
        return s.Replace("\r\n", "\n").Replace("\r", "\n");
    }

    static string TrimNum(string s) => s.Contains('.') ? s.TrimEnd('0').TrimEnd('.') : s;

    /// I collegamenti ipertestuali Access sono "testo#indirizzo#sottoindirizzo#".
    public static string CleanHyperlink(string s)
    {
        if (s.Count(c => c == '#') >= 2)
        {
            var parts = s.Split('#');
            return parts[0].Trim() is { Length: > 0 } a ? a : parts[1].Trim();
        }
        return s;
    }

    public static string StripMarker(string s) => s.Trim().TrimStart('*').Trim();

    /// Chiave di confronto: senza asterisco iniziale, spazi compattati, maiuscolo.
    public static string NormKey(string s)
    {
        var k = Ws.Replace(StripMarker(s), " ").ToUpperInvariant();
        return k.Length > 0 ? k : K.EmptyKey;
    }

    public static bool HasMarker(string[] row) => row.Any(v => v.TrimStart().StartsWith('*'));

    static readonly Regex ReMy = new(@"^(\d{1,2})\s*[/.\-]\s*(\d{2}|\d{4})$");
    static readonly Regex ReDmy = new(@"^(\d{1,2})\s*[/.\-]\s*(\d{1,2})\s*[/.\-]\s*(\d{2}|\d{4})$");
    static readonly Regex ReY = new(@"^(\d{4})$");
    static readonly Regex ReSchool = new(@"^(\d{4})\s*/\s*(\d{2}|\d{4})$");

    static int Year(string y) { int v = int.Parse(y); return v < 100 ? v + 2000 : v; }

    /// Date approssimate come (inizio, fine) in mesi assoluti, o null.
    /// Formati: aaaa, mm/aaaa, m/aa, gg/mm/aaaa, anno scolastico aaaa/aa (set→ago).
    public static (int, int)? ParsePeriod(string s)
    {
        s = StripMarker(s);
        var m = ReSchool.Match(s);
        if (m.Success && int.Parse(m.Groups[1].Value) > 31)
        {
            int y = int.Parse(m.Groups[1].Value);
            return (y * 12 + 8, y * 12 + 19);
        }
        m = ReMy.Match(s);
        if (m.Success && int.Parse(m.Groups[1].Value) is >= 1 and <= 12)
        {
            int v = Year(m.Groups[2].Value) * 12 + int.Parse(m.Groups[1].Value) - 1;
            return (v, v);
        }
        m = ReDmy.Match(s);
        if (m.Success && int.Parse(m.Groups[2].Value) is >= 1 and <= 12)
        {
            int v = Year(m.Groups[3].Value) * 12 + int.Parse(m.Groups[2].Value) - 1;
            return (v, v);
        }
        m = ReY.Match(s);
        if (m.Success) { int y = int.Parse(m.Groups[1].Value); return (y * 12, y * 12 + 11); }
        return null;
    }

    /// Chiave per l'ordinamento "naturale": prima le date riconosciute, poi il testo (numeri come numeri).
    public sealed class SortKey : IComparable<SortKey>
    {
        readonly int _kind, _period;
        readonly object[] _parts;
        SortKey(int kind, int period, object[] parts) { _kind = kind; _period = period; _parts = parts; }

        public static SortKey Of(string s)
        {
            var p = ParsePeriod(s);
            if (p != null) return new SortKey(0, p.Value.Item1, Array.Empty<object>());
            var plain = new StringBuilder();
            foreach (var ch in StripMarker(s).Normalize(NormalizationForm.FormKD))
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) plain.Append(ch);
            var parts = Regex.Split(plain.ToString().ToLowerInvariant(), @"(\d+)")
                .Where(x => x != "")
                .Select(x => x.All(char.IsAsciiDigit) ? (object)System.Numerics.BigInteger.Parse(x) : x)
                .ToArray();
            return new SortKey(1, 0, parts);
        }

        public int CompareTo(SortKey o)
        {
            int c = _kind.CompareTo(o._kind);
            if (c != 0) return c;
            c = _period.CompareTo(o._period);
            if (c != 0) return c;
            for (int i = 0; i < Math.Min(_parts.Length, o._parts.Length); i++)
            {
                var (a, b) = (_parts[i], o._parts[i]);
                if (a is System.Numerics.BigInteger na && b is System.Numerics.BigInteger nb) c = na.CompareTo(nb);
                else if (a is System.Numerics.BigInteger) c = -1;           // numeri prima del testo
                else if (b is System.Numerics.BigInteger) c = 1;
                else c = string.CompareOrdinal((string)a, (string)b);
                if (c != 0) return c;
            }
            return _parts.Length.CompareTo(o._parts.Length);
        }
    }

    static readonly string[] DateFormats =
    {
        "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "dd/MM/yyyy", "d/M/yyyy H:mm", "d/M/yyyy", "dd/MM/yy", "d/M/yy",
        "dd-MM-yyyy", "d-M-yyyy", "dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm:ss",
    };

    /// Data (anche con ora) scritta in un campo: gg/mm/aaaa, gg-mm-aaaa, gg.mm.aaaa, aaaa-mm-gg. Null se non è una data.
    public static DateTime? ParseDate(string s)
    {
        s = StripMarker(s);
        return DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d) ? d : null;
    }

    public static int CompareNatural(string a, string b) => SortKey.Of(a).CompareTo(SortKey.Of(b));

    /// Uniforma maiuscole/minuscole secondo l'opzione scelta.
    public static string ApplyCase(string v, string mode) => mode switch
    {
        K.CaseUpper => v.ToUpper(It),
        K.CaseLower => v.ToLower(It),
        K.CaseTitle => TitleCase(v),
        _ => v,
    };

    static string TitleCase(string v)
    {
        // Maiuscola dopo spazi, apostrofi, trattini, punti e parentesi: "D'ANGELO" -> "D'Angelo"
        var sb = new StringBuilder(v.Length);
        bool start = true;
        foreach (var ch in v.ToLower(It))
        {
            sb.Append(start && char.IsLetter(ch) ? char.ToUpper(ch, It) : ch);
            start = !char.IsLetterOrDigit(ch);
        }
        return sb.ToString();
    }

    /// Opzioni di presentazione (asterisco, maiuscole/minuscole) applicate a un valore.
    public static string FormatCell(string v, PdfOptions o)
    {
        if (o.StripMarkers) v = StripMarker(v);
        return ApplyCase(v, o.EffectiveCase);
    }

    public static string PrettyName(string col)
    {
        col = col.Trim();
        if (col.Length > 3 && col.Any(char.IsLetter) && col == col.ToUpperInvariant()) col = col.ToLowerInvariant();
        return col.Length == 0 ? col : char.ToUpperInvariant(col[0]) + col[1..];
    }

    public static string KeyLabel(string k) => k == K.EmptyKey ? K.EmptyLabel : k;
}

// ---------------------------------------------------------------------------
// Dataset
// ---------------------------------------------------------------------------
public class Dataset
{
    public string Path = "", Table = "";
    public List<string> Columns = new();
    public List<string[]> Rows = new();
    public HashSet<string> HyperlinkColumns = new();
    public List<string> AutoNumberColumns = new();

    public int ColIndex(string name) => Columns.IndexOf(name);

    public static List<string> ListTables(string path)
    {
        using var db = new MdbFile(path);
        return db.TableNames();
    }

    public static Dataset Load(string path, string table)
    {
        using var db = new MdbFile(path);
        var t = db.GetTable(table);
        var hyper = t.Columns.Select(c => c.IsHyperlink).ToArray();
        var rows = db.IterRows(t).Select(r => r.Select((v, i) => Txt.ToText(v, hyper[i])).ToArray()).ToList();
        return new Dataset
        {
            Path = path, Table = table, Columns = t.Columns.Select(c => c.Name).ToList(), Rows = rows,
            HyperlinkColumns = t.Columns.Where(c => c.IsHyperlink).Select(c => c.Name).ToHashSet(),
            AutoNumberColumns = t.Columns.Where(c => c.IsAutoNumber).Select(c => c.Name).ToList(),
        };
    }
}

// ---------------------------------------------------------------------------
// Specifica di estrazione (salvabile come "profilo" .json, compatibile con la versione 1)
// ---------------------------------------------------------------------------
public class Condition
{
    [JsonPropertyName("field")] public string Field { get; set; } = "";
    [JsonPropertyName("op")] public string Op { get; set; } = "";
    [JsonPropertyName("value")] public string Value { get; set; } = "";
    public Condition() { }
    public Condition(string f, string op, string v = "") { Field = f; Op = op; Value = v; }
    public bool IsComplete => Field != "" && Op != "" && (K.OpWithoutValue(Op) || Value.Trim() != "");
}

public class SortSpec
{
    [JsonPropertyName("field")] public string Field { get; set; } = "";
    [JsonPropertyName("descending")] public bool Descending { get; set; }
    public SortSpec() { }
    public SortSpec(string f, bool desc = false) { Field = f; Descending = desc; }
}

public class PdfOptions
{
    [JsonPropertyName("title")] public string Title { get; set; } = Loc.T("Estrazione dati");
    [JsonPropertyName("notes")] public string Notes { get; set; } = "";
    [JsonPropertyName("orientation")] public string Orientation { get; set; } = "auto";   // auto | verticale | orizzontale
    [JsonPropertyName("font_size")] public double FontSize { get; set; }                  // 0 = automatico
    [JsonPropertyName("strip_markers")] public bool StripMarkers { get; set; }
    [JsonPropertyName("case_mode")] public string CaseMode { get; set; } = "";
    /// Solo per leggere i profili della versione 1 ("valori in MAIUSCOLO").
    [JsonPropertyName("uppercase")] public bool Uppercase { get; set; }
    [JsonPropertyName("allow_copy")] public bool AllowCopy { get; set; }
    [JsonPropertyName("allow_print")] public bool AllowPrint { get; set; } = true;
    [JsonIgnore] public string OpenPassword { get; set; } = "";                           // mai salvata
    [JsonPropertyName("show_filters")] public bool ShowFilters { get; set; } = true;
    [JsonPropertyName("show_origin")] public bool ShowOrigin { get; set; } = true;          // file, tabella, totale record
    [JsonPropertyName("page_break_groups")] public bool PageBreakGroups { get; set; }
    [JsonPropertyName("row_numbers")] public bool RowNumbers { get; set; } = true;
    // Intestazione personalizzata
    [JsonPropertyName("logo_path")] public string LogoPath { get; set; } = "";
    [JsonPropertyName("logo_data")] public string LogoData { get; set; } = "";            // copia del logo nel profilo (base64): funziona su un altro computer
    [JsonPropertyName("header_text")] public string HeaderText { get; set; } = "";
    [JsonPropertyName("header_field")] public string HeaderField { get; set; } = "";      // colonna da cui prendere il valore
    [JsonPropertyName("header_value")] public string HeaderValue { get; set; } = "";      // vuoto = valori dei record estratti
    [JsonPropertyName("header_only_filtered")] public bool HeaderOnlyFiltered { get; set; } = true; // elenco valori: solo record filtrati
    // Personalizzazione completa di ciò che viene stampato (solo le voci cambiate rispetto ai predefiniti)
    [JsonPropertyName("texts")] public Dictionary<string, string> Texts { get; set; } = new();
    [JsonPropertyName("column_titles")] public Dictionary<string, string> ColumnTitles { get; set; } = new();
    [JsonPropertyName("colors")] public Dictionary<string, string> Colors { get; set; } = new();

    /// Se il logo del profilo non c'è su questo computer, usa la copia inclusa nel profilo
    /// (salvata una volta nella cartella dei dati, con un nome che dipende dal contenuto).
    public void RestoreLogo()
    {
        if (LogoData == "") return;
        try
        {
            if (LogoPath == "" || !File.Exists(LogoPath))
            {
                var bytes = Convert.FromBase64String(LogoData);
                var ext = Path.GetExtension(LogoPath) is { Length: > 1 and <= 5 } e ? e : ".png";
                var dest = Path.Combine(Settings.DataDir, "logos", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..16] + ext);
                if (!File.Exists(dest)) { Directory.CreateDirectory(Path.GetDirectoryName(dest)!); File.WriteAllBytes(dest, bytes); }
                LogoPath = dest;
            }
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { /* resta il percorso originale: il logo verrà segnalato come mancante */ }
        LogoData = "";
    }

    /// Nome di una colonna come viene stampato (scelto dall'utente, altrimenti quello del database ripulito).
    public string ColumnName(string col) =>
        ColumnTitles != null && ColumnTitles.TryGetValue(col, out var t) && t.Trim() != "" ? t.Trim() : Txt.PrettyName(col);

    [JsonIgnore]
    public string EffectiveCase => CaseMode is K.CaseUpper or K.CaseLower or K.CaseTitle or K.CaseAsIs
        ? CaseMode : (Uppercase ? K.CaseUpper : K.CaseAsIs);
}

/// Evidenziazione delle righe nuove o modificate dopo una certa data.
public class HighlightOptions
{
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("use_days")] public bool UseDays { get; set; } = true;         // ultimi N giorni, altrimenti dalla data fissa
    [JsonPropertyName("days")] public int Days { get; set; } = 7;
    [JsonPropertyName("since")] public string Since { get; set; } = "";               // aaaa-mm-gg
    [JsonPropertyName("new_rows")] public bool NewRows { get; set; } = true;
    [JsonPropertyName("changed_rows")] public bool ChangedRows { get; set; } = true;
    [JsonPropertyName("changed_cells")] public bool ChangedCells { get; set; } = true;
    [JsonPropertyName("only_highlighted")] public bool OnlyHighlighted { get; set; }
    [JsonPropertyName("from_history")] public bool FromHistory { get; set; } = true;   // confronto con le fotografie (più preciso)
    [JsonPropertyName("key_column")] public string KeyColumn { get; set; } = "";      // "" = automatica
    [JsonPropertyName("from_date_column")] public bool FromDateColumn { get; set; }   // colonna data inserimento (meno preciso)
    [JsonPropertyName("date_column")] public string DateColumn { get; set; } = "";
    [JsonPropertyName("modified_column")] public string ModifiedColumn { get; set; } = "";
    [JsonPropertyName("manual")] public bool Manual { get; set; } = true;             // evidenziazioni fatte a mano

    public void Normalize()
    {
        Since ??= ""; KeyColumn ??= ""; DateColumn ??= ""; ModifiedColumn ??= "";
        Days = Math.Clamp(Days, 0, 3650);
    }

    /// Data da cui evidenziare (ore 0:00).
    public DateTime SinceDate(DateTime today)
    {
        if (UseDays) return today.Date.AddDays(-Days);
        return DateTime.TryParseExact(Since, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : today.Date;
    }
}

public class ExtractionSpec
{
    [JsonPropertyName("table")] public string Table { get; set; } = "";
    [JsonPropertyName("columns")] public List<string> Columns { get; set; } = new();
    [JsonPropertyName("value_filters")] public Dictionary<string, List<string>> ValueFilters { get; set; } = new();
    [JsonPropertyName("conditions")] public List<Condition> Conditions { get; set; } = new();
    [JsonPropertyName("match_all")] public bool MatchAll { get; set; } = true;
    [JsonPropertyName("marker")] public string Marker { get; set; } = K.MarkerAll;
    [JsonPropertyName("search")] public string Search { get; set; } = "";
    [JsonPropertyName("sort")] public List<SortSpec> Sort { get; set; } = new();
    [JsonPropertyName("group_by")] public string GroupBy { get; set; } = "";
    /// Unisce valori simili (sperimentale) e le equivalenze scritte a mano ("A = B").
    [JsonPropertyName("merge_similar")] public bool MergeSimilar { get; set; }
    [JsonPropertyName("equivalences")] public List<string> Equivalences { get; set; } = new();
    [JsonPropertyName("pdf")] public PdfOptions Pdf { get; set; } = new();
    [JsonPropertyName("highlight")] public HighlightOptions Highlight { get; set; } = new();
    /// File con il solo aspetto del PDF (niente tabella, colonne o filtri): si applica a qualsiasi database.
    [JsonPropertyName("appearance_only")] public bool AppearanceOnly { get; set; }
    [JsonPropertyName("_app")] public string App { get; set; } = "";

    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// portable: include una copia del logo, così il profilo funziona anche dove il file del logo non c'è.
    public string ToJson(bool portable = false)
    {
        App = $"{K.AppName} {K.AppVersion}";
        try { Pdf.LogoData = portable && Pdf.LogoPath != "" && File.Exists(Pdf.LogoPath) ? Convert.ToBase64String(File.ReadAllBytes(Pdf.LogoPath)) : ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Pdf.LogoData = ""; }
        Pdf.Uppercase = Pdf.EffectiveCase == K.CaseUpper;      // leggibile anche dalla versione 1
        Pdf.CaseMode = Pdf.EffectiveCase;
        return JsonSerializer.Serialize(this, JsonOpts);
    }

    public static ExtractionSpec FromJson(string text)
    {
        var s = JsonSerializer.Deserialize<ExtractionSpec>(text, JsonOpts) ?? throw new FormatException(Loc.T("Profilo vuoto."));
        s.Columns ??= new(); s.Equivalences ??= new(); s.Highlight ??= new(); s.Highlight.Normalize(); s.ValueFilters ??= new(); s.Conditions ??= new(); s.Sort ??= new(); s.Pdf ??= new();
        foreach (var c in s.Conditions) { c.Field ??= ""; c.Op ??= ""; c.Value ??= ""; }
        s.Pdf.Title ??= ""; s.Pdf.Notes ??= ""; s.Pdf.LogoPath ??= ""; s.Pdf.HeaderText ??= "";
        s.Pdf.HeaderField ??= ""; s.Pdf.HeaderValue ??= ""; s.Pdf.Texts ??= new(); s.Pdf.ColumnTitles ??= new(); s.Pdf.Colors ??= new(); s.Pdf.Orientation ??= "auto"; s.Pdf.CaseMode ??= "";
        s.Search ??= ""; s.GroupBy ??= ""; s.Table ??= ""; s.Marker ??= K.MarkerAll;
        s.Pdf.LogoData ??= "";
        s.Pdf.RestoreLogo();
        return s;
    }

    /// Copia del profilo con il solo aspetto del PDF.
    public ExtractionSpec Appearance()
    {
        var a = new ExtractionSpec { AppearanceOnly = true, Pdf = Clone().Pdf };
        a.Pdf.Title = "";                       // il titolo descrive i dati estratti, non l'aspetto
        return a;
    }

    public ExtractionSpec Clone() => FromJson(JsonSerializer.Serialize(this, JsonOpts)).WithPassword(Pdf.OpenPassword);

    ExtractionSpec WithPassword(string pw) { Pdf.OpenPassword = pw; return this; }

    /// Rimuove i riferimenti a campi inesistenti; restituisce gli avvisi.
    public List<string> ValidateAgainst(Dataset ds)
    {
        var warn = new List<string>();
        var cols = ds.Columns.ToHashSet();
        var missing = Columns.Where(c => !cols.Contains(c)).ToList();
        if (missing.Count > 0)
        {
            warn.Add(Loc.F("Colonne non presenti: {0}", string.Join(", ", missing)));
            Columns = Columns.Where(cols.Contains).ToList();
        }
        foreach (var f in ValueFilters.Keys.ToList())
            if (!cols.Contains(f)) { warn.Add(Loc.F("Filtro ignorato (campo inesistente): {0}", f)); ValueFilters.Remove(f); }
        var bad = Conditions.Where(c => c.Field != K.AnyField && !cols.Contains(c.Field)).ToList();
        foreach (var c in bad) warn.Add(Loc.F("Condizione ignorata (campo inesistente): {0}", c.Field));
        Conditions = Conditions.Except(bad).ToList();
        Sort = Sort.Where(s => cols.Contains(s.Field)).ToList();
        if (GroupBy != "" && !cols.Contains(GroupBy))
        {
            warn.Add(Loc.F("Raggruppamento ignorato (campo inesistente): {0}", GroupBy));
            GroupBy = "";
        }
        foreach (var (name, get, set) in new (string, Func<string>, Action<string>)[]
        {
            (Loc.T("Colonna identificativa ignorata (campo inesistente): {0}"), () => Highlight.KeyColumn, v => Highlight.KeyColumn = v),
            (Loc.T("Colonna data di inserimento ignorata (campo inesistente): {0}"), () => Highlight.DateColumn, v => Highlight.DateColumn = v),
            (Loc.T("Colonna data di modifica ignorata (campo inesistente): {0}"), () => Highlight.ModifiedColumn, v => Highlight.ModifiedColumn = v),
        })
            if (get() != "" && get() != HistoryKeys.WholeRow && !cols.Contains(get())) { warn.Add(string.Format(name, get())); set(""); }
        if (Pdf.HeaderField != "" && !cols.Contains(Pdf.HeaderField))
        {
            warn.Add(Loc.F("Valore in intestazione ignorato (campo inesistente): {0}", Pdf.HeaderField));
            Pdf.HeaderField = ""; Pdf.HeaderValue = "";
        }
        return warn;
    }
}

// ---------------------------------------------------------------------------
// Filtri
// ---------------------------------------------------------------------------
public class Filterer
{
    public readonly Dataset Ds;
    public readonly bool Similar;
    public readonly IReadOnlyList<string> Rules;
    readonly Dictionary<string, int> _idx = new();
    readonly string[][] _norm;      // chiave normale (maiuscolo, senza asterisco)
    readonly string[][] _keys;      // chiave di raggruppamento (uguale a _norm se non si uniscono valori)
    readonly bool[] _marker;
    readonly Func<string, string> _canon;
    readonly Dictionary<string, string>[] _labels;
    readonly Dictionary<string, List<string>>[] _variants;

    public Filterer(Dataset ds, bool similar = false, IEnumerable<string> rules = null)
    {
        Ds = ds;
        Similar = similar;
        Rules = (rules ?? Enumerable.Empty<string>()).Where(r => r.Trim() != "").Select(r => r.Trim()).ToList();
        for (int i = 0; i < ds.Columns.Count; i++) _idx[ds.Columns[i]] = i;
        _norm = ds.Rows.Select(r => r.Select(Txt.NormKey).ToArray()).ToArray();
        _canon = Equivalence.Canonicalizer(similar, Rules);
        var cache = new Dictionary<string, string>();
        _keys = _norm.Select(r => r.Select(n => cache.TryGetValue(n, out var k) ? k : cache[n] = _canon(n)).ToArray()).ToArray();
        _marker = ds.Rows.Select(Txt.HasMarker).ToArray();

        // etichetta di ogni gruppo = la grafia più frequente nei dati
        int nc = ds.Columns.Count;
        _labels = new Dictionary<string, string>[nc];
        _variants = new Dictionary<string, List<string>>[nc];
        for (int c = 0; c < nc; c++)
        {
            var counts = new Dictionary<string, Dictionary<string, int>>();
            for (int i = 0; i < _keys.Length; i++)
            {
                if (!counts.TryGetValue(_keys[i][c], out var d)) counts[_keys[i][c]] = d = new();
                d[_norm[i][c]] = d.GetValueOrDefault(_norm[i][c]) + 1;
            }
            _labels[c] = counts.ToDictionary(kv => kv.Key, kv => kv.Value
                .OrderByDescending(x => x.Value).ThenBy(x => Txt.SortKey.Of(x.Key)).First().Key);
            _variants[c] = counts.Where(kv => kv.Value.Count > 1).ToDictionary(kv => kv.Key,
                kv => kv.Value.Keys.OrderBy(Txt.SortKey.Of).ToList());
        }
    }

    /// Stesse regole di raggruppamento di questo Filterer?
    public bool SameGrouping(bool similar, IEnumerable<string> rules) =>
        similar == Similar && Rules.SequenceEqual((rules ?? Enumerable.Empty<string>()).Where(r => r.Trim() != "").Select(r => r.Trim()));

    public string Key(string raw) => _canon(Txt.NormKey(raw));
    public string KeyAt(int row, string field) => _keys[row][_idx[field]];

    /// Testo da mostrare per una chiave (con i valori uniti: la grafia più frequente).
    public string Label(string field, string key) =>
        key == K.EmptyKey ? K.EmptyLabel
        : _idx.TryGetValue(field, out int c) && _labels[c].TryGetValue(key, out var l) ? l : key;

    /// Grafie diverse riunite sotto la stessa chiave (vuoto se una sola).
    public IReadOnlyList<string> Variants(string field, string key) =>
        _idx.TryGetValue(field, out int c) && _variants[c].TryGetValue(key, out var v) ? v : Array.Empty<string>();

    bool CondMatches(Condition cond, IReadOnlyList<string> values)
    {
        string op = cond.Op, target = cond.Value.Trim();
        string tUp = target != "" ? Txt.NormKey(target) : "";
        string tKey = op is K.OpEquals or K.OpNotEquals ? _canon(tUp == "" ? K.EmptyKey : tUp) : "";
        var tPeriod = op is K.OpGe or K.OpLe ? Txt.ParsePeriod(target) : null;

        bool One(string v)
        {
            var k = Txt.NormKey(v);
            bool empty = k == K.EmptyKey;
            if (op == K.OpEmpty) return empty;
            if (op == K.OpNotEmpty) return !empty;
            if (op is K.OpGe or K.OpLe)
            {
                if (tPeriod == null) return false;
                var p = Txt.ParsePeriod(v);
                if (p == null) return false;
                return op == K.OpGe ? p.Value.Item1 >= tPeriod.Value.Item1 : p.Value.Item1 <= tPeriod.Value.Item2;
            }
            // "uguale/diverso" rispettano i valori uniti; "contiene/inizia" guardano il testo
            if (op is K.OpEquals or K.OpNotEquals) return (_canon(k) == tKey) == (op == K.OpEquals);
            if (empty) k = "";
            return op switch
            {
                K.OpContains => k.Contains(tUp, StringComparison.Ordinal),
                K.OpNotContains => !k.Contains(tUp, StringComparison.Ordinal),
                K.OpStarts => k.StartsWith(tUp, StringComparison.Ordinal),
                _ => false,
            };
        }

        if (cond.Field == K.AnyField)
            return op is K.OpNotContains or K.OpNotEquals or K.OpEmpty ? values.All(One) : values.Any(One);
        return One(values[0]);
    }

    public bool RowPasses(int i, ExtractionSpec spec, Dictionary<string, HashSet<string>> sel, string skipValueField = null)
    {
        var row = Ds.Rows[i];
        var keys = _keys[i];
        if (spec.Marker == K.MarkerWith && !_marker[i]) return false;
        if (spec.Marker == K.MarkerWithout && _marker[i]) return false;
        foreach (var (f, s) in sel)
        {
            if (s.Count == 0 || f == skipValueField || !_idx.TryGetValue(f, out int ci)) continue;
            if (!s.Contains(keys[ci])) return false;
        }
        if (spec.Search.Trim() != "")
        {
            var words = Txt.NormKey(spec.Search).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var joined = string.Join(" | ", _norm[i].Where(k => k != K.EmptyKey));
            if (!words.All(w => joined.Contains(w, StringComparison.Ordinal))) return false;
        }
        var results = new List<bool>();
        foreach (var c in spec.Conditions)
        {
            if (!c.IsComplete) continue;
            if (c.Field == K.AnyField) results.Add(CondMatches(c, row));
            else if (_idx.TryGetValue(c.Field, out int ci)) results.Add(CondMatches(c, new[] { row[ci] }));
        }
        if (results.Count > 0 && !(spec.MatchAll ? results.All(x => x) : results.Any(x => x))) return false;
        return true;
    }

    static Dictionary<string, HashSet<string>> Sets(ExtractionSpec spec) =>
        spec.ValueFilters.ToDictionary(kv => kv.Key, kv => kv.Value.ToHashSet());

    public List<int> FilterIndices(ExtractionSpec spec)
    {
        var sel = Sets(spec);
        return Enumerable.Range(0, Ds.Rows.Count).Where(i => RowPasses(i, spec, sel)).ToList();
    }

    /// Conteggio dei valori di `field` tra i record che passano gli ALTRI filtri.
    public Dictionary<string, int> FacetCounts(ExtractionSpec spec, string field)
    {
        var sel = Sets(spec);
        int ci = _idx[field];
        var counts = new Dictionary<string, int>();
        for (int i = 0; i < Ds.Rows.Count; i++)
            if (RowPasses(i, spec, sel, field))
                counts[_keys[i][ci]] = counts.GetValueOrDefault(_keys[i][ci]) + 1;
        return counts;
    }

    public Dictionary<string, int> AllValues(string field)
    {
        int ci = _idx[field];
        var counts = new Dictionary<string, int>();
        foreach (var keys in _keys) counts[keys[ci]] = counts.GetValueOrDefault(keys[ci]) + 1;
        return counts;
    }

    /// Riporta le spunte fatte con un altro raggruppamento sulle chiavi di questo.
    public Dictionary<string, HashSet<string>> Remap(Filterer old, Dictionary<string, HashSet<string>> sel)
    {
        var outp = new Dictionary<string, HashSet<string>>();
        foreach (var (f, s) in sel)
        {
            if (!_idx.TryGetValue(f, out int ci) || old.Ds != Ds) continue;
            var n = new HashSet<string>();
            for (int i = 0; i < _keys.Length; i++)
                if (s.Contains(old._keys[i][ci])) n.Add(_keys[i][ci]);
            if (n.Count > 0) outp[f] = n;
        }
        return outp;
    }

    public List<int> SortedIndices(List<int> indices, ExtractionSpec spec)
    {
        var outp = indices.ToList();
        for (int s = spec.Sort.Count - 1; s >= 0; s--)       // ordinamenti stabili, dall'ultimo criterio
        {
            var sk = spec.Sort[s];
            if (!_idx.TryGetValue(sk.Field, out int ci)) continue;
            var keyOf = outp.Distinct().ToDictionary(i => i, i =>
            {
                var v = Ds.Rows[i][ci];
                bool empty = Txt.StripMarker(v) == "";
                return (empty: sk.Descending ? (empty ? 0 : 1) : (empty ? 1 : 0), key: Txt.SortKey.Of(v));
            });
            int Cmp(int a, int b)
            {
                var (x, y) = (keyOf[a], keyOf[b]);
                int c = x.empty.CompareTo(y.empty);
                return c != 0 ? c : x.key.CompareTo(y.key);
            }
            outp = sk.Descending
                ? outp.OrderByDescending(i => i, Comparer<int>.Create(Cmp)).ToList()
                : outp.OrderBy(i => i, Comparer<int>.Create(Cmp)).ToList();
        }
        return outp;
    }

    /// Raggruppa mantenendo l'ordinamento interno. Senza raggruppamento: un solo gruppo.
    public List<(string Label, List<int> Rows)> Grouped(List<int> indices, ExtractionSpec spec)
    {
        var ordered = SortedIndices(indices, spec);
        if (spec.GroupBy == "" || !_idx.TryGetValue(spec.GroupBy, out int ci)) return new() { ("", ordered) };
        var groups = new Dictionary<string, List<int>>();
        foreach (var i in ordered)
        {
            if (!groups.TryGetValue(_keys[i][ci], out var l)) groups[_keys[i][ci]] = l = new();
            l.Add(i);
        }
        return groups.Keys
            .Select(k => (k, label: Label(spec.GroupBy, k)))
            .OrderBy(x => x.k == K.EmptyKey ? 1 : 0)
            .ThenBy(x => x.k == K.EmptyKey ? null : Txt.SortKey.Of(x.label))
            .Select(x => (x.label, groups[x.k])).ToList();
    }

    /// Valori distinti (etichette) di una colonna, tra tutti i record o solo tra quelli indicati.
    public List<string> DistinctLabels(string field, IEnumerable<int> rows = null)
    {
        if (!_idx.TryGetValue(field, out int ci)) return new();
        var keys = rows == null ? _keys.Select(k => k[ci]) : rows.Select(i => _keys[i][ci]);
        return keys.Where(k => k != K.EmptyKey).Distinct().Select(k => Label(field, k)).OrderBy(Txt.SortKey.Of).ToList();
    }

    /// Testo del valore in intestazione: quello scelto, oppure i valori distinti dei record estratti.
    public string HeaderValue(ExtractionSpec spec, List<int> indices, int maxValues = 6)
    {
        var p = spec.Pdf;
        if (p.HeaderField == "" || !_idx.ContainsKey(p.HeaderField)) return "";
        if (p.HeaderValue.Trim() != "" && p.HeaderValue != K.HeaderValueAuto)
            return Txt.FormatCell(p.HeaderValue.Trim(), p);
        var vals = DistinctLabels(p.HeaderField, indices).Select(l => Txt.ApplyCase(l, p.EffectiveCase)).ToList();
        var shown = string.Join(", ", vals.Take(maxValues));
        if (vals.Count > maxValues) shown += $" … (+{vals.Count - maxValues})";
        return shown;
    }
}

// ---------------------------------------------------------------------------
// Valori simili o equivalenti (sperimentale)
// ---------------------------------------------------------------------------
public static class Equivalence
{
    static readonly Dictionary<string, int> NumberWords = BuildNumberWords();
    static readonly HashSet<string> StopWords = new()
        { "DI", "DEL", "DELLA", "DELLO", "DELL", "DEI", "DEGLI", "DELLE", "D", "E", "ED", "IL", "LO", "LA", "L", "I", "GLI", "LE",
          "THE", "OF", "AND", "A", "AN" };
    static readonly HashSet<string> Saints = new() { "SAN", "SANTA", "SANTO", "SANT", "STA", "STO", "SS", "SAINT", "ST" };

    static Dictionary<string, int> BuildNumberWords()
    {
        var d = new Dictionary<string, int>();
        void Add(int n, params string[] ws) { foreach (var w in ws) d[w] = n; }
        Add(1, "UNO", "PRIMO", "PRIMA", "PRIMI", "PRIME"); Add(2, "DUE", "SECONDO", "SECONDA"); Add(3, "TRE", "TERZO", "TERZA");
        Add(4, "QUATTRO", "QUARTO", "QUARTA"); Add(5, "CINQUE", "QUINTO", "QUINTA"); Add(6, "SEI", "SESTO", "SESTA");
        Add(7, "SETTE", "SETTIMO", "SETTIMA"); Add(8, "OTTO", "OTTAVO", "OTTAVA"); Add(9, "NOVE", "NONO", "NONA");
        Add(10, "DIECI", "DECIMO", "DECIMA"); Add(11, "UNDICI"); Add(12, "DODICI"); Add(13, "TREDICI"); Add(14, "QUATTORDICI");
        Add(15, "QUINDICI"); Add(16, "SEDICI"); Add(17, "DICIASSETTE"); Add(18, "DICIOTTO"); Add(19, "DICIANNOVE");
        // inglese
        Add(1, "ONE", "FIRST"); Add(2, "TWO", "SECOND"); Add(3, "THREE", "THIRD"); Add(4, "FOUR", "FOURTH"); Add(5, "FIVE", "FIFTH");
        Add(6, "SIX", "SIXTH"); Add(7, "SEVEN", "SEVENTH"); Add(8, "EIGHT", "EIGHTH"); Add(9, "NINE", "NINTH"); Add(10, "TEN", "TENTH");
        Add(11, "ELEVEN", "ELEVENTH"); Add(12, "TWELVE", "TWELFTH"); Add(13, "THIRTEEN"); Add(14, "FOURTEEN"); Add(15, "FIFTEEN");
        Add(16, "SIXTEEN"); Add(17, "SEVENTEEN"); Add(18, "EIGHTEEN"); Add(19, "NINETEEN"); Add(20, "TWENTY", "TWENTIETH"); Add(30, "THIRTY");
        string[] units = { "", "UNO", "DUE", "TRE", "QUATTRO", "CINQUE", "SEI", "SETTE", "OTTO", "NOVE" };
        foreach (var (t, n) in new[] { ("VENTI", 20), ("TRENTA", 30), ("QUARANTA", 40), ("CINQUANTA", 50) })
        {
            d[t] = n;
            for (int u = 1; u <= 9; u++) d[(u is 1 or 8 ? t[..^1] : t) + units[u]] = n + u;   // ventuno, ventotto
        }
        return d;
    }

    static int Roman(string s)
    {
        if (s.Length < 2 || s.Any(c => "IVXLC".IndexOf(c) < 0)) return 0;
        int Val(char c) => c switch { 'I' => 1, 'V' => 5, 'X' => 10, 'L' => 50, _ => 100 };
        int total = 0;
        for (int i = 0; i < s.Length; i++)
            total += i + 1 < s.Length && Val(s[i]) < Val(s[i + 1]) ? -Val(s[i]) : Val(s[i]);
        return total > 0 && ToRoman(total) == s ? total : 0;               // solo numeri romani scritti bene
    }

    static string ToRoman(int n)
    {
        var sb = new StringBuilder();
        foreach (var (v, r) in new[] { (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
            while (n >= v) { sb.Append(r); n -= v; }
        return sb.ToString();
    }

    static string CollapseDoubles(string t) => Regex.Replace(t, @"(\p{L})\1+", "$1");

    static string[] Tokens(string normKey)
    {
        var s = new StringBuilder();
        foreach (var ch in normKey.Normalize(NormalizationForm.FormKD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) s.Append(ch);
        var t = Regex.Replace(s.ToString().ToUpperInvariant(), @"(\d+)\s*[°ºª^]", "$1 ");
        t = Regex.Replace(t, @"\b(\d+)(ST|ND|RD|TH)\b", "$1");                  // ordinali inglesi: 1st, 2nd, 3rd, 4th
        t = Regex.Replace(t, @"[^\p{L}\p{N}]+", " ");
        return t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    static string MapToken(string t)
    {
        if (NumberWords.TryGetValue(t, out int n)) return n.ToString();
        int r = Roman(t);
        if (r > 0) return r.ToString();
        if (Saints.Contains(t)) return "S";
        return CollapseDoubles(t);
    }

    /// Forma "di confronto" di un valore: senza accenti e punteggiatura, numeri in cifre (primo → 1, XXV → 25),
    /// doppie semplificate (BELLAVISTA → BELAVISTA), San/Santa → S, senza articoli e preposizioni.
    public static string FuzzyKey(string normKey)
    {
        if (normKey == K.EmptyKey) return normKey;
        var toks = Tokens(normKey).Select(MapToken).ToList();
        var kept = toks.Where(t => !StopWords.Contains(t)).ToList();
        var r = string.Join(" ", kept.Count > 0 ? kept : toks);
        return r == "" ? normKey : r;
    }

    /// Righe "valore = valore = …" (una per riga). Restituisce i gruppi di valori.
    public static List<List<string>> ParseRules(IEnumerable<string> rules) =>
        rules.Select(r => r.Split('=').Select(p => p.Trim()).Where(p => p != "").ToList()).Where(g => g.Count >= 2).ToList();

    /// Funzione chiave normale → chiave del gruppo.
    public static Func<string, string> Canonicalizer(bool similar, IEnumerable<string> rules)
    {
        string Base(string n) => similar ? FuzzyKey(n) : n;
        var parent = new Dictionary<string, string>();
        string Find(string x)
        {
            while (parent.TryGetValue(x, out var p) && p != x) x = parent[x] = parent.GetValueOrDefault(p, p);
            return x;
        }
        foreach (var g in ParseRules(rules))
        {
            var root = Find(Base(Txt.NormKey(g[0])));
            foreach (var other in g.Skip(1))
            {
                var o = Find(Base(Txt.NormKey(other)));
                if (o != root) parent[o] = root;
            }
        }
        return n => n == K.EmptyKey ? n : Find(Base(n));
    }

    /// Distanza di modifica con lettere scambiate contate come un solo errore ("FRIST" ~ "FIRST" = 1).
    public static int Levenshtein(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }

    static bool CloseToNumberWord(string word, string digits) =>
        NumberWords.Where(kv => kv.Value.ToString() == digits && kv.Key.Length >= 4)
                   .Any(kv => Levenshtein(word, kv.Key) <= 1 || Levenshtein(word, CollapseDoubles(kv.Key)) <= 1);

    /// Due valori "probabilmente uguali" (errori di battitura): differiscono in una sola parola, di poco,
    /// oppure una parola è un numero e l'altra il suo nome scritto male ("PIMO" ~ "1"). I numeri diversi restano diversi.
    public static bool LooksSimilar(string normA, string normB)
    {
        var a = FuzzyKey(normA).Split(' ');
        var b = FuzzyKey(normB).Split(' ');
        if (string.Join(" ", a) == string.Join(" ", b)) return true;
        if (a.Length == b.Length)
        {
            var diff = Enumerable.Range(0, a.Length).Where(i => a[i] != b[i]).ToList();
            if (diff.Count != 1) return false;
            string x = a[diff[0]], y = b[diff[0]];
            bool dx = x.All(char.IsDigit), dy = y.All(char.IsDigit);
            if (dx && dy) return false;
            if (dx) return CloseToNumberWord(y, x);
            if (dy) return CloseToNumberWord(x, y);
            int m = Math.Min(x.Length, y.Length);
            int minLen = a.Length == 1 ? 6 : 4;                            // cognomi brevi: ROSSI e ROSSO restano diversi
            return m >= minLen && Levenshtein(x, y) <= (m >= 8 ? 2 : 1);
        }
        if (Math.Abs(a.Length - b.Length) == 1)                            // "DUS MAN" ~ "DUSMAN"
            return string.Concat(a) == string.Concat(b);
        return false;
    }

    /// Gruppi di valori simili di una colonna, come proposte di regole "A = B".
    public static List<string> Suggest(IEnumerable<string> labels)
    {
        var vals = labels.Where(l => l != K.EmptyLabel).Distinct().ToList();
        var parent = Enumerable.Range(0, vals.Count).ToArray();
        int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        for (int i = 0; i < vals.Count; i++)
            for (int j = i + 1; j < vals.Count; j++)
                if (LooksSimilar(vals[i], vals[j])) parent[Find(j)] = Find(i);
        return Enumerable.Range(0, vals.Count).GroupBy(Find).Where(g => g.Count() > 1)
            .Select(g => string.Join(" = ", g.Select(i => vals[i]).OrderBy(Txt.SortKey.Of))).OrderBy(Txt.SortKey.Of).ToList();
    }
}

public static class Describe
{
    /// Riepilogo leggibile dei filtri attivi (per il PDF).
    public static List<string> Filters(ExtractionSpec spec, Filterer filt = null, int maxValues = 12)
    {
        var lines = new List<string>();
        foreach (var (f, sel) in spec.ValueFilters)
        {
            if (sel.Count == 0) continue;
            var vals = sel.Select(k => filt?.Label(f, k) ?? Txt.KeyLabel(k)).OrderBy(Txt.SortKey.Of).ToList();
            var shown = string.Join(", ", vals.Take(maxValues));
            if (vals.Count > maxValues) shown += $" … (+{vals.Count - maxValues})";
            lines.Add($"{spec.Pdf.ColumnName(f)}: {shown}");
        }
        var conds = spec.Conditions.Where(c => c.IsComplete).ToList();
        if (conds.Count > 0)
        {
            var parts = conds.Select(c =>
            {
                var f = c.Field == K.AnyField ? Loc.T(K.AnyField) : spec.Pdf.ColumnName(c.Field);
                var op = Loc.T(c.Op == K.OpGe ? "da" : c.Op == K.OpLe ? "fino a" : c.Op);
                return $"{f} {op}" + (K.OpWithoutValue(c.Op) ? "" : $" «{c.Value.Trim()}»");
            });
            lines.Add(Loc.F("Condizioni: {0}", string.Join(Loc.T(spec.MatchAll ? " E " : " O "), parts)));
        }
        if (spec.Marker == K.MarkerWith) lines.Add(Loc.T("Solo record contrassegnati con *"));
        else if (spec.Marker == K.MarkerWithout) lines.Add(Loc.T("Solo record senza contrassegno *"));
        if (spec.Search.Trim() != "") lines.Add(Loc.F("Ricerca libera: «{0}»", spec.Search.Trim()));
        if (spec.Highlight.Enabled && spec.Highlight.OnlyHighlighted)
            lines.Add(Loc.F("Solo righe nuove, modificate o evidenziate dal {0:dd/MM/yyyy}", spec.Highlight.SinceDate(DateTime.Today)));
        if (spec.MergeSimilar || spec.Equivalences.Count > 0) lines.Add(Loc.T("Valori simili o equivalenti considerati uguali (sperimentale)"));
        return lines;
    }
}
