// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Test automatici (nessuna dipendenza esterna):
//   dotnet run --project tests/AccessPdfExtractor.Tests                       -> test sui dati in memoria e sugli esempi
//   dotnet run --project tests/AccessPdfExtractor.Tests -- DB.mdb RIF.tsv OUT -> anche confronto con un database e PDF di prova in OUT
using System.Globalization;
using System.IO.Compression;
using System.Text;
using AccessPdfExtractor;

int failed = 0, passed = 0;
var testHome = Path.Combine(Path.GetTempPath(), "AccessPdfTestHome");
Environment.SetEnvironmentVariable("ACCESSPDF_SETTINGS_DIR", Path.Combine(testHome, "settings"));
Environment.SetEnvironmentVariable("ACCESSPDF_DATA_DIR", Path.Combine(testHome, "data"));
Loc.Set("it");
var repo = AppContext.BaseDirectory;
while (repo != null && !File.Exists(Path.Combine(repo, "Directory.Build.props"))) repo = Path.GetDirectoryName(repo);
void Check(bool ok, string what)
{
    if (ok) passed++;
    else { failed++; Console.WriteLine("FALLITO: " + what); }
}
void Eq<T>(T actual, T expected, string what) =>
    Check(EqualityComparer<T>.Default.Equals(actual, expected), $"{what}: atteso «{expected}», ottenuto «{actual}»");
void SeqEq(IEnumerable<string> actual, IEnumerable<string> expected, string what) =>
    Check(actual.SequenceEqual(expected), $"{what}: atteso [{string.Join(", ", expected)}], ottenuto [{string.Join(", ", actual)}]");

string[] COLS = { "sede", "cognome", "nome", "corso", "scadenza", "anno nascita" };
string[][] ROWS =
{
    new[] { "*MARE", "*ROSSI", "ANNA", "NUOTO", "libera", "2016" },
    new[] { "mare", "bianchi", "luca", "yoga", "09/2027", "2018" },
    new[] { "CENTRO", "VERDI", "Marco", "YOGA", "12/2026", "2014" },
    new[] { "centro ", "neri", "giulia", "", "NON SCADE", "adulto" },
    new[] { "COLLINA", "Àlvarez", "José", "pilates", "30/11/2026", "2020" },
};
Dataset Ds() => new() { Path = "prova.mdb", Table = "iscritti", Columns = COLS.ToList(), Rows = ROWS.Select(r => (string[])r.Clone()).ToList() };
var ds = Ds();
var f = new Filterer(ds);
IEnumerable<string> Names(IEnumerable<int> idx) => idx.Select(i => ds.Rows[i][1]);

// --- utilità ---------------------------------------------------------------
Eq(MdbFile.DecodeText(Encoding.Unicode.GetBytes("Città")), "Città", "testo UTF-16");
Eq(MdbFile.DecodeText(new byte[] { 0xFF, 0xFE, (byte)'C', (byte)'i', (byte)'a', (byte)'o' }), "Ciao", "testo compresso");
Eq(MdbFile.DecodeText(new byte[] { 0xFF, 0xFE, (byte)'A', (byte)'B', 0 }.Concat(Encoding.Unicode.GetBytes("€")).ToArray()), "AB€", "testo misto");
Eq(Txt.NormKey(" *mare "), "MARE", "norm_key");
Eq(Txt.NormKey("  "), K.EmptyKey, "norm_key vuoto");
Eq(Txt.NormKey("s  giovanni"), "S GIOVANNI", "norm_key spazi");
Eq(Txt.CleanHyperlink(@"#\\srv\dir\file#"), @"\\srv\dir\file", "hyperlink percorso");
Eq(Txt.CleanHyperlink("Sito#http://x.it#"), "Sito", "hyperlink testo");
Eq(Txt.ParsePeriod("2026"), (2026 * 12, 2026 * 12 + 11), "periodo anno");
Eq(Txt.ParsePeriod("09/2026"), (2026 * 12 + 8, 2026 * 12 + 8), "periodo mese");
Eq(Txt.ParsePeriod("9/26"), (2026 * 12 + 8, 2026 * 12 + 8), "periodo m/aa");
Eq(Txt.ParsePeriod("30/11/2026"), (2026 * 12 + 10, 2026 * 12 + 10), "periodo data");
Eq(Txt.ParsePeriod("2020/21"), (2020 * 12 + 8, 2021 * 12 + 7), "periodo anno scolastico");
Eq(Txt.ParsePeriod("libera"), null, "periodo non data");
Eq(Txt.ToText(1.5f), "1.5", "float");
Eq(Txt.ToText(12.50m), "12.5", "decimale");
Eq(Txt.ToText(new DateTime(2026, 3, 1)), "01/03/2026", "data");
Eq(Txt.ToText(new DateTime(2026, 3, 1, 9, 5, 0)), "01/03/2026 09:05", "data e ora");
Eq(Txt.PrettyName("CERTIFICATO"), "Certificato", "nome colonna");

// --- maiuscole/minuscole ----------------------------------------------------
Eq(Txt.ApplyCase("d'ANGELO maria-luisa", K.CaseTitle), "D'Angelo Maria-Luisa", "iniziali maiuscole");
Eq(Txt.ApplyCase("Àlvarez", K.CaseUpper), "ÀLVAREZ", "maiuscolo");
Eq(Txt.ApplyCase("ROSSI", K.CaseLower), "rossi", "minuscolo");
Eq(Txt.ApplyCase("Rossi", K.CaseAsIs), "Rossi", "invariato");
var legacy = ExtractionSpec.FromJson("{\"pdf\": {\"uppercase\": true}}");
Eq(legacy.Pdf.EffectiveCase, K.CaseUpper, "profilo v1 con uppercase");
Eq(ExtractionSpec.FromJson("{}").Pdf.EffectiveCase, K.CaseAsIs, "profilo vuoto");

