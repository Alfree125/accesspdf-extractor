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
    string ProfilesDir()
    {
        if (_settings.Str("profiles_folder") is { Length: > 0 } chosen && Directory.Exists(chosen)) return chosen;   // scelta nelle impostazioni
        return DefaultProfilesDir();
    }

    static string DefaultProfilesDir()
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

    async Task EditSettings()
    {
        var d = new SettingsDialog(_settings.Str("language"), _settings.Str("profiles_folder"), DefaultProfilesDir(), EditPaths);
        if (!await d.ShowDialog<bool>(this)) return;
        _settings["profiles_folder"] = d.ProfilesFolder;
        Settings.Save(_settings);
        RefreshProfileList(_cbProfile.SelectedItem is ProfileItem pi ? pi.Path : null);
        if (d.Language != _settings.Str("language")) ChangeLanguage(d.Language);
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

    /// Salva il profilo con una copia del logo, così funziona anche su un altro computer.
    /// appearance (o nessun database aperto): solo l'aspetto del PDF, da applicare a qualsiasi database.
    async Task SaveProfile(bool appearance = false)
    {
        var spec = CollectSpec();
        appearance |= _ds == null;
        var name = appearance ? Loc.T("aspetto PDF") : spec.Pdf.Title != "" ? spec.Pdf.Title : Loc.T("profilo");
        if (appearance) spec = spec.Appearance();
        var path = await Ui.SaveFile(this, appearance ? Loc.T("Esporta l'aspetto del PDF") : Loc.T("Salva profilo di estrazione"), ProfilesDialogDir(),
            Ui.SafeFilename(name) + ".json", "json", Ui.Type(Loc.T("Profilo di estrazione"), "*.json"));
        if (path == null) return;
        try { File.WriteAllText(path, spec.ToJson(portable: true)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Ui.Error(this, Loc.T("Impossibile salvare il profilo:") + "\n" + e.Message); return; }
        _settings["profiles_dir"] = Path.GetDirectoryName(path);
        RememberHeader(spec);
        RefreshProfileList(path);
        SetStatus(appearance ? Loc.F("Aspetto del PDF esportato: {0} (si apre con «Apri…» su qualsiasi database)", Path.GetFileName(path))
                             : Loc.F("Profilo salvato: {0}", Path.GetFileName(path)));
    }

    async Task LoadProfile()
    {
        var path = await Ui.OpenFile(this, Loc.T("Apri profilo di estrazione"), ProfilesDialogDir(), Ui.Type(Loc.T("Profilo di estrazione"), "*.json"));
        if (path == null) return;
        _settings["profiles_dir"] = Path.GetDirectoryName(path);
        await LoadProfileFile(path);
    }

    async Task LoadProfileFile(string path)
    {
        ExtractionSpec spec;
        try { spec = ExtractionSpec.FromJson(File.ReadAllText(path)); }
        catch (Exception e) { await Ui.Error(this, Loc.T("Profilo non valido:") + $"\n{path}\n\n{e.Message}", "problemi-profilo"); return; }
        if (spec.AppearanceOnly || _ds == null)
        {
            // solo l'aspetto del PDF subito; un profilo completo senza database aperto si applica al database che verrà aperto
            var warns = _ds != null ? spec.ValidateAgainst(_ds) : new List<string>();
            if (spec.AppearanceOnly)
            {
                spec.Pdf.Title = _txtTitle.Text ?? "";                  // il titolo descrive i dati, non l'aspetto
                if (_pendingSpec != null) _pendingSpec.Pdf = spec.Pdf;  // profilo in attesa del database: vale l'aspetto scelto dopo
            }
            else _pendingSpec = spec;
            ApplyAppearance(spec.Pdf);
            RefreshProfileList(path);
            SetStatus(spec.AppearanceOnly ? Loc.F("Aspetto del PDF applicato: {0}", Path.GetFileName(path))
                                          : Loc.F("Profilo «{0}» pronto: verrà applicato al database che apri.", Path.GetFileName(path)));
            if (warns.Count > 0) await Ui.Warn(this, string.Join("\n", warns));
            return;
        }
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
