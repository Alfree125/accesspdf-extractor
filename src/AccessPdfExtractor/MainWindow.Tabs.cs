// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Le sei schede della finestra principale.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AccessPdfExtractor;

public sealed partial class MainWindow
{
    // scheda 1
    ListBox _lbFields, _lbValues;
    TextBox _txtValueSearch;
    TextBlock _lblValues, _lblRules;
    CheckBox _chkOnlyPresent, _chkSimilar;
    // scheda 2
    RadioButton _rbAll, _rbWith, _rbWithout, _rbAnd, _rbOr;
    TextBox _txtSearch;
    StackPanel _condPanel;
    readonly List<CondRow> _condRows = new();
    // scheda 3
    ListBox _lbCols;
    List<ColItem> _cols = new();
    readonly List<(ComboBox Field, CheckBox Desc)> _sortRows = new();
    ComboBox _cbGroup;
    CheckBox _chkPageBreak;
    // scheda 4
    TextBox _txtTitle, _txtNotes, _txtLogo, _txtHeader;
    Image _imgLogo;
    ComboBox _cbHeaderField, _cbHeaderValue;
    CheckBox _chkHeaderFiltered, _chkShowOrigin, _chkShowFilters;
    TextBlock _lblTexts;
    Dictionary<string, string> _pdfTexts = new(), _colTitles = new(), _pdfColors = new();
    // scheda 5
    ComboBox _cbOrientation, _cbFontSize, _cbCase;
    CheckBox _chkRowNumbers, _chkStrip, _chkPrint, _chkCopy;
    TextBox _pwd1, _pwd2;

    sealed class FieldItem { public string Name; public int Selected; }
    sealed class ValueItem { public string Key, Text, Tip; public int Count; public bool Checked; }
    sealed class ColItem { public string Name; public bool On; }

    static TabItem Tab(string header, Control content) => new() { Header = header, Content = content, FontSize = 13 };

    // ------------------------------------------------------------------ 1. Categorie
    TabItem TabCategories()
    {
        _lbFields = Ui.Compact(new ListBox
        {
            ItemTemplate = new FuncDataTemplate<FieldItem>((f, _) => f == null ? new TextBlock() : new TextBlock
            {
                Text = f.Selected > 0 ? $"• {f.Name}  ({f.Selected})" : f.Name,
                FontWeight = f.Selected > 0 ? FontWeight.Bold : FontWeight.Normal,
                Foreground = f.Selected > 0 ? Ui.Blue : Ui.Text, TextTrimming = TextTrimming.CharacterEllipsis,
            }),
        });
        _lbFields.SelectionChanged += (_, _) =>
        {
            if (_loading || _ds == null || _lbFields.SelectedItem is not FieldItem f) return;
            _currentField = f.Name;
            _txtValueSearch.Text = "";
            FillValues();
        };
        _lblValues = new TextBlock { FontWeight = FontWeight.Bold, Foreground = Ui.Accent, TextWrapping = TextWrapping.Wrap };
        _txtValueSearch = new TextBox { Width = 200, PlaceholderText = Loc.T("Cerca…") };
        _txtValueSearch.TextChanged += (_, _) => FillValues();
        _chkOnlyPresent = Ui.Check(Loc.T("Solo valori presenti"), true);
        _chkOnlyPresent.IsCheckedChanged += (_, _) => FillValues();
        var byName = new RadioButton { Content = Loc.T("nome"), GroupName = "valsort", IsChecked = true };
        var byCount = new RadioButton { Content = Loc.T("quantità"), GroupName = "valsort" };
        byCount.IsCheckedChanged += (_, _) => { _sortByCount = byCount.On(); FillValues(); };
        _lbValues = Ui.Compact(new ListBox { ItemTemplate = new FuncDataTemplate<ValueItem>(ValueTemplate) });

        var fields = new DockPanel();
        var fh = Ui.Bold(Loc.T("Campi"));
        DockPanel.SetDock(fh, Dock.Top);
        fields.Children.Add(fh);
        fields.Children.Add(new Border { BorderBrush = Ui.Border, BorderThickness = new Thickness(1), Child = _lbFields });

        var values = new DockPanel();
        var vh = Ui.Stack(4, Ui.Bold(Loc.T("Valori")), _lblValues,
            Ui.Row(_txtValueSearch, _chkOnlyPresent),
            Ui.Row(Ui.Btn(Loc.T("Spunta visibili"), SelectVisible), Ui.Btn(Loc.T("Togli spunte"), ClearField), Ui.Label(Loc.T("Ordina:")), byName, byCount));
        DockPanel.SetDock(vh, Dock.Top);
        values.Children.Add(vh);
        values.Children.Add(new Border { BorderBrush = Ui.Border, BorderThickness = new Thickness(1), Child = _lbValues });

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("210,10,*") };
        body.Children.Add(fields);
        Grid.SetColumn(values, 2);
        body.Children.Add(values);