// --- filtri ----------------------------------------------------------------
var spec = new ExtractionSpec { ValueFilters = new() { ["sede"] = new() { "MARE" } } };
SeqEq(Names(f.FilterIndices(spec)), new[] { "*ROSSI", "bianchi" }, "filtro valori");
spec = new ExtractionSpec { ValueFilters = new() { ["sede"] = new() { "MARE", "CENTRO" }, ["corso"] = new() { "YOGA" } } };
SeqEq(Names(f.FilterIndices(spec)), new[] { "bianchi", "VERDI" }, "filtri combinati");
SeqEq(Names(f.FilterIndices(new ExtractionSpec { ValueFilters = new() { ["corso"] = new() { K.EmptyKey } } })), new[] { "neri" }, "filtro vuoto");

var le = new Condition("scadenza", K.OpLe, "12/2026");
var ge = new Condition("anno nascita", K.OpGe, "2016");
SeqEq(Names(f.FilterIndices(new ExtractionSpec { Conditions = new() { le } })), new[] { "VERDI", "Àlvarez" }, "fino a");
SeqEq(Names(f.FilterIndices(new ExtractionSpec { Conditions = new() { ge } })), new[] { "*ROSSI", "bianchi", "Àlvarez" }, "da");
SeqEq(Names(f.FilterIndices(new ExtractionSpec { Conditions = new() { le, ge }, MatchAll = true })), new[] { "Àlvarez" }, "E");
SeqEq(Names(f.FilterIndices(new ExtractionSpec { Conditions = new() { le, ge }, MatchAll = false })), new[] { "*ROSSI", "bianchi", "VERDI", "Àlvarez" }, "O");
SeqEq(Names(f.FilterIndices(new ExtractionSpec { Conditions = new() { new("corso", K.OpEmpty) } })), new[] { "neri" }, "è vuoto");
SeqEq(Names(f.FilterIndices(new ExtractionSpec { Conditions = new() { new("corso", K.OpNotContains, "yog") } })), new[] { "*ROSSI", "neri", "Àlvarez" }, "non contiene");
SeqEq(Names(f.FilterIndices(new ExtractionSpec { Conditions = new() { new(K.AnyField, K.OpContains, "josé") } })), new[] { "Àlvarez" }, "qualsiasi campo");
Eq(f.FilterIndices(new ExtractionSpec { Conditions = new() { new("scadenza", K.OpLe, "") } }).Count, 5, "condizione incompleta");
SeqEq(Names(f.FilterIndices(new ExtractionSpec { Marker = K.MarkerWith })), new[] { "*ROSSI" }, "con asterisco");
Eq(f.FilterIndices(new ExtractionSpec { Marker = K.MarkerWithout }).Count, 4, "senza asterisco");
SeqEq(Names(f.FilterIndices(new ExtractionSpec { Search = "centro giulia" })), new[] { "neri" }, "ricerca libera");
var facets = f.FacetCounts(new ExtractionSpec { ValueFilters = new() { ["sede"] = new() { "CENTRO" }, ["corso"] = new() { "YOGA" } } }, "sede");
Check(facets.Count == 2 && facets["MARE"] == 1 && facets["CENTRO"] == 1, "conteggi per categoria");

// --- ordinamento e gruppi ----------------------------------------------------
var all = Enumerable.Range(0, ds.Rows.Count).ToList();
SeqEq(Names(f.SortedIndices(all, new ExtractionSpec { Sort = new() { new("cognome") } })), new[] { "Àlvarez", "bianchi", "neri", "*ROSSI", "VERDI" }, "ordinamento");
Eq(Names(f.SortedIndices(all, new ExtractionSpec { Sort = new() { new("corso", true) } })).Last(), "neri", "vuoti in fondo (decrescente)");
var groups = f.Grouped(all, new ExtractionSpec { GroupBy = "sede", Sort = new() { new("cognome") } });
SeqEq(groups.Select(g => g.Label), new[] { "CENTRO", "COLLINA", "MARE" }, "gruppi");
SeqEq(Names(groups[0].Rows), new[] { "neri", "VERDI" }, "ordine nel gruppo");

// --- valore in intestazione ----------------------------------------------------
var hs = new ExtractionSpec { ValueFilters = new() { ["sede"] = new() { "CENTRO" } } };
hs.Pdf.HeaderField = "sede";
Eq(f.HeaderValue(hs, f.FilterIndices(hs)), "CENTRO", "intestazione automatica");
hs.Pdf.CaseMode = K.CaseTitle;
Eq(f.HeaderValue(hs, f.FilterIndices(hs)), "Centro", "intestazione con iniziali maiuscole");
hs.Pdf.HeaderValue = "collina";
Eq(f.HeaderValue(hs, all), "Collina", "intestazione con valore scelto");

// --- profili --------------------------------------------------------------------
var ps = new ExtractionSpec
{
    Table = "iscritti", Columns = new() { "cognome" }, ValueFilters = new() { ["sede"] = new() { "CENTRO" } },
    Conditions = new() { new("scadenza", K.OpLe, "2026") }, Sort = new() { new("cognome", true) }, GroupBy = "sede",
};
ps.Pdf.OpenPassword = "segreta";
ps.Pdf.Title = "Prova";
ps.Pdf.LogoPath = @"C:\loghi\logo.png";
ps.Pdf.ShowOrigin = false;
ps.Pdf.CaseMode = K.CaseTitle;
var json = ps.ToJson();
Check(!json.Contains("segreta"), "password non salvata nel profilo");
var back = ExtractionSpec.FromJson(json);
Eq(back.Conditions[0].Value, "2026", "profilo: condizioni");
Check(back.Sort[0].Descending && back.ValueFilters["sede"][0] == "CENTRO", "profilo: ordinamento e filtri");
Check(back.Pdf.Title == "Prova" && back.Pdf.OpenPassword == "" && back.Pdf.LogoPath == @"C:\loghi\logo.png", "profilo: opzioni PDF");
Check(!back.Pdf.ShowOrigin && back.Pdf.EffectiveCase == K.CaseTitle, "profilo: origine e maiuscole");
// profilo portabile: copia del logo nel file, ricreata dove il logo originale non c'è
var logoSrc = Path.Combine(Path.GetTempPath(), "AccessPdfTestLogo", "logo.png");
Directory.CreateDirectory(Path.GetDirectoryName(logoSrc)!);
var logoBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };
File.WriteAllBytes(logoSrc, logoBytes);
ps.Pdf.LogoPath = logoSrc;
var portable = ps.ToJson(portable: true);
Check(portable.Contains("logo_data") && !ps.ToJson().Contains("iVBORw"), "logo incluso solo nel profilo portabile");
File.Delete(logoSrc);
var moved = ExtractionSpec.FromJson(portable);
Check(moved.Pdf.LogoPath != logoSrc && File.Exists(moved.Pdf.LogoPath) && File.ReadAllBytes(moved.Pdf.LogoPath).SequenceEqual(logoBytes)
      && moved.Pdf.LogoData == "", "logo ricreato su un altro computer");
