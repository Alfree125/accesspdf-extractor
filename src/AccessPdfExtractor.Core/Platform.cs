// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Ciò che cambia tra Windows e Linux: font del PDF, cifratura dei dati locali, avvio automatico, apertura dei file.
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using PdfSharp.Fonts;

namespace AccessPdfExtractor;

public static class Platform
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    /// Apre un file o una cartella con il programma predefinito del sistema.
    public static void Open(string path)
    {
        if (OperatingSystem.IsWindows()) { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); return; }
        var psi = new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open") { UseShellExecute = false };
        psi.ArgumentList.Add(path);
        Process.Start(psi);
    }

    // ------------------------------------------------------------------ cifratura dei dati salvati solo su questo PC
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AccessPdfExtractor-History-v1");

    static string KeyFile => Path.Combine(Settings.DataDir, "local.key");

    /// Windows: DPAPI (legato all'account Windows). Linux: AES-GCM con una chiave casuale nel profilo, leggibile solo dall'utente.
    public static byte[] Protect(byte[] plain)
    {
        if (OperatingSystem.IsWindows()) return ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
        var key = LocalKey();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, tag, Entropy);
        return nonce.Concat(tag).Concat(cipher).ToArray();
    }

    public static byte[] Unprotect(byte[] data)
    {
        if (OperatingSystem.IsWindows()) return ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);
        if (data.Length < 28) throw new CryptographicException("Dati cifrati non validi.");
        var key = LocalKey();
        var plain = new byte[data.Length - 28];
        using (var aes = new AesGcm(key, 16)) aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain, Entropy);
        return plain;
    }

    static byte[] LocalKey()
    {
        if (File.Exists(KeyFile)) return File.ReadAllBytes(KeyFile);
        Directory.CreateDirectory(Path.GetDirectoryName(KeyFile)!);
        var key = RandomNumberGenerator.GetBytes(32);
        using (var fs = new FileStream(KeyFile, FileMode.CreateNew, FileAccess.Write, FileShare.None)) fs.Write(key);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(KeyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return key;
    }

    /// Nasconde una cartella (su Linux basta il punto iniziale del nome).
    public static void Hide(string dir)
    {
        if (!OperatingSystem.IsWindows()) return;
        var di = new DirectoryInfo(dir);
        di.Attributes |= FileAttributes.Hidden;
    }

    // ------------------------------------------------------------------ avvio automatico del servizio all'accesso
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValue = "AccessPdfExtractor-Service";
    static string DesktopEntry => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "autostart", "accesspdf-extractor-service.desktop");

    public static bool Autostart
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
                return k?.GetValue(RunValue) is string;
            }
            return File.Exists(DesktopEntry);
        }
        set
        {
            var exe = Environment.ProcessPath!;
            if (OperatingSystem.IsWindows())
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
                if (value) k.SetValue(RunValue, $"\"{exe}\" --service");
                else k.DeleteValue(RunValue, throwOnMissingValue: false);
                return;
            }
            if (!value) { File.Delete(DesktopEntry); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(DesktopEntry)!);
            File.WriteAllText(DesktopEntry,
                "[Desktop Entry]\nType=Application\nName=AccessPDF Extractor (service)\n" +
                $"Exec=\"{exe}\" --service\nX-GNOME-Autostart-enabled=true\nNoDisplay=true\n");
        }
    }
}

/// Font del PDF: su Windows quelli di sistema (Arial, Courier New); su Linux Liberation o DejaVu, cercati nelle cartelle dei font.
public static class PdfFonts
{
    public const string Sans = "Arial";
    public const string Mono = "Courier New";
    static readonly object Lock = new();
    static bool _ready;

    public static void Ensure()
    {
        lock (Lock)
        {
            if (_ready) return;
            if (OperatingSystem.IsWindows()) GlobalFontSettings.UseWindowsFontsUnderWindows = true;
            else GlobalFontSettings.FontResolver = new UnixFontResolver();
            _ready = true;
        }
    }

    sealed class UnixFontResolver : IFontResolver
    {
        // per ogni famiglia e stile, i file da cercare in ordine di preferenza
        static readonly Dictionary<string, string[]> Candidates = new()
        {
            ["sans"] = new[] { "LiberationSans-Regular.ttf", "Arimo-Regular.ttf", "DejaVuSans.ttf", "NotoSans-Regular.ttf", "FreeSans.ttf" },
            ["sans|b"] = new[] { "LiberationSans-Bold.ttf", "Arimo-Bold.ttf", "DejaVuSans-Bold.ttf", "NotoSans-Bold.ttf", "FreeSansBold.ttf" },
            ["sans|i"] = new[] { "LiberationSans-Italic.ttf", "Arimo-Italic.ttf", "DejaVuSans-Oblique.ttf", "NotoSans-Italic.ttf", "FreeSansOblique.ttf" },
            ["sans|bi"] = new[] { "LiberationSans-BoldItalic.ttf", "Arimo-BoldItalic.ttf", "DejaVuSans-BoldOblique.ttf", "NotoSans-BoldItalic.ttf", "FreeSansBoldOblique.ttf" },
            ["mono"] = new[] { "LiberationMono-Regular.ttf", "Cousine-Regular.ttf", "DejaVuSansMono.ttf", "NotoSansMono-Regular.ttf", "FreeMono.ttf" },
            ["mono|b"] = new[] { "LiberationMono-Bold.ttf", "Cousine-Bold.ttf", "DejaVuSansMono-Bold.ttf", "NotoSansMono-Bold.ttf", "FreeMonoBold.ttf" },
        };

        readonly Dictionary<string, string> _files = Scan();

        static Dictionary<string, string> Scan()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var dirs = new[] { "/usr/share/fonts", "/usr/local/share/fonts", Path.Combine(home, ".fonts"), Path.Combine(home, ".local/share/fonts"), "/Library/Fonts", "/System/Library/Fonts" };
            var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in dirs.Where(Directory.Exists))
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(d, "*.ttf", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                        found.TryAdd(Path.GetFileName(f), f);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* cartella non leggibile */ }
            }
            return found;
        }

        string Find(string key) => Candidates.TryGetValue(key, out var names) ? names.Select(n => _files.GetValueOrDefault(n)).FirstOrDefault(p => p != null) : null;

        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
        {
            var fam = familyName.Contains("courier", StringComparison.OrdinalIgnoreCase) || familyName.Contains("mono", StringComparison.OrdinalIgnoreCase) ? "mono" : "sans";
            var style = (isBold ? "b" : "") + (isItalic ? "i" : "");
            var exact = style == "" ? fam : $"{fam}|{style}";
            if (Find(exact) is string p) return new FontResolverInfo(p);
            if (Find(fam) is string regular) return new FontResolverInfo(regular, isBold, isItalic);   // stile simulato
            throw new InvalidOperationException(Loc.T("Nessun font adatto al PDF: installa il pacchetto «fonts-liberation» (o «fonts-dejavu») e riprova."));
        }

        public byte[] GetFont(string faceName) => File.ReadAllBytes(faceName);
    }
}
