using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using HeadsetConfig.Core;

namespace HeadsetConfig.App;

public partial class MainWindow : Window
{
    private readonly HeadsetAudio _audio = new();
    private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly DispatcherTimer _batteryTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly DispatcherTimer _eqDebounce = new() { Interval = TimeSpan.FromMilliseconds(200) };
    // O Windows avisa várias vezes seguidas quando um aparelho entra ou sai; espera assentar antes de procurar.
    private readonly DispatcherTimer _deviceCheck = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    // Reserva caso algum aviso do Windows se perca: compara a lista de portas COM (leitura barata do registro).
    private readonly DispatcherTimer _portPoll = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly TrayIcon _tray = new();
    private DeviceNotifications? _deviceNotifications;
    private string[] _knownPorts = [];
    private readonly Dictionary<EqPreset, RadioButton> _presetButtons = [];
    private readonly Dictionary<Ambience, RadioButton> _ambienceButtons = [];
    private readonly Slider[] _eqSliders = new Slider[Headset.EqBands];
    private readonly TextBlock[] _eqLabels = new TextBlock[Headset.EqBands];
    private readonly Slider[] _simpleSliders = new Slider[SimpleEq.Controls.Count];
    private readonly TextBlock[] _simpleLabels = new TextBlock[SimpleEq.Controls.Count];
    private bool _fromSimple;     // faixas sendo movidas pelos controles simples
    private bool _updatingSimple; // controles simples acompanhando as faixas

    private SerialTransport? _transport;
    private Headset? _headset;
    private DetectedHeadset? _detected;
    private string? _portProblem;
    private bool _syncing; // evita que atualizar a tela dispare comandos
    private List<EqProfile> _profiles = EqProfileStore.Load();
    private bool _applyingProfile;     // barras sendo movidas por uma predefinição escolhida
    private bool _updatingProfileList; // lista sendo recarregada: não aplicar a seleção
    private bool _restorePending;      // conectou agora: reaplicar as configurações salvas quando o estado chegar
    private bool _portLost;            // a porta do headset sumiu (desconectado), mesmo que já tenha voltado
    private bool _allowClose;          // fechar de verdade, sem ir para a bandeja

    private static readonly (EqPreset Preset, string Label)[] Presets =
    [
        (EqPreset.Classical, "Clássico"), (EqPreset.Jazz, "Jazz"), (EqPreset.Rock, "Rock"),
        (EqPreset.Ballad, "Balada"), (EqPreset.Pop, "Pop"), (EqPreset.Custom, "Personalizado"),
    ];

    private static readonly (Ambience Ambience, string Label)[] Ambiences =
    [
        (Ambience.Outdoors, "Ar livre"), (Ambience.LivingRoom, "Sala de estar"),
        (Ambience.Theatre, "Teatro"), (Ambience.Game, "Jogo"),
    ];