// solo l'aspetto del PDF: niente dati, si applica a qualsiasi database
ps.Pdf.LogoPath = moved.Pdf.LogoPath;
var look = ExtractionSpec.FromJson(ps.Appearance().ToJson(portable: true));
Check(look.AppearanceOnly && look.Table == "" && look.Columns.Count == 0 && look.ValueFilters.Count == 0 && look.Pdf.Title == ""
      && !look.Pdf.ShowOrigin && look.Pdf.EffectiveCase == K.CaseTitle && File.Exists(look.Pdf.LogoPath), "esportazione del solo aspetto del PDF");
ps.Pdf.LogoPath = @"C:\loghi\logo.png";
var bad = new ExtractionSpec { Columns = new() { "cognome", "inesistente" }, GroupBy = "nulla" };
var warns = bad.ValidateAgainst(ds);
Check(bad.Columns.SequenceEqual(new[] { "cognome" }) && bad.GroupBy == "" && warns.Count == 2, "validazione profilo");
var dtext = string.Join(" | ", Describe.Filters(new ExtractionSpec { ValueFilters = new() { ["sede"] = new() { "CENTRO" } }, Conditions = new() { le } }));
Check(dtext.Contains("Sede: CENTRO") && dtext.Contains("Scadenza fino a «12/2026»"), "riepilogo filtri: " + dtext);

// --- valori simili / equivalenze (sperimentale) ------------------------------------
Eq(Equivalence.FuzzyKey("VILLAGGIO PRIMO MAGGIO"), Equivalence.FuzzyKey("VILLAGGIO 1 MAGGIO"), "primo = 1");
Eq(Equivalence.FuzzyKey("COLINA"), Equivalence.FuzzyKey("COLLINA"), "doppie");
Eq(Equivalence.FuzzyKey("SCUOLA XXV APRILE"), Equivalence.FuzzyKey("SCUOLA 25 APRILE"), "numeri romani");
Eq(Equivalence.FuzzyKey("VIA VENTOTTO OTTOBRE"), Equivalence.FuzzyKey("VIA 28 OTTOBRE"), "numeri composti");
Eq(Equivalence.FuzzyKey("S. GIOVANNI IN M."), Equivalence.FuzzyKey("SAN GIOVANNI IN M"), "San = S.");
Eq(Equivalence.FuzzyKey("SCUOLA DELL'INFANZIA"), Equivalence.FuzzyKey("SCUOLA INFANZIA"), "articoli e preposizioni");
Check(Equivalence.FuzzyKey("SCUOLA PRIMARIA 12") != Equivalence.FuzzyKey("SCUOLA PRIMARIA 13"), "numeri diversi restano diversi");
Check(Equivalence.LooksSimilar("VILLAGGIO PIMO MAGGIO", "VILLAGGIO 1 MAGGIO"), "suggerimento: pimo ~ 1");
Check(Equivalence.LooksSimilar("SCUOLA MATERNA GIRASOLE", "SCUOLA MATERNA GIRASOLI"), "suggerimento: una lettera");
Check(!Equivalence.LooksSimilar("ROSSI", "ROSSO"), "cognomi brevi diversi");
Check(!Equivalence.LooksSimilar("SCUOLA PRIMARIA 12", "SCUOLA PRIMARIA 13"), "suggerimento: numeri diversi");
SeqEq(Equivalence.Suggest(new[] { "VILLAGGIO 1 MAGGIO", "VILLAGGIO PIMO MAGGIO", "CENTRO", "SCUOLA 3" }),
      new[] { "VILLAGGIO 1 MAGGIO = VILLAGGIO PIMO MAGGIO" }, "proposte di equivalenza");

var simDs = new Dataset { Path = "p.mdb", Table = "t", Columns = new() { "sede", "scuola" }, Rows = new()
{
    new[] { "Collina", "Villaggio primo maggio" }, new[] { "COLLINA", "villaggio 1 maggio" },
    new[] { "colina", "Villaggio pimo maggio" }, new[] { "CENTRO", "Scuola XXV aprile" },
} };
var plain = new Filterer(simDs);
Eq(plain.AllValues("sede").Count, 3, "senza unione: 3 centri");
var sim = new Filterer(simDs, similar: true);
Eq(sim.AllValues("sede").Count, 2, "con unione: 2 centri");
Eq(sim.Label("sede", sim.KeyAt(2, "sede")), "COLLINA", "etichetta = grafia più frequente");
Eq(sim.Variants("sede", sim.KeyAt(0, "sede")).Count, 2, "varianti riunite");
Eq(sim.AllValues("scuola").Count, 3, "scuole: pimo resta a parte senza regola");
var ruled = new Filterer(simDs, true, new[] { "villaggio pimo maggio = villaggio 1 maggio" });
Eq(ruled.AllValues("scuola").Count, 2, "scuole: unite con la regola");
var ruledPlain = new Filterer(simDs, false, new[] { "Colina = COLLINA" });
Eq(ruledPlain.AllValues("sede").Count, 2, "regola senza unione automatica");
var sspec = new ExtractionSpec { ValueFilters = new() { ["sede"] = new() { sim.KeyAt(0, "sede") } }, MergeSimilar = true };
Eq(sim.FilterIndices(sspec).Count, 3, "filtro su valore unito");
Eq(sim.FilterIndices(new ExtractionSpec { Conditions = new() { new("sede", K.OpEquals, "colina") } }).Count, 3, "uguale a con valori uniti");
var remapped = sim.Remap(plain, new() { ["sede"] = new() { "COLINA" } });
Eq(remapped["sede"].Count, 1, "spunte riportate dopo l'unione");
Eq(sim.FilterIndices(new ExtractionSpec { ValueFilters = remapped.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()) }).Count, 3, "spunte riportate: tutte le grafie");
var groupsSim = sim.Grouped(Enumerable.Range(0, 4).ToList(), new ExtractionSpec { GroupBy = "sede" });
SeqEq(groupsSim.Select(g => g.Label), new[] { "CENTRO", "COLLINA" }, "gruppi con valori uniti");
var eqJson = ExtractionSpec.FromJson(new ExtractionSpec { MergeSimilar = true, Equivalences = new() { "A = B" } }.ToJson());
Check(eqJson.MergeSimilar && eqJson.Equivalences.SequenceEqual(new[] { "A = B" }), "profilo: equivalenze");