        _chkSimilar = Ui.Check(Loc.T("Unisci automaticamente i valori simili (accenti, doppie, «primo» = «1», «XXV» = «25», San = S.)"));
        _chkSimilar.IsCheckedChanged += (_, _) => { if (!_loading) RegroupValues(); };
        _lblRules = new TextBlock { Foreground = Ui.HintBrush, VerticalAlignment = VerticalAlignment.Center };
        var similar = Ui.Group(Loc.T("Valori simili o con lo stesso significato (sperimentale)"), _chkSimilar,
            Ui.Row(Ui.Btn(Loc.T("Equivalenze e proposte…"), async () => await EditEquivalences()), _lblRules));
        similar.Margin = new Thickness(0, 8, 0, 0);

        var dock = new DockPanel { Margin = new Thickness(8) };
        var hint = Ui.Hint(Loc.T("Scegli un campo a sinistra e spunta i valori da includere. Un campo senza valori spuntati non filtra. Maiuscole/minuscole e asterisco iniziale sono ignorati; i conteggi tengono conto degli altri filtri."));
        hint.Margin = new Thickness(0, 0, 0, 6);
        DockPanel.SetDock(hint, Dock.Top);
        dock.Children.Add(hint);
        var bottom = Ui.Stack(4, similar, Ui.Row(Ui.Btn(Loc.T("Azzera tutti i filtri per categoria"), () => { _valueSel.Clear(); RefreshAll(); })));
        DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(bottom);
        dock.Children.Add(body);
        return Tab(Loc.T("1. Categorie"), dock);
    }

    Control ValueTemplate(ValueItem v, INameScope _)
    {
        if (v == null) return new TextBlock();
        var cb = new CheckBox
        {
            IsChecked = v.Checked, Content = new TextBlock { Text = v.Text, TextTrimming = TextTrimming.CharacterEllipsis },
            Foreground = v.Checked ? Ui.Blue : v.Count == 0 ? Ui.Grey : Ui.Text, Padding = new Thickness(4, 0),
        };
        cb.IsCheckedChanged += (_, _) => OnValueChecked(v, cb.On());
        if (v.Tip != null) ToolTip.SetTip(cb, v.Tip);
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,60") };
        g.Children.Add(cb);
        var n = new TextBlock { Text = v.Count.ToString(), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.HintBrush };
        Grid.SetColumn(n, 1);
        g.Children.Add(n);
        return g;
    }

    // ------------------------------------------------------------------ 2. Condizioni
    TabItem TabConditions()
    {
        _rbAll = new RadioButton { Content = Loc.T("Tutti i record"), GroupName = "marker", IsChecked = true };
        _rbWith = new RadioButton { Content = Loc.T("Solo con *"), GroupName = "marker" };
        _rbWithout = new RadioButton { Content = Loc.T("Solo senza *"), GroupName = "marker" };
        foreach (var r in new[] { _rbAll, _rbWith, _rbWithout }) r.IsCheckedChanged += (_, _) => ScheduleRefresh();
        _txtSearch = new TextBox { PlaceholderText = Loc.T("parole da cercare in tutti i campi") };
        _txtSearch.TextChanged += (_, _) => ScheduleRefresh();
        _rbAnd = new RadioButton { Content = Loc.T("Devono valere tutte (E)"), GroupName = "andor", IsChecked = true };
        _rbOr = new RadioButton { Content = Loc.T("Basta che ne valga una (O)"), GroupName = "andor" };
        _rbAnd.IsCheckedChanged += (_, _) => ScheduleRefresh();
        _condPanel = new StackPanel { Spacing = 4 };
        var content = Ui.Stack(0,
            Ui.Group(Loc.T("Contrassegno asterisco (*) nei valori"), Ui.Row(_rbAll, _rbWith, _rbWithout)),
            Ui.Group(Loc.T("Ricerca libera in tutti i campi"), _txtSearch),
            Ui.Group(Loc.T("Condizioni sui campi"), Ui.Row(_rbAnd, _rbOr), _condPanel,
                Ui.Row(Ui.Btn("+ " + Loc.T("Aggiungi condizione"), () => AddCondition())),
                Ui.Hint(Loc.T("Esempi:  «scadenza» fino a 12/2026  ·  «anno nascita» da 2015  ·  «data fine» è vuoto  ·  «descrizione» contiene ALLERG")),
                Ui.Hint(Loc.T("Con «da» e «fino a» i valori sono letti come anno (2026), mese/anno (09/2026), data (30/11/2026) o anno scolastico (2020/21); i valori non interpretabili (es. «libera», «non scade») sono esclusi."))));
        return Tab(Loc.T("2. Condizioni"), Ui.Scroll(content));
    }

    // ------------------------------------------------------------------ 3. Colonne e ordine
    TabItem TabColumns()
    {
        _lbCols = Ui.Compact(new ListBox
        {
            Height = 330,
            ItemTemplate = new FuncDataTemplate<ColItem>((c, _) =>
            {
                if (c == null) return new TextBlock();
                var cb = new CheckBox { IsChecked = c.On, Content = Txt.PrettyName(c.Name) };
                cb.IsCheckedChanged += (_, _) => { c.On = cb.On(); ScheduleRefresh(); };
                return cb;
            }),
        });
        var btns = Ui.Stack(6,
            Ui.Btn(Loc.T("Sposta su"), () => MoveCol(-1)), Ui.Btn(Loc.T("Sposta giù"), () => MoveCol(1)),
            Ui.Btn(Loc.T("Tutte"), () => SetAllCols(true)), Ui.Btn(Loc.T("Nessuna"), () => SetAllCols(false)));
        foreach (var b in btns.Children.OfType<Button>()) { b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Center; }
        var colGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
        colGrid.Children.Add(new Border { BorderBrush = Ui.Border, BorderThickness = new Thickness(1), Child = _lbCols });
        Grid.SetColumn(btns, 2);
        colGrid.Children.Add(btns);

        var sorts = new StackPanel { Spacing = 4 };
        for (int i = 0; i < 3; i++)
        {
            var cb = Ui.Combo(240);
            var desc = Ui.Check(Loc.T("decrescente"));
            cb.SelectionChanged += (_, _) => ScheduleRefresh();
            desc.IsCheckedChanged += (_, _) => ScheduleRefresh();
            sorts.Children.Add(Ui.Row(new TextBlock { Text = Loc.F("{0}° criterio:", i + 1), Width = 90, VerticalAlignment = VerticalAlignment.Center }, cb, desc));
            _sortRows.Add((cb, desc));
        }
        _cbGroup = Ui.Combo(240);
        _cbGroup.SelectionChanged += (_, _) => ScheduleRefresh();
        _chkPageBreak = Ui.Check(Loc.T("ogni gruppo su una nuova pagina"));
        var content = Ui.Stack(0,
            Ui.Group(Loc.T("Colonne da riportare nel PDF (nell'ordine indicato)"), colGrid),
            Ui.Group(Loc.T("Ordinamento"), sorts),
            Ui.Group(Loc.T("Raggruppamento"), Ui.Row(Ui.Label(Loc.T("Raggruppa per:")), _cbGroup), _chkPageBreak));
        return Tab(Loc.T("3. Colonne e ordine"), Ui.Scroll(content));
    }

    // ------------------------------------------------------------------ 4. Intestazione
    TabItem TabHeader()
    {
        _txtTitle = new TextBox();
        _txtNotes = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 60 };
        _txtLogo = new TextBox { IsReadOnly = true, PlaceholderText = Loc.T("nessun logo") };
        _imgLogo = new Image { Height = 64, MaxWidth = 260, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform };
        _txtHeader = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 60, PlaceholderText = Loc.T("Es.: Nome dell'organizzazione (a capo) Ufficio o reparto") };
        _cbHeaderField = Ui.Combo(260);
        _cbHeaderField.SelectionChanged += (_, _) => { FillHeaderValues(reset: !_loading); ScheduleRefresh(); };
        _cbHeaderValue = new ComboBox { MinWidth = 260, IsEditable = true };
        _chkHeaderFiltered = Ui.Check(Loc.T("Mostra solo i valori dei record già filtrati"), true);
        _chkHeaderFiltered.IsCheckedChanged += (_, _) => { if (!_loading) FillHeaderValues(); };
        _chkShowOrigin = Ui.Check(Loc.T("Mostra le informazioni d'origine (nome del file, tabella, totale dei record, nome del programma)"), true);
        _chkShowFilters = Ui.Check(Loc.T("Riepilogo dei filtri e dell'ordinamento in prima pagina"), true);
        _lblTexts = new TextBlock { Foreground = Ui.HintBrush, VerticalAlignment = VerticalAlignment.Center };

        var content = Ui.Stack(0,
            Ui.Group(Loc.T("Titolo e note"), Ui.Label(Loc.T("Titolo:")), _txtTitle, Ui.Label(Loc.T("Note:")), _txtNotes),
            Ui.Group(Loc.T("Intestazione di pagina (logo e testo)"),
                Ui.Row(Ui.Label(Loc.T("Logo:")), new Border { Width = 360, Child = _txtLogo }),
                Ui.Row(Ui.Btn(Loc.T("Scegli logo…"), async () => await ChooseLogo()), Ui.Btn(Loc.T("Rimuovi logo"), () => SetLogo(""))),
                _imgLogo, Ui.Label(Loc.T("Testo:")), _txtHeader,
                Ui.Hint(Loc.T("Logo (PNG o JPG) e righe di testo compaiono in alto su ogni pagina; la prima riga è in grassetto. Logo e testo vengono ricordati per i PDF successivi e salvati nei profili."))),
            Ui.Group(Loc.T("Valore preso dai dati, in intestazione"),
                Ui.Row(Ui.Label(Loc.T("Colonna:")), _cbHeaderField),
                Ui.Row(Ui.Label(Loc.T("Valore:")), _cbHeaderValue), _chkHeaderFiltered,
                Ui.Hint(Loc.T("Aggiunge in intestazione una riga come «Sede: Centro». Scegli un valore presente nella colonna, oppure «(valori dei record estratti)» per riportare i valori dei record nell'elenco."))),
            Ui.Group(Loc.T("Informazioni stampate"), _chkShowOrigin, _chkShowFilters,
                Ui.Row(Ui.Btn(Loc.T("Personalizza testi, nomi delle colonne e colori…"), async () => await EditTexts()), _lblTexts),
                Ui.Hint(Loc.T("Ogni scritta del PDF si può cambiare o togliere: etichette del riepilogo, legenda e lettere delle righe evidenziate, titoli dei gruppi, piè di pagina, numero di pagina; anche i nomi delle colonne e i colori."))));
        return Tab(Loc.T("4. Intestazione"), Ui.Scroll(content));
    }

    // ------------------------------------------------------------------ 5. Opzioni PDF
    TabItem TabPdf()
    {
        _cbOrientation = Ui.Combo(150);
        Ui.Fill(_cbOrientation, new object[] { Loc.T("automatico"), Loc.T("verticale"), Loc.T("orizzontale") });
        _cbFontSize = Ui.Combo(120);
        Ui.Fill(_cbFontSize, new object[] { Loc.T("automatica"), "6.5", "7", "7.5", "8", "8.5", "9", "10", "11" });
        _cbCase = Ui.Combo(200);
        Ui.Fill(_cbCase, K.CaseModes.Select(m => (object)Loc.T(m.Label)));
        _cbCase.SelectionChanged += (_, _) => ScheduleRefresh();
        _chkRowNumbers = Ui.Check(Loc.T("Numera le righe"), true);
        _chkStrip = Ui.Check(Loc.T("Togli l'asterisco (*) iniziale dai valori"));
        _chkStrip.IsCheckedChanged += (_, _) => ScheduleRefresh();
        _chkPrint = Ui.Check(Loc.T("Consenti la stampa"), true);
        _chkCopy = Ui.Check(Loc.T("Consenti la copia del testo"));
        _pwd1 = new TextBox { PasswordChar = '•', Width = 220 };
        _pwd2 = new TextBox { PasswordChar = '•', Width = 220 };
        var content = Ui.Stack(0,
            Ui.Group(Loc.T("Impaginazione"),
                Ui.Row(Ui.Label(Loc.T("Orientamento:")), _cbOrientation, Ui.Label(Loc.T("Carattere:"), 10), _cbFontSize),
                Ui.Row(Ui.Label(Loc.T("Maiuscole/minuscole:")), _cbCase),
                _chkRowNumbers, _chkStrip,
                Ui.Hint(Loc.T("Uniforma la scrittura dei valori: ad esempio «ROSSI», «rossi» e «Rossi» diventano tutti «Rossi» con «Iniziali Maiuscole»."))),
            Ui.Group(Loc.T("Protezione"),
                Ui.Hint(Loc.T("Il PDF viene sempre cifrato (AES-256) con modifica, annotazioni, compilazione e riorganizzazione delle pagine NON consentite. La password di protezione è casuale e non viene salvata.")),
                Ui.Row(_chkPrint, _chkCopy),
                Ui.Row(new TextBlock { Text = Loc.T("Password di apertura (facoltativa):"), Width = 250, VerticalAlignment = VerticalAlignment.Center }, _pwd1),
                Ui.Row(new TextBlock { Text = Loc.T("Ripeti password:"), Width = 250, VerticalAlignment = VerticalAlignment.Center }, _pwd2),
                Ui.Hint(Loc.T("Utile se il PDF viene inviato per e-mail: senza la password non si apre. La password non viene salvata nei profili."))));
        return Tab(Loc.T("5. Opzioni PDF"), Ui.Scroll(content));
    }

    // ------------------------------------------------------------------ condizioni: una riga
    sealed class CondRow : Grid
    {
        readonly ComboBox _field = new() { Width = 200 };
        readonly ComboBox _op = new() { Width = 190 };
        readonly TextBox _value = new() { Width = 140 };
        readonly List<string> _fieldKeys;

        public CondRow(List<string> columns, Condition c, Action changed, Action<CondRow> remove)
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto");
            _fieldKeys = new List<string> { K.AnyField }.Concat(columns).ToList();
            _field.ItemsSource = _fieldKeys.Select(f => f == K.AnyField ? Loc.T(K.AnyField) : f).ToList();
            _field.SelectedIndex = Math.Max(0, c != null ? _fieldKeys.IndexOf(c.Field) : 1);
            _op.ItemsSource = K.Operators.Select(Loc.T).ToList();
            _op.SelectedIndex = Math.Max(0, c != null ? Array.IndexOf(K.Operators, c.Op) : 0);
            _value.Text = c?.Value ?? "";
            var del = new Button { Content = "×", Width = 32, HorizontalContentAlignment = HorizontalAlignment.Center };
            del.Click += (_, _) => remove(this);
            int i = 0;
            foreach (var ctl in new Control[] { _field, _op, _value, del }) { ctl.Margin = new Thickness(0, 0, 6, 0); SetColumn(ctl, i++); Children.Add(ctl); }
            _value.IsEnabled = !K.OpWithoutValue(Op);
            _field.SelectionChanged += (_, _) => changed();
            _op.SelectionChanged += (_, _) => { _value.IsEnabled = !K.OpWithoutValue(Op); changed(); };
            _value.TextChanged += (_, _) => changed();
        }

        string Op => _op.SelectedIndex >= 0 ? K.Operators[_op.SelectedIndex] : K.Operators[0];
        public Condition Get() => new(_field.SelectedIndex >= 0 ? _fieldKeys[_field.SelectedIndex] : "", Op, _value.Text ?? "");
    }

    void SetLogoImage(string path)
    {
        try { _imgLogo.Source = path == "" ? null : new Bitmap(new MemoryStream(File.ReadAllBytes(path))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { _imgLogo.Source = null; throw; }
    }
}