    public MainWindow()
    {
        InitializeComponent();
        BuildSoundControls();

        _audio.Changed += (_, _) => Dispatcher.BeginInvoke(SyncAudio);
        _meterTimer.Tick += (_, _) => MicMeter.Value = _audio.MicrophonePeak;
        _batteryTimer.Tick += (_, _) => _headset?.RequestBattery();
        _eqDebounce.Tick += (_, _) => { _eqDebounce.Stop(); _headset?.SetCustomEq(_eqSliders.Select(s => (int)s.Value).ToArray()); };

        _deviceCheck.Tick += (_, _) => CheckDevice();

        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;

        _tray.OpenRequested += (_, _) => ShowFromTray();
        _tray.ExitRequested += (_, _) => { AllowClose(); Close(); };

        RefreshProfileList(null);
        // Conecta assim que a janela tem um handle, mesmo que ela comece escondida na bandeja.
        SourceInitialized += (_, _) =>
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            System.Windows.Interop.HwndSource.FromHwnd(handle).AddHook(WndProc);
            _deviceNotifications = new DeviceNotifications(handle);
            Connect();
            _portPoll.Start();
        };
        _portPoll.Tick += (_, _) => PollPorts();
        Loaded += (_, _) => { SyncTheme(); SyncOptions(); };
        IsVisibleChanged += (_, _) => UpdateMeterTimer(); // o medidor do microfone só importa com a janela à vista
        Closing += (_, e) =>
        {
            if (_allowClose || !App.Settings.CloseToTray) return;
            e.Cancel = true;
            HideToTray();
        };
        Closed += (_, _) =>
        {
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _meterTimer.Stop(); _batteryTimer.Stop(); _deviceCheck.Stop(); _portPoll.Stop(); Disconnect(); _audio.Dispose();
            _deviceNotifications?.Dispose();
            _tray.Dispose();
            Application.Current.Shutdown();
        };
    }

    // ---------- bandeja ----------

    /// <summary>O próximo fechamento encerra o app (Sair, logoff, desligamento, instalador).</summary>
    public void AllowClose() => _allowClose = true;

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void HideToTray()
    {
        Hide();
        if (App.Settings.TrayHintShown) return;
        _tray.ShowNotification("O Headset Deck continua aberto",
            "Ele fica aqui na bandeja para reaplicar suas configurações quando o headset for conectado. " +
            "Para sair, clique no ícone com o botão direito.");
        App.Settings.TrayHintShown = true;
        App.Settings.Save();
    }

    private void UpdateTrayStatus()
    {
        var h = _headset;
        _tray.SetStatus(
            _detected is null && !_audio.HasSpeaker ? "Headset desconectado"
            : h?.BatteryPercent is int pct ? $"Bateria {pct}%{(h.IsCharging ? ", carregando" : "")}"
            : "Conectado");
    }

    private void UpdateMeterTimer()
    {
        if (_audio.HasMicrophone && IsVisible) _meterTimer.Start(); else _meterTimer.Stop();
    }

    // ---------- aparelho conectado/desconectado ----------

    private const int WM_DEVICECHANGE = 0x0219;

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_DEVICECHANGE)
        {
            var kind = (int)wParam;
            if ((kind == DeviceNotifications.DeviceArrival || kind == DeviceNotifications.DeviceRemoveComplete)
                && DeviceNotifications.InterfacePath(lParam) is { } path && IsHeadsetPath(path))
            {
                DebugLog.Write($"Headset {(kind == DeviceNotifications.DeviceArrival ? "chegou" : "saiu")}: {path}");
                // Enquanto a porta está aberta, ela continua na lista do Windows mesmo com o headset fora,
                // e desconectar e reconectar rápido devolve o mesmo nome. Por isso vale o aviso, não a lista.
                _portLost = true;
                if (kind == DeviceNotifications.DeviceRemoveComplete && _headset is not null)
                {
                    Disconnect(); // solta a porta para o Windows terminar de remover o aparelho
                    SyncHeadset();
                }
            }
            _deviceCheck.Stop();
            _deviceCheck.Start();
        }
        return IntPtr.Zero;
    }

    private static bool IsHeadsetPath(string path) =>
        DeviceLocator.Models.Any(m => path.Contains($"VID_{m.VendorId}&PID_{m.ProductId}", StringComparison.OrdinalIgnoreCase));

    private void PollPorts()
    {
        var ports = System.IO.Ports.SerialPort.GetPortNames().Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (ports.SequenceEqual(_knownPorts, StringComparer.OrdinalIgnoreCase)) return;
        _knownPorts = ports;
        DebugLog.Write($"Portas mudaram: {string.Join(",", ports)}");
        if (_detected is { } d && !ports.Contains(d.PortName, StringComparer.OrdinalIgnoreCase))
            _portLost = true;
        if (!_deviceCheck.IsEnabled) CheckDevice();
    }

    private void CheckDevice()
    {
        _deviceCheck.Stop();
        _knownPorts = System.IO.Ports.SerialPort.GetPortNames().Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var found = DeviceLocator.Find();
        DebugLog.Write($"CheckDevice: found={found?.PortName} detected={_detected?.PortName} portLost={_portLost}");
        if (_portLost || found?.PortName != _detected?.PortName)
        {
            // Saiu, entrou ou foi religado (e voltou ao padrão de fábrica): conecta de novo.
            _portLost = false;
            Connect();
        }
        else if (found is not null && (!_audio.HasSpeaker || !_audio.HasMicrophone))
        {
            // A porta de controle aparece antes do fone e do microfone no Windows.
            _audio.Refresh(found.ContainerId);
            DeviceNameText.Text = _audio.DeviceName ?? DeviceNameText.Text;
            SyncAudio();
            SyncHeadset();
            UpdateMeterTimer();
        }
    }

    // Ao voltar da suspensão o headset pode ter ficado sem energia, mesmo sem o Windows avisar que ele saiu.
    private void OnPowerModeChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode != Microsoft.Win32.PowerModes.Resume) return;
        Dispatcher.BeginInvoke(() =>
        {
            _portLost = true;
            _deviceCheck.Stop();
            _deviceCheck.Start();
        });
    }

    private void BuildSoundControls()
    {
        foreach (var (preset, label) in Presets)
        {
            var button = new RadioButton { Content = label, GroupName = "eq", Margin = new Thickness(0, 0, 16, 8) };
            button.Click += (_, _) => _headset?.SetEqPreset(preset);
            _presetButtons[preset] = button;
            EqPresets.Children.Add(button);
        }

        foreach (var (ambience, label) in Ambiences)
        {
            var button = new RadioButton { Content = label, GroupName = "ambience", Margin = new Thickness(0, 0, 16, 8) };
            button.Click += (_, _) => _headset?.SetAmbience(ambience);
            _ambienceButtons[ambience] = button;
            AmbienceChoices.Children.Add(button);
        }

        for (var i = 0; i < Headset.EqBands; i++)
        {
            var slider = new Slider
            {
                Orientation = Orientation.Vertical, Minimum = Headset.EqMinDb, Maximum = Headset.EqMaxDb,
                TickFrequency = 1, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, Text = "0" };
            var hz = Headset.EqFrequencies[i];
            var freq = new TextBlock
            {
                Text = hz >= 1000 ? $"{hz / 1000}k" : $"{hz}", HorizontalAlignment = HorizontalAlignment.Center,
                Style = (Style)FindResource("Hint"),
            };
            var index = i;
            slider.ValueChanged += (_, e) =>
            {
                _eqLabels[index].Text = $"{e.NewValue:+0;−0;0}";
                if (!_fromSimple) SyncSimpleFromBands();
                if (_syncing) return;
                if (!_applyingProfile) ClearProfileSelection(); // mexeu na mão: não é mais a predefinição salva
                _eqDebounce.Stop();
                _eqDebounce.Start();
            };
            _eqSliders[i] = slider;
            _eqLabels[i] = value;

            var column = new DockPanel();
            DockPanel.SetDock(value, Dock.Top);
            DockPanel.SetDock(freq, Dock.Bottom);
            column.Children.Add(value);
            column.Children.Add(freq);
            column.Children.Add(slider);
            EqBands.Children.Add(column);
        }

        for (var i = 0; i < SimpleEq.Controls.Count; i++)
        {
            var control = SimpleEq.Controls[i];
            var slider = new Slider
            {
                Minimum = SimpleEq.Min, Maximum = SimpleEq.Max, TickFrequency = 1, IsSnapToTickEnabled = true,
                IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = control.Description,
            };
            System.Windows.Automation.AutomationProperties.SetName(slider, control.Name);
            var value = new TextBlock { Width = 56, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Text = "Normal" };
            var text = new StackPanel { Width = 260, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = control.Name, FontWeight = FontWeights.SemiBold });
            text.Children.Add(new TextBlock { Text = control.Description, Style = (Style)FindResource("Hint"), TextWrapping = TextWrapping.Wrap });

            var index = i;
            slider.ValueChanged += (_, e) =>
            {
                var v = (int)e.NewValue;
                _simpleLabels[index].Text = v == 0 ? "Normal" : $"{v:+0;−0}";
                if (_updatingSimple) return;
                _fromSimple = true;
                try
                {
                    var gains = SimpleEq.Compose(_simpleSliders.Select(s => (int)s.Value).ToArray());
                    for (var b = 0; b < _eqSliders.Length; b++) _eqSliders[b].Value = gains[b];
                }
                finally { _fromSimple = false; }
            };
            _simpleSliders[i] = slider;
            _simpleLabels[i] = value;

            var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            DockPanel.SetDock(text, Dock.Left);
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(text);
            row.Children.Add(value);
            row.Children.Add(slider);
            SimpleEqControls.Children.Add(row);
        }
        ShowEqView(App.Settings.SimpleEq);
    }

    /// <summary>Faixas mudaram por outro caminho (headset, predefinição, modo avançado): reposiciona os controles simples.</summary>
    private void SyncSimpleFromBands()
    {
        if (_simpleSliders[^1] is null) return; // ainda montando a tela
        var values = SimpleEq.Estimate(CurrentGains);
        _updatingSimple = true;
        try { for (var i = 0; i < values.Length; i++) _simpleSliders[i].Value = values[i]; }
        finally { _updatingSimple = false; }
    }

    private void ShowEqView(bool simple)
    {
        EqViewSimple.IsChecked = simple;
        EqViewAdvanced.IsChecked = !simple;
        SimpleEqPanel.Visibility = Show(simple);
        AdvancedEqPanel.Visibility = Show(!simple);
    }

    private void OnEqViewClick(object sender, RoutedEventArgs e)
    {
        var simple = sender == EqViewSimple;
        ShowEqView(simple);
        if (App.Settings.SimpleEq == simple) return;
        App.Settings.SimpleEq = simple;
        App.Settings.Save();
    }

    // ---------- conexão ----------

    private void Connect()
    {
        Disconnect();
        _detected = DeviceLocator.Find();
        DebugLog.Write($"Connect: {_detected?.PortName}");
        _audio.Refresh(_detected?.ContainerId);

        var port = _detected?.PortName;
        _portProblem = null;
        if (port is not null)
        {
            try
            {
                _transport = new SerialTransport(port);
                _transport.Open();
                _headset = new Headset(_transport);
                _headset.Changed += (_, _) => Dispatcher.BeginInvoke(SyncHeadset);
                _headset.SettingsChanged += (_, settings) => Dispatcher.BeginInvoke(() =>
                {
                    App.Settings.Headset = settings;
                    App.Settings.Save();
                });
                _restorePending = true;
                _headset.RequestState();
                _batteryTimer.Start();
            }
            catch (System.IO.FileNotFoundException)
            {
                // A porta ainda aparece na lista por um instante depois que o headset sai: é só desconectado.
                DebugLog.Write($"Connect: {port} sumiu");
                Disconnect();
                _detected = null;
                port = null;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.IO.IOException)
            {
                DebugLog.Write($"Connect falhou: {ex.Message}");
            _portProblem = ex is UnauthorizedAccessException
                    ? "A porta de controle está em uso por outro programa. Feche o app original do headset e clique em \"Procurar headset de novo\"."
                    : $"Não foi possível abrir a porta de controle: {ex.Message}";
                Disconnect();
            }
        }

        var found = _audio.HasSpeaker || port is not null;
        StatusDot.Fill = !found ? Brushes.Gray : _portProblem is null ? Brushes.LimeGreen : Brushes.Orange;
        StatusText.Text = found ? "Conectado" : "Nenhum headset compatível encontrado";
        DeviceNameText.Text = _audio.DeviceName ?? (_detected is null ? "Headset" : $"Headset {_detected.Model.UsbId}");
        BatteryText.Text = "";

        SyncAudio();
        SyncHeadset();
        UpdateMeterTimer();
    }

    private void Disconnect()
    {
        _restorePending = false;
        _batteryTimer.Stop();
        _eqDebounce.Stop();
        _headset?.Dispose();
        _headset = null;
        _transport?.Dispose();
        _transport = null;
    }

    // ---------- estado -> tela ----------

    private void SyncAudio()
    {
        _syncing = true;
        try
        {
            SpeakerSlider.Value = _audio.SpeakerVolume;
            SpeakerMute.IsChecked = _audio.SpeakerMuted;
            LeftSlider.Value = _audio.GetChannel(0);
            RightSlider.Value = _audio.GetChannel(1);
            MicSlider.Value = _audio.MicrophoneVolume;
            MicMute.IsChecked = _audio.MicrophoneMuted;
            UpdateLabels();
        }
        finally { _syncing = false; }
    }

    private void SyncHeadset()
    {
        var h = _headset;
        var ready = h is { HasState: true };
        SoundControls.IsEnabled = ready;
        MonitorCard.IsEnabled = h is not null;
        // Sem o fone/microfone no Windows, os controles de volume não teriam o que controlar.
        SpeakerCard.IsEnabled = BalanceCard.IsEnabled = _audio.HasSpeaker;
        MicCard.IsEnabled = _audio.HasMicrophone;

        var notices = new List<string>();
        if (_portProblem is not null)
            notices.Add(_portProblem);
        else if (Nav.SelectedIndex switch
                 {
                     0 => !_audio.HasSpeaker,
                     1 => !_audio.HasMicrophone || h is null,
                     2 => h is null,
                     _ => false,
                 })
            notices.Add("Conecte o headset para usar estes recursos.");
        if (_detected is { Model.Tested: false })
            notices.Add($"Suporte experimental: este modelo ({_detected.Model.UsbId}) ainda não foi testado. " +
                        "Se algo não funcionar como esperado, abra uma issue no projeto com a saída do SerialProbe.");
        if (h?.Layout == FirmwareLayout.Legacy && Nav.SelectedIndex == 2)
            notices.Add("Este headset tem um firmware mais antigo, que não informa qual modo está ativo. " +
                        "Escolha um modo abaixo para aplicá-lo.");
        if (h?.Layout == FirmwareLayout.Unsupported)
            notices.Add("A versão do firmware deste headset ainda não é suportada para EQ, ambiente e surround.");
        Notice.Visibility = Show(notices.Count > 0);
        NoticeText.Text = string.Join(Environment.NewLine + Environment.NewLine, notices);
        UpdateTrayStatus();

        if (h is null) return;

        // O headset acabou de ser conectado e volta sempre ao padrão de fábrica: reaplica o que o usuário tinha escolhido.
        if (_restorePending && h.IsStateComplete)
        {
            _restorePending = false;
            DebugLog.Write($"Estado completo. Salvo={App.Settings.Headset is not null} igual={App.Settings.Headset?.SameAs(h.Snapshot())}");
            if (App.Settings.RestoreOnConnect && App.Settings.Headset is { } saved && !saved.SameAs(h.Snapshot()))
                h.Restore(saved); // as respostas chegam por Changed e atualizam a tela
        }

        BatteryText.Text = h.BatteryPercent is int pct ? $"🔋 {pct}%{(h.IsCharging ? " · carregando" : "")}" : "";

        _syncing = true;
        try
        {
            MonitorToggle.IsChecked = h.MonitorOn;
            if (!MonitorSlider.IsMouseCaptureWithin) MonitorSlider.Value = h.MonitorVolume;
            MonitorValue.Text = $"{MonitorSlider.Value:0}";

            ModeEq.IsChecked = h.Mode == SoundMode.Equalizer;
            ModeAmbience.IsChecked = h.Mode == SoundMode.Ambience;
            ModeSurround.IsChecked = h.Mode == SoundMode.Surround;
            EqPanel.Visibility = Show(h.Mode == SoundMode.Equalizer);
            AmbiencePanel.Visibility = Show(h.Mode == SoundMode.Ambience);
            SurroundPanel.Visibility = Show(h.Mode == SoundMode.Surround);

            _presetButtons[h.EqPreset].IsChecked = true;
            CustomEqPanel.Visibility = Show(h.EqPreset == EqPreset.Custom);
            if (!_eqDebounce.IsEnabled && !EqBands.IsMouseCaptureWithin && !SimpleEqControls.IsMouseCaptureWithin)
                for (var i = 0; i < _eqSliders.Length; i++) _eqSliders[i].Value = h.CustomEq[i];

            _ambienceButtons[h.Ambience].IsChecked = true;
            SurroundToggle.IsChecked = h.SurroundOn;
        }
        finally { _syncing = false; }
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateLabels()
    {
        SpeakerValue.Text = $"{SpeakerSlider.Value:0}";
        LeftValue.Text = $"{LeftSlider.Value:0}";
        RightValue.Text = $"{RightSlider.Value:0}";
        MicValue.Text = $"{MicSlider.Value:0}";
    }

    // ---------- tela -> aparelho ----------

    private void OnSpeakerVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        if (!_syncing)
        {
            _audio.SpeakerVolume = (int)e.NewValue;
            // O Windows recalcula os canais a partir do volume geral.
            _syncing = true;
            LeftSlider.Value = _audio.GetChannel(0);
            RightSlider.Value = _audio.GetChannel(1);
            _syncing = false;
        }
        UpdateLabels();
    }

    private void OnChannel(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        if (!_syncing) _audio.SetChannel(int.Parse((string)((Slider)sender).Tag), (int)e.NewValue);
        UpdateLabels();
    }

    private void OnMicVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        if (!_syncing) _audio.MicrophoneVolume = (int)e.NewValue;
        UpdateLabels();
    }

    private void OnSpeakerMute(object sender, RoutedEventArgs e) => _audio.SpeakerMuted = ((ToggleButton)sender).IsChecked == true;
    private void OnMicMute(object sender, RoutedEventArgs e) => _audio.MicrophoneMuted = ((ToggleButton)sender).IsChecked == true;

    private void OnMonitor(object sender, RoutedEventArgs e) =>
        _headset?.SetMonitor(MonitorToggle.IsChecked == true, (int)MonitorSlider.Value);

    private void OnMonitorVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        MonitorValue.Text = $"{e.NewValue:0}";
        // Clique direto na barra (sem arrastar) já envia; arrastando, envia ao soltar.
        if (!_syncing && !MonitorSlider.IsMouseCaptureWithin)
            _headset?.SetMonitor(MonitorToggle.IsChecked == true, (int)e.NewValue);
    }

    private void OnMonitorDragCompleted(object sender, DragCompletedEventArgs e) =>
        _headset?.SetMonitor(MonitorToggle.IsChecked == true, (int)MonitorSlider.Value);

    private void OnModeClick(object sender, RoutedEventArgs e)
    {
        if (_headset is not { } h) return;
        if (sender == ModeEq) h.SetEqPreset(h.EqPreset);
        else if (sender == ModeAmbience) h.SetAmbience(h.Ambience);
        else if (sender == ModeSurround) h.SetSurround(true);
    }

    private void OnSurroundToggle(object sender, RoutedEventArgs e) => _headset?.SetSurround(SurroundToggle.IsChecked == true);

    private void OnEqReset(object sender, RoutedEventArgs e)
    {
        foreach (var slider in _eqSliders) slider.Value = 0;
    }

    // ---------- predefinições de EQ do usuário ----------

    private const string ProfileFileFilter = "Predefinição de EQ (*.json)|*.json|Todos os arquivos (*.*)|*.*";

    private EqProfile? SelectedProfile => ProfileList.SelectedItem as EqProfile;
    private int[] CurrentGains => _eqSliders.Select(s => (int)s.Value).ToArray();

    private void RefreshProfileList(EqProfile? select)
    {
        _updatingProfileList = true;
        _profiles = _profiles.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        ProfileList.ItemsSource = _profiles;
        ProfileList.SelectedItem = select;
        ProfileDeleteButton.IsEnabled = select is not null;
        _updatingProfileList = false;
    }

    private void ClearProfileSelection()
    {
        if (SelectedProfile is null) return;
        _updatingProfileList = true;
        ProfileList.SelectedItem = null;
        ProfileDeleteButton.IsEnabled = false;
        _updatingProfileList = false;
    }

    private void OnProfileSelected(object sender, SelectionChangedEventArgs e)
    {
        ProfileDeleteButton.IsEnabled = SelectedProfile is not null;
        if (_updatingProfileList || SelectedProfile is not { } profile) return;

        // Move as barras; o envio ao headset sai pelo mesmo atraso usado ao arrastar.
        _applyingProfile = true;
        for (var i = 0; i < _eqSliders.Length; i++) _eqSliders[i].Value = profile.Gains[i];
        _applyingProfile = false;
    }

    private bool PersistProfiles()
    {
        try
        {
            EqProfileStore.Save(_profiles);
            return true;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Não foi possível salvar as predefinições:\n{ex.Message}", "Headset Deck",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private void OnProfileSave(object sender, RoutedEventArgs e)
    {
        var name = NameDialog.Ask(this, "Salvar predefinição", "Nome da predefinição:", SelectedProfile?.Name ?? "",
            EqProfile.MaxNameLength);
        if (name is null) return;

        var existing = _profiles.FindIndex(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));
        if (existing >= 0 && MessageBox.Show(this, $"Já existe uma predefinição chamada \"{_profiles[existing].Name}\". Substituir?",
                "Headset Deck", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var profile = new EqProfile(name, CurrentGains);
        if (existing >= 0) _profiles[existing] = profile; else _profiles.Add(profile);
        if (PersistProfiles()) RefreshProfileList(profile);
    }

    private void OnProfileDelete(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is not { } profile) return;
        if (MessageBox.Show(this, $"Excluir a predefinição \"{profile.Name}\"?", "Headset Deck",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _profiles.Remove(profile);
        if (PersistProfiles()) RefreshProfileList(null);
    }

    private void OnProfileImport(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Importar predefinições de EQ", Filter = ProfileFileFilter, Multiselect = true,
        };
        if (dialog.ShowDialog(this) != true) return;

        var imported = new List<EqProfile>();
        var errors = new List<string>();
        foreach (var path in dialog.FileNames)
        {
            try
            {
                foreach (var p in EqProfileFile.Parse(System.IO.File.ReadAllText(path)))
                {
                    var unique = p with { Name = EqProfileFile.UniqueName(p.Name, _profiles.Select(x => x.Name)) };
                    _profiles.Add(unique);
                    imported.Add(unique);
                }
            }
            catch (Exception ex) when (ex is FormatException or System.IO.IOException or UnauthorizedAccessException)
            {
                errors.Add($"{System.IO.Path.GetFileName(path)}: {ex.Message}");
            }
        }

        if (imported.Count > 0 && PersistProfiles()) RefreshProfileList(SelectedProfile);

        var message = imported.Count switch
        {
            0 => "Nenhuma predefinição foi importada.",
            1 => $"Predefinição \"{imported[0].Name}\" importada.",
            _ => $"{imported.Count} predefinições importadas.",
        };
        if (errors.Count > 0) message += "\n\nCom problema:\n" + string.Join("\n", errors);
        MessageBox.Show(this, message, "Importar predefinições", MessageBoxButton.OK,
            errors.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void OnProfileExport(object sender, RoutedEventArgs e)
    {
        // Sem predefinição escolhida, exporta as faixas como estão agora.
        var profile = SelectedProfile;
        if (profile is null)
        {
            var name = NameDialog.Ask(this, "Exportar faixas atuais", "Nome da predefinição no arquivo:", "Minha EQ",
                EqProfile.MaxNameLength);
            if (name is null) return;
            profile = new EqProfile(name, CurrentGains);
        }

        var invalid = System.IO.Path.GetInvalidFileNameChars();
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar predefinição de EQ",
            Filter = ProfileFileFilter,
            DefaultExt = EqProfileFile.Extension,
            FileName = new string(profile.Name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()) + EqProfileFile.Extension,
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            System.IO.File.WriteAllText(dialog.FileName, EqProfileFile.Serialize([profile]));
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Não foi possível exportar:\n{ex.Message}", "Headset Deck", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => Connect();

    private void OnNavigate(object sender, SelectionChangedEventArgs e)
    {
        if (PageAudio is null) return; // ainda inicializando
        UIElement[] pages = [PageAudio, PageMic, PageSound, PageSettings];
        for (var i = 0; i < pages.Length; i++)
            pages[i].Visibility = Show(i == Nav.SelectedIndex);
        SyncHeadset();
        if (Nav.SelectedIndex == SettingsPage) { SyncTheme(); SyncOptions(); }
    }

    // ---------- configurações ----------

    private const int SettingsPage = 3;

    private void SyncOptions()
    {
        RestoreBox.IsChecked = App.Settings.RestoreOnConnect;
        CloseToTrayBox.IsChecked = App.Settings.CloseToTray;
        StartWithWindowsBox.IsChecked = StartupRegistration.IsEnabled; // pode ter mudado no Gerenciador de Tarefas
    }

    private void OnRestoreOption(object sender, RoutedEventArgs e)
    {
        App.Settings.RestoreOnConnect = RestoreBox.IsChecked == true;
        App.Settings.Save();
    }

    private void OnCloseToTrayOption(object sender, RoutedEventArgs e)
    {
        App.Settings.CloseToTray = CloseToTrayBox.IsChecked == true;
        App.Settings.Save();
    }

    private void OnStartWithWindowsOption(object sender, RoutedEventArgs e)
    {
        try
        {
            StartupRegistration.Set(StartWithWindowsBox.IsChecked == true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            MessageBox.Show(this, $"Não foi possível mudar a inicialização com o Windows:\n{ex.Message}", "Headset Deck",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        SyncOptions();
    }

    private void SyncTheme()
    {
        var selected = App.Settings.Theme switch
        {
            AppTheme.Light => ThemeLight,
            AppTheme.Dark => ThemeDark,
            _ => ThemeSystem,
        };
        selected.IsChecked = true;
        ThemeSystemHint.Text = $"Segue o Windows (agora: {(AppSettings.IsSystemDark() ? "escuro" : "claro")})";
    }

    private void OnThemeChoice(object sender, RoutedEventArgs e)
    {
        var theme = sender == ThemeLight ? AppTheme.Light : sender == ThemeDark ? AppTheme.Dark : AppTheme.System;
        if (theme == App.Settings.Theme) return;
        App.Settings.Theme = theme;
        App.Settings.Save();
        App.ApplyTheme(theme);
    }

    // O usuário trocou o tema do Windows com o app aberto: atualiza o texto do cartão "Padrão do Windows".
    private void OnSystemPreferenceChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category == Microsoft.Win32.UserPreferenceCategory.General)
            Dispatcher.BeginInvoke(SyncTheme);
    }
}