// --- storico ed evidenziazione delle novità ------------------------------------------
Eq(Txt.ParseDate("10/12/2026"), new DateTime(2026, 12, 10), "data gg/mm/aaaa");
Eq(Txt.ParseDate("2026-12-10"), new DateTime(2026, 12, 10), "data aaaa-mm-gg");
Eq(Txt.ParseDate("10/12/2026 14:30"), new DateTime(2026, 12, 10, 14, 30, 0), "data con ora");
Eq(Txt.ParseDate("libera"), null, "non è una data");
var histRoot = Path.Combine(Path.GetTempPath(), "AccessPdfTestHistory");
if (Directory.Exists(histRoot)) Directory.Delete(histRoot, true);
Dataset Hds(params string[][] rows) => new() { Path = Path.Combine(Path.GetTempPath(), "prova", "iscrizioni.mdb"), Table = "iscritti", Columns = new() { "id", "cognome", "corso", "inserita" },
    AutoNumberColumns = new() { "id" }, Rows = rows.Select(r => (string[])r.Clone()).ToList() };
var v1 = Hds(new[] { "1", "ROSSI", "NUOTO", "01/11/2026" }, new[] { "2", "BIANCHI", "YOGA", "15/11/2026" });
var v2 = Hds(new[] { "1", "ROSSI", "NUOTO", "01/11/2026" }, new[] { "2", "BIANCHI", "PILATES", "15/11/2026" },
             new[] { "3", "VERDI", "SELETTIVA", "09/12/2026" });
