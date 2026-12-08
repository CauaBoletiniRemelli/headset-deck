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
    private readonly Dictionary<EqPreset, RadioButton> _presetButtons = [];
    private readonly Dictionary<Ambience, RadioButton> _ambienceButtons = [];
    private readonly Slider[] _eqSliders = new Slider[Headset.EqBands];
    private readonly TextBlock[] _eqLabels = new TextBlock[Headset.EqBands];

    private SerialTransport? _transport;
    private Headset? _headset;
    private DetectedHeadset? _detected;
    private string? _portProblem;
    private bool _syncing; // evita que atualizar a tela dispare comandos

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

        Loaded += (_, _) => Connect();
        Closed += (_, _) => { _meterTimer.Stop(); _batteryTimer.Stop(); Disconnect(); _audio.Dispose(); };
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
                if (!_syncing) { _eqDebounce.Stop(); _eqDebounce.Start(); }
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
    }

    // ---------- conexão ----------

    private void Connect()
    {
        Disconnect();
        _detected = DeviceLocator.Find();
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
                _headset.RequestState();
                _batteryTimer.Start();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.IO.IOException)
            {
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
        if (_audio.HasMicrophone) _meterTimer.Start(); else _meterTimer.Stop();
    }

    private void Disconnect()
    {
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

        var notices = new List<string>();
        if (_portProblem is not null)
            notices.Add(_portProblem);
        else if (h is null && Nav.SelectedIndex > 0)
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

        if (h is null) return;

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
            if (!_eqDebounce.IsEnabled && !EqBands.IsMouseCaptureWithin)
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

    private void OnRefresh(object sender, RoutedEventArgs e) => Connect();

    private void OnNavigate(object sender, SelectionChangedEventArgs e)
    {
        if (PageAudio is null) return; // ainda inicializando
        UIElement[] pages = [PageAudio, PageMic, PageSound];
        for (var i = 0; i < pages.Length; i++)
            pages[i].Visibility = Show(i == Nav.SelectedIndex);
        SyncHeadset();
    }
}
