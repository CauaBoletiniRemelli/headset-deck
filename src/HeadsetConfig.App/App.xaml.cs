using System.Windows;
using System.Windows.Interop;

namespace HeadsetConfig.App;

public partial class App : Application
{
    // Só uma cópia pode rodar: a porta do headset só abre num programa por vez.
    // "Local\" = por sessão do Windows, então cada usuário logado tem a sua.
    private const string InstanceName = @"Local\HeadsetDeck.Instance";
    private const string ShowSignalName = @"Local\HeadsetDeck.Show";

    private Mutex? _instance;
    private EventWaitHandle? _showSignal;

    public static AppSettings Settings { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        var startInTray = e.Args.Contains(StartupRegistration.TrayArgument, StringComparer.OrdinalIgnoreCase);

        _instance = new Mutex(initiallyOwned: true, InstanceName, out var isFirst);
        if (!isFirst)
        {
            // Já está aberto (talvez escondido na bandeja): pede para a outra cópia aparecer.
            // Na inicialização com o Windows não há o que mostrar.
            if (!startInTray && EventWaitHandle.TryOpenExisting(ShowSignalName, out var signal))
            {
                AllowSetForegroundWindow(-1); // deixa a outra cópia trazer a janela para a frente
                using (signal) signal.Set();
            }
            _instance.Dispose();
            _instance = null;
            Shutdown();
            return;
        }

        Settings = AppSettings.Load();
        ApplyTheme(Settings.Theme);
        StartupRegistration.RefreshPath();
        base.OnStartup(e);

        // A janela continua existindo escondida enquanto o app está na bandeja; quem encerra é "Sair".
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new MainWindow();
        MainWindow = window;
        if (startInTray)
            new WindowInteropHelper(window).EnsureHandle(); // conecta ao headset sem mostrar a janela
        else
            window.Show();

        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName);
        var listener = new Thread(() =>
        {
            while (_showSignal.WaitOne())
                Dispatcher.BeginInvoke(window.ShowFromTray);
        }) { IsBackground = true, Name = "Sinal de outra instância" };
        listener.Start();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        // Logoff, desligamento ou o instalador pedindo para fechar: encerra de verdade em vez de ir para a bandeja.
        (MainWindow as MainWindow)?.AllowClose();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.ReleaseMutex();
        _instance?.Dispose();
        base.OnExit(e);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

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