var store = new HistoryStore(v1.Path, v1.Table, histRoot, shared: false);    // locale: cifrato
Check(store.Take(v1, 6, new DateTime(2026, 12, 1, 9, 0, 0)), "prima fotografia scritta");
Check(!store.Take(v1, 6, new DateTime(2026, 12, 3, 9, 0, 0)), "database uguale: nessuna fotografia nuova");
Eq(store.List().Single().Verified, new DateTime(2026, 12, 3, 9, 0, 0), "data di verifica aggiornata");
Check(store.Take(v2, 6, new DateTime(2026, 12, 10, 9, 0, 0)), "database cambiato: fotografia nuova");
Check(Directory.GetFiles(store.Dir, "*.snap").All(f => !File.ReadAllText(f).Contains("ROSSI")), "fotografie cifrate");
var ho = new HighlightOptions { Enabled = true, UseDays = false, Since = "2026-12-05" };
var hl = Highlights.Compute(v2, ho, store, new DateTime(2026, 12, 11));
Eq(hl.KeyColumn, "id", "colonna identificativa = contatore");
Check(hl.Get(2)?.New == true && hl.Get(1)?.Changed == true && !hl.Has(0), "nuova e modificata dal 05/12");
Eq(hl.Get(1).OldValues[2], "YOGA", "valore precedente della casella");
ho.Since = "2026-12-10";      // tra la verifica del 3/12 e la fotografia del 10/12 9:00: la novità può essere del 10/12
Eq(Highlights.Compute(v2, ho, store, new DateTime(2026, 12, 11)).Rows.Count, 2, "dal 10/12: cambiamento avvenuto dopo il 3/12");
ho.Since = "2026-12-11";
Eq(Highlights.Compute(v2, ho, store, new DateTime(2026, 12, 12)).Rows.Count, 0, "dall'11/12 nessuna novità");
ho.Since = "2026-11-01";
var early = Highlights.Compute(v2, ho, store, new DateTime(2026, 12, 11));
Check(early.Has(2) && early.Info.Any(i => i.Contains("solo dal")), "data prima dello storico: avviso");
ho.Since = "2026-12-05"; ho.ChangedRows = false; ho.ChangedCells = false;
Check(!Highlights.Compute(v2, ho, store, new DateTime(2026, 12, 11)).Has(1), "modifiche non richieste");
ho.ChangedRows = true; ho.ChangedCells = true;
ho.UseDays = true; ho.Days = 3;
Eq(ho.SinceDate(new DateTime(2026, 12, 11, 15, 0, 0)), new DateTime(2026, 12, 8), "ultimi 3 giorni");
ho.UseDays = false;
store.UpdateManual("id", m => { m["1"] = true; m["3"] = false; });
var man = Highlights.Compute(v2, ho, store, new DateTime(2026, 12, 11));
Check(man.Get(0)?.Manual == true && !man.Has(2) && man.Has(1), "evidenziazioni manuali (sì e no)");
store.UpdateManual("id", m => m.Clear());
var dateOnly = new HighlightOptions { Enabled = true, UseDays = false, Since = "2026-11-10", FromHistory = false, FromDateColumn = true, DateColumn = "inserita" };
var dh = Highlights.Compute(v2, dateOnly, null, new DateTime(2026, 12, 11));
Check(!dh.Has(0) && dh.Get(1)?.New == true && dh.Get(2)?.New == true, "novità dalla colonna data");
var noId = new Dataset { Path = v2.Path, Table = "t", Columns = new() { "cognome" }, Rows = new() { new[] { "A" }, new[] { "A" }, new[] { "B" } } };
Eq(HistoryKeys.Resolve(noId, ""), HistoryKeys.WholeRow, "senza identificativo: riga intera");
SeqEq(HistoryKeys.Keys(noId.Columns, noId.Rows, HistoryKeys.WholeRow, noId.Columns), new[] { "A", "A#2", "B" }, "chiavi duplicate distinte");
var old = new HistoryStore(v1.Path, "vecchia", histRoot, shared: false);
for (int m = 12; m >= 0; m--) old.Take(Hds(new[] { m.ToString(), "X", "Y", "" }), 6, new DateTime(2026, 12, 1).AddMonths(-m));
var kept = old.List();
Check(kept.Count == 8 && kept[0].Taken == new DateTime(2026, 5, 1), $"mesi conservati: {kept.Count} fotografie dal {kept[0].Taken:d}");
var hjson = ExtractionSpec.FromJson(new ExtractionSpec { Highlight = new() { Enabled = true, Days = 3, DateColumn = "inserita", FromDateColumn = true } }.ToJson());
Check(hjson.Highlight.Enabled && hjson.Highlight.Days == 3 && hjson.Highlight.DateColumn == "inserita", "profilo: evidenziazione");
// storico condiviso: più "computer" (thread) scrivono insieme sulla stessa cartella
var nas = Path.Combine(histRoot, "nas");
// percorso valido su Windows e Linux (un percorso «C:\…» su Linux sarebbe un solo nome di file)
var nasDbPath = Path.Combine(Path.GetTempPath(), "nas", "iscrizioni.mdb");
var shared = new HistoryStore(nasDbPath, "iscritti", nas, shared: true);
Check(shared.Shared && Path.GetFileName(shared.Base) == ".iscrizioni.mdb.accesspdf", "cartella condivisa accanto al database");
var workers = Enumerable.Range(0, 8).Select(w => Task.Run(() =>
{
    for (int k = 0; k < 25; k++) new HistoryStore(nasDbPath, "iscritti", nas, shared: true).UpdateManual("id", m => m[$"{w}-{k}"] = true);
})).ToArray();
Task.WaitAll(workers);
Eq(shared.LoadManual("id").Count, 200, "scelte manuali da 8 computer insieme: nessuna persa");
var takers = Enumerable.Range(0, 6).Select(_ => Task.Run(() => new HistoryStore(nasDbPath, "iscritti", nas, shared: true).Take(v2, 6))).ToArray();
Task.WaitAll(takers);
Check(takers.Count(t => t.Result) == 1 && shared.List().Count == 1, "6 fotografie contemporanee dello stesso stato: una sola salvata");
Check(Directory.GetFiles(shared.Dir, "*.tmp").Length == 0, "nessun file temporaneo rimasto");
Check(File.ReadAllLines(shared.LogPath).Length == 1 && File.ReadAllText(shared.LogPath).Contains(Environment.MachineName), "registro comune con il nome del computer");
shared.UpdateConfig(c => c.Months = 3);
Eq(shared.Months(6), 3, "mesi da conservare decisi nella configurazione comune");
Eq(new HistoryStore(nasDbPath, "", nas, shared: false).Months(6), 6, "storico locale: mesi delle impostazioni");
// storico della versione precedente (altra cartella, indice «indice.json») con l'originale; quello nuovo ha solo lo stato modificato
var upg = Path.Combine(histRoot, "upgrade");
var prev = new HistoryStore(nasDbPath, "iscritti", upg, shared: true);
prev.Take(v1, 6, DateTime.Now.AddDays(-20));
prev.UpdateManual("id", m => m["1"] = true);
var prevDir = Path.Combine(upg, ".iscrizioni.mdb.precedente");
Directory.Move(prev.Base, prevDir);
var prevTable = Path.Combine(prevDir, Path.GetFileName(prev.Dir));
File.Move(Path.Combine(prevTable, "index.json"), Path.Combine(prevTable, "indice.json"));
File.Move(Path.Combine(prevTable, "manual-marks.json"), Path.Combine(prevTable, "manuali.json"));
var upgraded = new HistoryStore(nasDbPath, "iscritti", upg, shared: true);
upgraded.Take(v2, 6, DateTime.Now.AddDays(-1));
upgraded = new HistoryStore(nasDbPath, "iscritti", upg, shared: true);   // riapertura: importa le fotografie precedenti
Eq(upgraded.List().Count, 2, "fotografie della versione precedente importate");
var uh = Highlights.Compute(v2, new HighlightOptions { Enabled = true, Days = 30 }, upgraded, DateTime.Now);
Check(uh.Get(1)?.OldValues.GetValueOrDefault(2) == "YOGA" && uh.Get(0)?.Manual == true, "casella modificata riconosciuta dallo storico precedente");
new HistoryStore(nasDbPath, "iscritti", upg, shared: true);
Eq(upgraded.List().Count, 2, "importazione non ripetuta");

// controllo continuo: due "computer" controllano lo stesso database (copia di un .mdb vero, se indicato)
if (args.Length >= 1)
{
    var nasDb = Path.Combine(nas, "archivio.mdb");
    File.Copy(args[0], nasDb, true);
    var t0 = new DateTime(2026, 12, 1, 10, 0, 0);
    var pcA = new DbWatcher(); var pcB = new DbWatcher();
    Check(pcA.Check(nasDb, 6, true, t0, nas).StartsWith("modifica rilevata"), "controllo: modifica rilevata");
    var first = pcA.Check(nasDb, 6, true, t0.AddSeconds(50), nas);
    Check(first.Contains("2 tabelle fotografate"), "controllo: database fermo, fotografato (" + first + ")");
    Check(pcB.Check(nasDb, 6, true, t0.AddSeconds(60), nas).StartsWith("nessuna modifica"), "secondo computer: già fotografato");
    File.SetLastWriteTimeUtc(nasDb, DateTime.UtcNow.AddMinutes(1));
    Check(pcB.Check(nasDb, 6, true, t0.AddSeconds(120), nas).StartsWith("modifica rilevata"), "secondo computer: modifica rilevata");
    var again = pcB.Check(nasDb, 6, true, t0.AddSeconds(180), nas);
    Check(again == "nessuna tabella cambiata", "file toccato ma dati uguali: nessuna fotografia nuova (" + again + ")");
    var cfg = new HistoryStore(nasDb, "", nas, shared: true).ReadConfig();
    Check(cfg.Instances.ContainsKey(HistoryStore.Me) && cfg.Stamp.SameAs(DbStamp.Of(nasDb)), "configurazione comune: computer e stato del database");
}

