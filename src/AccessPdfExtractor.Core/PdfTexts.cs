// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Testi, nomi delle colonne e colori stampati nel PDF: tutti modificabili (valori predefiniti qui sotto).
using System.Globalization;
using System.Text.RegularExpressions;

namespace AccessPdfExtractor;

public static class PdfTexts
{
    /// Chiave, testo predefinito (italiano, inglese), descrizione e segnaposto. Testo vuoto = elemento non stampato.
    public static readonly (string Key, string It, string En, string Description)[] All =
    {
        ("titolo_pagina", "{titolo}", "{titolo}", "Titolo in alto su ogni pagina — {titolo}"),
        ("generato", "Generato il {data} alle {ora}", "Generated on {data} at {ora}", "In alto a destra su ogni pagina — {data} {ora}"),
        ("record_etichetta", "Record estratti:", "Records extracted:", "Riepilogo: etichetta del numero di record"),
        ("record_valore", "{n} su {totale}", "{n} of {totale}", "Riepilogo: numero di record, con l'origine stampata — {n} {totale}"),
        ("record_valore_senza_origine", "{n}", "{n}", "Riepilogo: numero di record, senza l'origine — {n}"),
        ("origine_etichetta", "Origine:", "Source:", "Riepilogo: etichetta dell'origine"),
        ("origine_valore", "{file} – tabella «{tabella}»", "{file} – table «{tabella}»", "Riepilogo: origine dei dati — {file} {tabella}"),
        ("filtri_etichetta", "Filtri:", "Filters:", "Riepilogo: etichetta dei filtri"),
        ("filtri_nessuno", "nessuno (tutti i record)", "none (all records)", "Riepilogo: quando non ci sono filtri"),
        ("ordinamento_etichetta", "Ordinamento:", "Sort order:", "Riepilogo: etichetta dell'ordinamento"),
        ("decrescente", "(decrescente)", "(descending)", "Riepilogo: accanto a un ordinamento decrescente"),
        ("novita_etichetta", "Novità:", "Changes:", "Riepilogo: etichetta delle informazioni sulle novità"),
        ("legenda_titolo", "Evidenziate dal {dal}:", "Highlighted since {dal}:", "Legenda: titolo — {dal}"),
        ("legenda_nuove", "{lettera}  nuove ({n})", "{lettera}  new ({n})", "Legenda: righe nuove — {lettera} {n}"),
        ("legenda_modificate", "{lettera}  modificate ({n})", "{lettera}  changed ({n})", "Legenda: righe modificate — {lettera} {n}"),
        ("legenda_caselle", "caselle modificate", "changed cells", "Legenda: caselle modificate"),
        ("legenda_manuali", "{lettera}  evidenziate a mano ({n})", "{lettera}  highlighted by hand ({n})", "Legenda: righe evidenziate a mano — {lettera} {n}"),
        ("lettera_nuova", "N", "N", "Lettera accanto al numero di una riga nuova"),
        ("lettera_modificata", "M", "C", "Lettera accanto al numero di una riga modificata"),
        ("lettera_manuale", "E", "H", "Lettera accanto al numero di una riga evidenziata a mano"),
        ("colonna_numero", "N.", "No.", "Intestazione della colonna con il numero di riga"),
        ("gruppo", "{campo}: {valore}", "{campo}: {valore}", "Titolo di ogni gruppo — {campo} {valore}"),
        ("gruppo_conteggio", "({n} record)", "({n} records)", "Accanto al titolo del gruppo — {n}"),
        ("intestazione_campo", "{campo}:", "{campo}:", "Etichetta del valore preso dai dati in intestazione — {campo}"),
        ("nessun_record", "Nessun record corrisponde ai filtri impostati.", "No records match the filters.", "Quando non ci sono record"),
        ("piede_origine", "{programma} – documento protetto: modifica non consentita", "{programma} – protected document: editing not allowed", "Piè di pagina con l'origine stampata — {programma}"),
        ("piede", "Documento protetto: modifica non consentita", "Protected document: editing not allowed", "Piè di pagina senza l'origine"),
        ("pagina", "Pagina {pagina} di {pagine}", "Page {pagina} of {pagine}", "Numero di pagina — {pagina} {pagine}"),
    };

    public static readonly (string Key, string Default, string Description)[] Colors =
    {
        ("titoli", "#1F3B5C", "Titoli, intestazione e linee"),
        ("intestazione_tabella", "#DCE6F1", "Sfondo dell'intestazione della tabella"),
        ("righe_alterne", "#F5F7FA", "Sfondo delle righe alterne"),
        ("nuove", "#D9F2DC", "Righe nuove"),
        ("modificate", "#FFF2C2", "Righe modificate"),
        ("caselle", "#FFD27A", "Caselle modificate"),
        ("manuali", "#E6DCFA", "Righe evidenziate a mano"),
    };

    static readonly Regex Placeholder = new(@"\{(\w+)\}");

    public static string Default(string key) { var t = All.First(x => x.Key == key); return Loc.En ? t.En : t.It; }

    /// Testo scelto (o predefinito) con i segnaposto sostituiti.
    public static string Get(PdfOptions o, string key, params (string Name, object Value)[] values)
    {
        var t = o.Texts != null && o.Texts.TryGetValue(key, out var custom) ? custom : Default(key);
        return Placeholder.Replace(t, m =>
        {
            foreach (var (n, v) in values)
                if (n == m.Groups[1].Value) return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
            return m.Value;
        });
    }

    /// Colore scelto (o predefinito) come (R, G, B).
    public static (byte R, byte G, byte B) Color(PdfOptions o, string key)
    {
        var hex = o.Colors != null && o.Colors.TryGetValue(key, out var c) && Regex.IsMatch(c, "^#[0-9A-Fa-f]{6}$")
            ? c : Colors.First(x => x.Key == key).Default;
        int v = int.Parse(hex[1..], NumberStyles.HexNumber);
        return ((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }
}
