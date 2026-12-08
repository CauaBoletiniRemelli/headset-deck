using System.Windows;

namespace HeadsetConfig.App;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        Settings = AppSettings.Load();
        ApplyTheme(Settings.Theme);
        base.OnStartup(e);
    }

    /// <summary>Troca o tema na hora; os recursos dinâmicos de todas as janelas são atualizados.</summary>
    public static void ApplyTheme(AppTheme theme)
    {
#pragma warning disable WPF0001 // ThemeMode ainda é marcado como experimental no WPF
        Current.ThemeMode = theme switch
        {
            AppTheme.Light => ThemeMode.Light,
            AppTheme.Dark => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
#pragma warning restore WPF0001
    }
}