var hlPdfSpec = new ExtractionSpec { Columns = new() { "id", "cognome", "corso" }, Highlight = ho };

// --- PDF ---------------------------------------------------------------------
var outDir = args.Length >= 3 ? args[2] : Path.Combine(Path.GetTempPath(), "AccessPdfTestOutput");
Directory.CreateDirectory(outDir);
var logo = Path.Combine(outDir, "logo.png");
File.WriteAllBytes(logo, MakePng(240, 80));

var p1 = new ExtractionSpec { Columns = new() { "cognome", "nome", "corso" }, GroupBy = "sede", Sort = new() { new("cognome") } };
var (c1, pg1) = PdfExport.Export(ds, p1, Path.Combine(outDir, "base.pdf"));
Check(c1 == 5 && pg1 == 1, $"PDF base: {c1} record, {pg1} pagine");

var p2 = new ExtractionSpec { Columns = new() { "cognome", "sede" } };
p2.Pdf.OpenPassword = "Pw-123";
p2.Pdf.AllowPrint = false;
p2.Pdf.AllowCopy = true;
p2.Pdf.StripMarkers = true;
p2.Pdf.CaseMode = K.CaseUpper;
PdfExport.Export(ds, p2, Path.Combine(outDir, "riservato.pdf"));

var p3 = new ExtractionSpec { Columns = new() { "cognome", "nome", "sede" }, ValueFilters = new() { ["sede"] = new() { "CENTRO", "MARE" } } };
p3.Pdf.LogoPath = logo;
p3.Pdf.HeaderText = "Organizzazione di esempio\nUfficio iscrizioni";
p3.Pdf.HeaderField = "sede";
p3.Pdf.ShowOrigin = false;
p3.Pdf.CaseMode = K.CaseTitle;
p3.Pdf.StripMarkers = true;
PdfExport.Export(ds, p3, Path.Combine(outDir, "intestazione.pdf"));

var (hlCount, _) = PdfExport.Export(v2, hlPdfSpec, Path.Combine(outDir, "novita.pdf"), null, hl);
Eq(hlCount, 3, "PDF con novità");
hlPdfSpec.Highlight.OnlyHighlighted = true;
var (onlyCount, _) = PdfExport.Export(v2, hlPdfSpec, Path.Combine(outDir, "solo_novita.pdf"), null, hl);
Eq(onlyCount, 2, "PDF con le sole righe evidenziate");
// --- testi, nomi delle colonne e colori personalizzati -----------------------------------
var po = new PdfOptions();
Eq(PdfTexts.Get(po, "pagina", ("pagina", 2), ("pagine", 5)), "Pagina 2 di 5", "testo predefinito con segnaposto");
po.Texts["pagina"] = "Pag. {pagina}/{pagine} {ignoto}";
Eq(PdfTexts.Get(po, "pagina", ("pagina", 2), ("pagine", 5)), "Pag. 2/5 {ignoto}", "testo personalizzato");
po.Colors["nuove"] = "#112233"; po.Colors["caselle"] = "rosso";
Eq(PdfTexts.Color(po, "nuove"), ((byte)0x11, (byte)0x22, (byte)0x33), "colore personalizzato");
Eq(PdfTexts.Color(po, "caselle"), ((byte)0xFF, (byte)0xD2, (byte)0x7A), "colore non valido: predefinito");
po.ColumnTitles["cognome"] = "Cognome del bambino";
Eq(po.ColumnName("cognome"), "Cognome del bambino", "nome di colonna personalizzato");
Eq(po.ColumnName("corso"), "Corso", "nome di colonna predefinito");
var custom = new ExtractionSpec { Columns = new() { "id", "cognome", "corso" }, Highlight = ho, ValueFilters = new() { ["cognome"] = new() { "ROSSI" } } };
custom.Highlight.OnlyHighlighted = false;
custom.Pdf.ColumnTitles["cognome"] = "Bambino";
custom.Pdf.Texts["legenda_nuove"] = "{lettera} = iscritti da poco ({n})";
custom.Pdf.Texts["lettera_nuova"] = "NUOVO";
custom.Pdf.Texts["record_etichetta"] = "Totale bambini:";
custom.Pdf.Colors["nuove"] = "#A0E0FF";
Check(Describe.Filters(custom).Any(l => l.StartsWith("Bambino: ")), "nome personalizzato nel riepilogo filtri");
var cj = ExtractionSpec.FromJson(custom.ToJson());
Check(cj.Pdf.Texts["lettera_nuova"] == "NUOVO" && cj.Pdf.ColumnTitles["cognome"] == "Bambino" && cj.Pdf.Colors["nuove"] == "#A0E0FF", "profilo: testi, nomi e colori");
PdfExport.Export(v2, custom, Path.Combine(outDir, "personalizzato.pdf"), null, hl);
var empty = new ExtractionSpec { Columns = new() { "id", "cognome" }, Highlight = ho, GroupBy = "corso" };
foreach (var t in PdfTexts.All) empty.Pdf.Texts[t.Key] = "";
var (ce, pe) = PdfExport.Export(v2, empty, Path.Combine(outDir, "testi_vuoti.pdf"), null, hl);
Check(ce == 3 && pe == 1, "tutti i testi vuoti: PDF creato senza quegli elementi");

