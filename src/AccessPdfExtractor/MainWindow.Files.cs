// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Percorsi fissi di database e profili, salvataggio e apertura dei profili.
namespace AccessPdfExtractor;

public sealed partial class MainWindow
{
    internal sealed record ProfileItem(string Name, string Path)
    {
        public override string ToString() => Name;
    }

    List<string> FixedDbPaths() =>
        Settings.SharedPaths("database").Concat(_settings.List("db_paths")).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    void RefreshDbList()
    {
        var items = FixedDbPaths();
        if (_dbPath != "" && !items.Contains(_dbPath, StringComparer.OrdinalIgnoreCase)) items.Insert(0, _dbPath);
        var was = _loading;
        _loading = true;
        _cbDb.ItemsSource = items;
        _cbDb.SelectedItem = items.FirstOrDefault(i => string.Equals(i, _dbPath, StringComparison.OrdinalIgnoreCase));
        _loading = was;
    }

    /// Cartella predefinita dei profili: "Profiles" accanto al programma se esiste (uso portatile),
    /// altrimenti Documenti/AccessPDF Extractor/Profiles (il programma installato non può scrivere nella sua cartella).
    static string ProfilesDir()
    {
        foreach (var name in new[] { "Profiles", "Profili" })
        {
            var portable = Path.Combine(Settings.AppDir, name);
            if (Directory.Exists(portable)) return portable;
        }
        var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), K.AppName, "Profiles");
        try { Directory.CreateDirectory(d); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); }
        return d;
    }

    string ProfilesDialogDir() => _settings.Str("profiles_dir") is { Length: > 0 } d && Directory.Exists(d) ? d : ProfilesDir();

    /// Profili nel menu a tendina: cartella dei profili, percorsi fissi dell'utente e quelli condivisi.
    void RefreshProfileList(string select = null)
    {
        var files = new List<string>();
        var sources = new[] { ProfilesDir() }.Concat(Settings.SharedPaths("profiles")).Concat(_settings.List("profile_paths"));
        foreach (var src in sources.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (Directory.Exists(src)) files.AddRange(Directory.GetFiles(src, "*.json"));
                else if (File.Exists(src)) files.Add(src);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* cartella di rete non raggiungibile */ }
        }
        files = files.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var dup = files.GroupBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = files.Select(f =>
        {
            var name = Path.GetFileNameWithoutExtension(f);
            return new ProfileItem(dup.Contains(name) ? $"{name}  ({Path.GetFileName(Path.GetDirectoryName(f))})" : name, f);
        }).OrderBy(i => Txt.SortKey.Of(i.Name)).ToList();
        var all = new List<ProfileItem> { new(items.Count == 0 ? Loc.T("(nessun profilo salvato)") : Loc.T("(scegli un profilo…)"), "") };
        all.AddRange(items);
        var was = _loading;
        _loading = true;
        _cbProfile.ItemsSource = all;
        _cbProfile.SelectedItem = all.FirstOrDefault(i => select != null && string.Equals(i.Path, select, StringComparison.OrdinalIgnoreCase)) ?? all[0];
        _loading = was;
    }

    async Task EditPaths()
    {
        var d = new PathsDialog(_settings.List("db_paths"), _settings.List("profile_paths"), _dbPath, Settings.SharedFile,
            Settings.SharedPaths("database").Count + Settings.SharedPaths("profiles").Count);
        if (!await d.ShowDialog<bool>(this)) return;
        _settings.SetList("db_paths", d.Databases);
        _settings.SetList("profile_paths", d.Profiles);
        Settings.Save(_settings);
        RefreshDbList();
        RefreshProfileList(_cbProfile.SelectedItem is ProfileItem pi ? pi.Path : null);
    }

    async Task SaveProfile()
    {
        if (_ds == null) return;
        var spec = CollectSpec();
        var path = await Ui.SaveFile(this, Loc.T("Salva profilo di estrazione"), ProfilesDialogDir(),
            Ui.SafeFilename(spec.Pdf.Title != "" ? spec.Pdf.Title : Loc.T("profilo")) + ".json", "json", Ui.Type(Loc.T("Profilo di estrazione"), "*.json"));
        if (path == null) return;
        try { File.WriteAllText(path, spec.ToJson()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Ui.Error(this, Loc.T("Impossibile salvare il profilo:") + "\n" + e.Message); return; }
        _settings["profiles_dir"] = Path.GetDirectoryName(path);
        RememberHeader(spec);
        RefreshProfileList(path);
        SetStatus(Loc.F("Profilo salvato: {0}", Path.GetFileName(path)));
    }

    async Task LoadProfile()
    {
        if (_ds == null) { await Ui.Message(this, Loc.T("Apri prima un database.")); return; }
        var path = await Ui.OpenFile(this, Loc.T("Apri profilo di estrazione"), ProfilesDialogDir(), Ui.Type(Loc.T("Profilo di estrazione"), "*.json"));
        if (path == null) return;
        _settings["profiles_dir"] = Path.GetDirectoryName(path);
        await LoadProfileFile(path);
    }

    async Task LoadProfileFile(string path)
    {
        if (_ds == null) { await Ui.Message(this, Loc.T("Apri prima un database.")); RefreshProfileList(); return; }
        ExtractionSpec spec;
        try { spec = ExtractionSpec.FromJson(File.ReadAllText(path)); }
        catch (Exception e) { await Ui.Error(this, Loc.T("Profilo non valido:") + $"\n{path}\n\n{e.Message}", "problemi-profilo"); return; }
        if (spec.Table != "" && spec.Table != _ds.Table && _cbTable.ItemsSource is List<string> tables && tables.Contains(spec.Table))
            await LoadTable(spec.Table, spec);
        else
        {
            var warns = spec.ValidateAgainst(_ds);
            ApplySpec(spec);
            if (warns.Count > 0) await Ui.Warn(this, string.Join("\n", warns));
        }
        RefreshProfileList(path);
        SetStatus(Loc.F("Profilo caricato: {0}", Path.GetFileName(path)));
    }
}
