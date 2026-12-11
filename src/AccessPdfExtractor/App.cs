// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace AccessPdfExtractor;

public class App : Application
{
    /// Impostato quando il programma gira come servizio in background (nessuna finestra, solo l'icona).
    internal static BackgroundService.Worker ServiceWorker;

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://AccessPdfExtractor/")) { Source = new Uri("avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml") });
        RequestedThemeVariant = ThemeVariant.Light;
        Name = K.AppName;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
        {
            if (ServiceWorker != null) BackgroundService.StartTray(this, d, ServiceWorker);
            else d.MainWindow = new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