var (c4, _) = PdfExport.Export(ds, new ExtractionSpec { Columns = new() { "cognome" }, Search = "nessuno-corrisponde" }, Path.Combine(outDir, "vuoto.pdf"));
Eq(c4, 0, "PDF senza risultati");

// --- database Access esterno (facoltativo): confronto campo per campo con un'esportazione di riferimento ---------
// RIF.tsv: una riga per record, campi separati da tabulazione nell'ordine delle colonne, <NULL> per i valori nulli,
// date come aaaa-mm-gg hh:mm:ss, numeri con il punto decimale, a capo come \n (vedi samples/make-samples.ps1 per creare un database).
if (args.Length >= 2)
{
    var tables = Dataset.ListTables(args[0]);
    var table = args.Length >= 4 ? args[3] : tables.OrderByDescending(t => Dataset.Load(args[0], t).Rows.Count).First();
    var real = Dataset.Load(args[0], table);
    var reference = File.ReadAllLines(args[1], Encoding.UTF8).Select(l => l.Split('\t')).ToList();
    Eq(real.Rows.Count, reference.Count, "numero di righe del database");
    var key = real.AutoNumberColumns.FirstOrDefault() ?? real.Columns[0];
    var byId = real.Rows.ToDictionary(r => r[real.ColIndex(key)]);
    int diffs = 0;
    foreach (var refRow in reference)
    {
        if (!byId.TryGetValue(refRow[real.ColIndex(key)], out var row)) { diffs++; continue; }
        for (int j = 0; j < refRow.Length && j < row.Length; j++)
        {
            string exp = refRow[j] == "<NULL>" ? "" : refRow[j].Replace("\\n", "\n"), got = row[j];
            bool ok = got == exp
                || (exp is "True" or "False" && got == (exp == "True" ? "Sì" : "No"))
                || (double.TryParse(exp, NumberStyles.Float, CultureInfo.InvariantCulture, out var de) && double.TryParse(got, NumberStyles.Float, CultureInfo.InvariantCulture, out var dg) && Math.Abs(de - dg) < 1e-5)
                || (DateTime.TryParseExact(exp, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) && got == Txt.ToText(dt))
                || (real.HyperlinkColumns.Contains(real.Columns[j]) && got == Txt.CleanHyperlink(exp));
            if (!ok && diffs++ < 10) Console.WriteLine($"  {key} {refRow[real.ColIndex(key)]} «{real.Columns[j]}»: atteso «{Short(exp)}», letto «{Short(got)}»");
        }
    }
    Eq(diffs, 0, "differenze rispetto al riferimento");
    var big = new ExtractionSpec { Columns = real.Columns.Take(8).ToList(), GroupBy = real.Columns[1], Sort = new() { new(real.Columns[2]) } };
    big.Pdf.PageBreakGroups = true;
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var (cb, pb) = PdfExport.Export(real, big, Path.Combine(outDir, "grande.pdf"));
    Console.WriteLine($"PDF grande: {cb} record, {pb} pagine in {sw.ElapsedMilliseconds} ms");
}

