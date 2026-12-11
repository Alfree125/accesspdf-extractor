// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Traduzioni: i testi nel codice sono in italiano; Loc.T li restituisce in inglese quando serve.
// Translations: source strings are Italian; Loc.T returns the English text when English is active.
using System.Globalization;

namespace AccessPdfExtractor;

public static class Loc
{
    /// "it" oppure "en".
    public static string Lang { get; private set; } = "it";
    public static bool En => Lang == "en";

    /// Lingua scelta ("it", "en"), oppure "" per seguire quella del sistema (italiano se il sistema è in italiano, altrimenti inglese).
    public static void Set(string choice)
    {
        Lang = choice switch
        {
            "it" => "it",
            "en" => "en",
            _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "it" ? "it" : "en",
        };
    }

    /// Testo tradotto. L'argomento deve essere una sola stringa letterale (i test controllano che esista la traduzione).
    public static string T(string it) => En && Strings.En.TryGetValue(it, out var e) ? e : it;

    /// Testo tradotto con segnaposto {0}, {1}…
    public static string F(string it, params object[] args) => string.Format(CultureInfo.InvariantCulture, T(it), args);

    /// Singolare o plurale.
    public static string N(int n, string one, string many) => F(n == 1 ? one : many, n);
}