// --- traduzioni: ogni testo del codice ha la sua traduzione inglese ---------------------------
if (repo != null)
{
    var lit = @"""((?:[^""\\]|\\.)*)""";
    var keys = new HashSet<string>();
    foreach (var srcFile in Directory.GetFiles(Path.Combine(repo, "src"), "*.cs", SearchOption.AllDirectories))
    {
        if (srcFile.EndsWith("Strings.cs") || srcFile.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
        var src = File.ReadAllText(srcFile);
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(src, @"Loc\.(?:T|F)\(\s*" + lit)) keys.Add(m.Groups[1].Value);
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(src, @"Loc\.N\([^,]+,\s*" + lit + @"\s*,\s*" + lit)) { keys.Add(m.Groups[1].Value); keys.Add(m.Groups[2].Value); }
    }
    var translated = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(repo, "src", "AccessPdfExtractor.Core", "Strings.cs")), @"\[" + lit + @"\]\s*=")
        .Select(m => m.Groups[1].Value).ToHashSet();
    var missing = keys.Where(k => !translated.Contains(k)).ToList();
    Check(keys.Count > 300 && missing.Count == 0, $"traduzioni complete ({keys.Count} testi; mancano: {string.Join(" | ", missing.Take(5))})");
    Loc.Set("en");
    Eq(Loc.T("Genera PDF…"), "Create PDF…", "testo in inglese");
    Eq(Loc.F("{0} record su {1} corrispondono ai filtri", 3, 10), "3 of 10 records match the filters", "testo inglese con segnaposto");
    Eq(PdfTexts.Get(new PdfOptions(), "pagina", ("pagina", 1), ("pagine", 2)), "Page 1 of 2", "testi del PDF in inglese");
    Loc.Set("it");
    Eq(PdfTexts.Get(new PdfOptions(), "pagina", ("pagina", 1), ("pagine", 2)), "Pagina 1 di 2", "testi del PDF in italiano");

    // --- manuale: sezioni richiamate dal programma, immagini, PDF con indice ------------------------
    var anchors = new[] { "problemi", "problemi-database", "problemi-logo", "problemi-pdf-aperto", "problemi-font", "problemi-profilo", "problemi-storico-occupato" };
    foreach (var lang in new[] { "it", "en" })
    {
        var blocks = ManualDoc.Parse(File.ReadAllText(Path.Combine(repo, "docs", "manual", lang + ".md")));
        var ids = blocks.Where(b => b.Kind == BlockKind.Heading).Select(b => b.Id).ToHashSet();
        Check(anchors.All(ids.Contains), $"manuale {lang}: sezioni di risoluzione dei problemi presenti");
        var links = blocks.Where(b => b.Kind == BlockKind.Link).Select(b => b.Target)
            .Concat(blocks.SelectMany(b => System.Text.RegularExpressions.Regex.Matches(b.Text + " " + string.Join(" ", b.Items), @"\]\(#([\w-]+)\)").Select(m => m.Groups[1].Value)));
        var broken = links.Where(l => !ids.Contains(l)).ToList();
        Check(broken.Count == 0, $"manuale {lang}: collegamenti interni validi ({string.Join(", ", broken)})");
        var imgs = blocks.Where(b => b.Kind == BlockKind.Image).Select(b => b.Target).ToList();
        var noImg = imgs.Where(i => !File.Exists(Path.Combine(repo, "docs", "images", lang, i))).ToList();
        Check(imgs.Count >= 10 && noImg.Count == 0, $"manuale {lang}: {imgs.Count} immagini presenti ({string.Join(", ", noImg)})");
        Loc.Set(lang);
        var pdf = ManualPdf.Build(blocks, n => File.Exists(Path.Combine(repo, "docs", "images", lang, n)) ? File.ReadAllBytes(Path.Combine(repo, "docs", "images", lang, n)) : null, lang);
        Check(pdf.Length > 100_000 && Encoding.ASCII.GetString(pdf, 0, 5) == "%PDF-", $"manuale {lang}: PDF creato");
        Loc.Set("it");
    }
    var inl = ManualDoc.Inlines(@"**grassetto** e *corsivo* con \*asterisco e `codice`");
    Check(inl.Any(r => r.Kind == ManualDoc.Run.Bold && r.Text == "grassetto") && inl.Any(r => r.Kind == ManualDoc.Run.Italic && r.Text == "corsivo")
          && inl.Any(r => r.Kind == ManualDoc.Run.Code) && inl.Any(r => r.Text.Contains("*asterisco")), "testo in linea del manuale");

    // --- database di esempio pubblicati ------------------------------------------------------------
    foreach (var (file, table, branch) in new[] { ("esempio_iscrizioni.mdb", "iscritti", "sede"), ("sample_members.mdb", "members", "branch") })
    {
        var sample = Dataset.Load(Path.Combine(repo, "samples", file), table);
        Check(sample.Rows.Count == 240 && sample.AutoNumberColumns.Contains("id") && sample.HyperlinkColumns.Count == 1, $"esempio {file}: 240 righe, contatore e collegamento");
        var simF = new Filterer(sample, similar: true);
        Check(simF.AllValues(branch).Count < new Filterer(sample).AllValues(branch).Count, $"esempio {file}: valori simili uniti");
        Check(Equivalence.Suggest(simF.DistinctLabels(branch)).Count >= 1, $"esempio {file}: proposte di equivalenza");
    }
}
Check(Equivalence.LooksSimilar("FRIST AVENUE", "1ST AVENUE"), "inglese: «Frist» ~ «1st» (lettere scambiate)");
Eq(Equivalence.FuzzyKey("SAINT MARK"), Equivalence.FuzzyKey("ST. MARK"), "inglese: Saint = St.");
Eq(Equivalence.FuzzyKey("FIRST AVENUE"), Equivalence.FuzzyKey("1ST AVENUE"), "inglese: First = 1st");

// --- blocco abbandonato da un computer spento: liberato da solo ---------------------------------
{
    var lockDir = Path.Combine(histRoot, "lock-test");
    Directory.CreateDirectory(lockDir);
    var lockFile = Path.Combine(lockDir, "lock");
    File.WriteAllText(lockFile, "PC-SPENTO utente 1234 2026-01-01T00:00:00Z");   // nessuno lo aggiorna più
    var oldStale = FileLock.Stale;
    FileLock.Stale = TimeSpan.FromSeconds(1);
    var sw = System.Diagnostics.Stopwatch.StartNew();
    using (FileLock.Acquire(lockFile, TimeSpan.FromSeconds(20))) Check(File.Exists(lockFile), "blocco abbandonato tolto e ripreso");
    Check(sw.Elapsed < TimeSpan.FromSeconds(10) && !File.Exists(lockFile), $"blocco liberato in {sw.Elapsed.TotalSeconds:0.0} s e cancellato alla chiusura");
    FileLock.Stale = oldStale;
}

Console.WriteLine($"{passed} controlli superati, {failed} falliti. PDF di prova in {outDir}");
return failed == 0 ? 0 : 1;

static string Short(string s) => s.Length > 60 ? s[..60] + "…" : s;

// PNG RGBA minimale (sfumatura con trasparenza) per provare il logo
static byte[] MakePng(int w, int h)
{
    var raw = new MemoryStream();
    for (int y = 0; y < h; y++)
    {
        raw.WriteByte(0);
        for (int x = 0; x < w; x++)
        {
            bool inside = (x - 40) * (x - 40) + (y - 40) * (y - 40) < 34 * 34 || (x > 90 && y > 25 && y < 55);
            raw.Write(new byte[] { 0x00, (byte)(80 + x / 3), 0xA0, (byte)(inside ? 255 : 0) });
        }
    }
    var z = new MemoryStream();
    using (var zs = new ZLibStream(z, CompressionLevel.Optimal, leaveOpen: true)) raw.WriteTo(zs);
    var png = new MemoryStream();
    png.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
    void Chunk(string type, byte[] data)
    {
        var len = BitConverter.GetBytes(data.Length); Array.Reverse(len);
        png.Write(len);
        var td = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        png.Write(td);
        var crc = BitConverter.GetBytes(Crc32(td)); Array.Reverse(crc);
        png.Write(crc);
    }
    var ihdr = new byte[13];
    BitConverter.GetBytes(w).Reverse().ToArray().CopyTo(ihdr, 0);
    BitConverter.GetBytes(h).Reverse().ToArray().CopyTo(ihdr, 4);
    ihdr[8] = 8; ihdr[9] = 6;
    Chunk("IHDR", ihdr);
    Chunk("IDAT", z.ToArray());
    Chunk("IEND", Array.Empty<byte>());
    return png.ToArray();
}

static uint Crc32(byte[] data)
{
    uint c = 0xFFFFFFFF;
    foreach (var b in data)
    {
        c ^= b;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
    }
    return c ^ 0xFFFFFFFF;
}
