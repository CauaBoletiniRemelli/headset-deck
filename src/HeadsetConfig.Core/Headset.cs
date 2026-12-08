namespace HeadsetConfig.Core;

/// <summary>Processamento de som ativo. O headset mantém apenas um por vez.</summary>
public enum SoundMode { None, Equalizer, Ambience, Surround }

/// <summary>Predefinições de EQ, na numeração usada pelo headset.</summary>
public enum EqPreset : byte { Classical = 0, Jazz = 1, Rock = 2, Ballad = 3, Pop = 4, Custom = 5 }

/// <summary>Ambientes simulados, na numeração usada pelo headset.</summary>
public enum Ambience : byte { Outdoors = 0, LivingRoom = 1, Theatre = 2, Game = 3 }

/// <summary>Formato das respostas de EQ/ambiente/surround, que varia com o firmware.</summary>
public enum FirmwareLayout
{
    /// <summary>Ainda sem resposta do aparelho.</summary>
    Unknown,
    /// <summary>Respostas com byte "modo ativo" (EQ de 12 bytes). Testado.</summary>
    Current,
    /// <summary>Firmware antigo, sem byte "modo ativo" (EQ de 61 bytes). Não testado.</summary>
    Legacy,
    /// <summary>Formato desconhecido: os modos de som ficam desativados.</summary>
    Unsupported,
}

/// <summary>
/// Controle dos recursos próprios do headset pela porta serial.
/// Ver docs/protocolo.md para o formato dos pacotes.
/// </summary>
public sealed class Headset : IDisposable
{
    public const int EqBands = 10;
    public const int EqMinDb = -12;
    public const int EqMaxDb = 12;
    public static readonly int[] EqFrequencies = [32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];

    private const byte BatteryCommand = 0x03;
    private const byte LegacyEqSetPreset = 0x21;
    private const byte LegacyEqSetCustom = 0x22;
    private const int CurrentEqLength = 2 + EqBands;
    private const int LegacyEqLength = 61;
    private const int LegacyEqCustomOffset = 51;

    private readonly SerialTransport _transport;
    private readonly FrameAssembler _assembler = new();
    private readonly object _sync = new();

    // Último estado do microfone lido do aparelho: o "gravar tudo" exige mandar os quatro valores.
    private byte _micMute, _micVolume = 100;
    // Bytes do surround além do liga/desliga, devolvidos como vieram.
    private byte[] _surroundExtra = [];
    // Flags de "modo ativo" de cada módulo (só no layout Current).
    private bool _eqActive, _ambienceActive, _surroundActive;

    public Headset(SerialTransport transport)
    {
        _transport = transport;
        _transport.Received += OnReceived;
    }

    /// <summary>Disparado (fora da thread da interface) quando algum estado muda.</summary>
    public event EventHandler? Changed;

    public FirmwareLayout Layout { get; private set; }
    public bool HasState => Layout is FirmwareLayout.Current or FirmwareLayout.Legacy;
    public bool HasMicrophoneState { get; private set; }

    /// <summary>Modo ativo. No firmware antigo o aparelho não informa: só é conhecido depois que o app escolhe um.</summary>
    public SoundMode Mode { get; private set; }
    public EqPreset EqPreset { get; private set; } = EqPreset.Custom;
    public int[] CustomEq { get; private set; } = new int[EqBands];
    public Ambience Ambience { get; private set; }
    public bool SurroundOn { get; private set; }
    public bool MonitorOn { get; private set; }
    public int MonitorVolume { get; private set; }
    public int? BatteryPercent { get; private set; }
    public bool IsCharging { get; private set; }

    /// <summary>Pede ao aparelho o estado completo. As respostas chegam por <see cref="Changed"/>.</summary>
    public void RequestState()
    {
        Send(Packet.Read(Module.Microphone));
        RequestModes();
        RequestBattery();
    }

    public void RequestBattery() => Send(new Packet(Module.System, BatteryCommand, [0]));

    // O EQ vai primeiro: o tamanho da resposta dele define o layout usado para ler os outros dois.
    private void RequestModes()
    {
        Send(Packet.Read(Module.Equalizer));
        Send(Packet.Read(Module.Effect));
        Send(Packet.Read(Module.Surround));
    }

    // ---------- comandos ----------

    public void SetEqPreset(EqPreset preset) => SendEq(preset, CustomEq);

    /// <summary>Ativa o EQ personalizado com os ganhos informados (dB, de 32 Hz a 16 kHz).</summary>
    public void SetCustomEq(IReadOnlyList<int> gainsDb)
    {
        if (gainsDb.Count != EqBands) throw new ArgumentException($"São {EqBands} bandas.", nameof(gainsDb));
        SendEq(EqPreset.Custom, gainsDb);
    }

    private void SendEq(EqPreset preset, IReadOnlyList<int> gains)
    {
        var encoded = gains.Select(g => unchecked((byte)(sbyte)Math.Clamp(g, EqMinDb, EqMaxDb))).ToArray();
        if (Layout == FirmwareLayout.Legacy)
        {
            // O firmware antigo escolhe o preset e grava as faixas do personalizado em comandos separados.
            Send(new Packet(Module.Equalizer, LegacyEqSetPreset, [(byte)preset]));
            if (preset == EqPreset.Custom)
                Send(new Packet(Module.Equalizer, LegacyEqSetCustom, encoded));
        }
        else
        {
            Send(new Packet(Module.Equalizer, Packet.SetAll, [(byte)preset, .. encoded]));
        }
        AfterModeCommand(SoundMode.Equalizer);
    }

    public void SetAmbience(Ambience ambience)
    {
        Send(new Packet(Module.Effect, Packet.SetAll, [(byte)ambience]));
        AfterModeCommand(SoundMode.Ambience);
    }

    public void SetSurround(bool on)
    {
        // Sem estado lido, usa o padrão que o app original envia: [liga, 0, 1, 2].
        byte[] extra = _surroundExtra.Length > 0 ? _surroundExtra : Layout == FirmwareLayout.Legacy ? [0, 1, 2] : [0];
        Send(new Packet(Module.Surround, Packet.SetAll, [on ? (byte)1 : (byte)0, .. extra]));
        AfterModeCommand(SoundMode.Surround);
    }

    private void AfterModeCommand(SoundMode mode)
    {
        if (Layout == FirmwareLayout.Legacy)
        {
            // O aparelho não informa o modo ativo; registra o que acabamos de escolher.
            Mode = mode;
            Changed?.Invoke(this, EventArgs.Empty);
        }
        RequestModes();
    }

    /// <summary>Retorno de voz: ouvir o próprio microfone no fone.</summary>
    public void SetMonitor(bool on, int volumePercent)
    {
        byte[] data = [_micMute, _micVolume, on ? (byte)1 : (byte)0, (byte)Math.Clamp(volumePercent, 0, 100)];
        Send(new Packet(Module.Microphone, Packet.SetAll, data));
        Send(Packet.Read(Module.Microphone));
    }

    private void Send(Packet packet)
    {
        lock (_sync)
        {
            if (!_transport.IsOpen) return;
            _transport.Send(packet.Encode());
            // O aparelho descarta comandos enviados colados um no outro.
            Thread.Sleep(20);
        }
    }

    // ---------- respostas ----------

    private void OnReceived(object? sender, byte[] data)
    {
        foreach (var packet in _assembler.Push(data))
            if (Apply(packet))
                Changed?.Invoke(this, EventArgs.Empty);
    }

    private bool Apply(Packet p)
    {
        var a = p.Parameters;
        switch (p.Module)
        {
            case Module.System when p.BaseCommand == BatteryCommand && a.Length >= 2:
                if (a[0] != 0) { BatteryPercent = null; return true; }
                BatteryPercent = Math.Min(a[1] & 0x7F, 100);
                IsCharging = (a[1] & 0x80) != 0;
                return true;

            case Module.Microphone when p.Command == Packet.GetAll && a.Length >= 4:
                (_micMute, _micVolume) = (a[0], a[1]);
                MonitorOn = a[2] != 0;
                MonitorVolume = a[3];
                HasMicrophoneState = true;
                return true;

            case Module.Equalizer when p.Command == Packet.GetAll:
                return ApplyEq(a);

            case Module.Effect when p.Command == Packet.GetAll:
                if (Layout == FirmwareLayout.Current && a.Length >= 2)
                {
                    _ambienceActive = a[0] != 0;
                    Ambience = ToAmbience(a[1]);
                    return UpdateMode();
                }
                if (Layout == FirmwareLayout.Legacy && a.Length >= 1)
                {
                    Ambience = ToAmbience(a[0]);
                    return true;
                }
                return false;

            case Module.Surround when p.Command == Packet.GetAll:
                if (Layout == FirmwareLayout.Current && a.Length >= 2)
                {
                    _surroundActive = a[0] != 0;
                    SurroundOn = a[1] != 0;
                    _surroundExtra = a[2..];
                    return UpdateMode();
                }
                if (Layout == FirmwareLayout.Legacy && a.Length >= 1)
                    return ApplyLegacySurround(a);
                return false;

            // O firmware antigo informa o surround por notificação.
            case Module.Surround when Layout == FirmwareLayout.Legacy && p.IsNotification && p.BaseCommand == Packet.SetAll && a.Length >= 1:
                return ApplyLegacySurround(a);
        }
        return false;
    }

    private bool ApplyEq(byte[] a)
    {
        switch (a.Length)
        {
            case CurrentEqLength:
                Layout = FirmwareLayout.Current;
                _eqActive = a[0] != 0;
                EqPreset = ToPreset(a[1]);
                CustomEq = ToGains(a.AsSpan(2, EqBands));
                return UpdateMode();
            case LegacyEqLength:
                Layout = FirmwareLayout.Legacy;
                EqPreset = ToPreset(a[0]);
                CustomEq = ToGains(a.AsSpan(LegacyEqCustomOffset, EqBands));
                return true;
            default:
                if (Layout == FirmwareLayout.Unknown) Layout = FirmwareLayout.Unsupported;
                return true;
        }
    }

    private bool ApplyLegacySurround(byte[] a)
    {
        SurroundOn = a[0] != 0;
        _surroundExtra = a[1..];
        return true;
    }

    private bool UpdateMode()
    {
        Mode = _eqActive ? SoundMode.Equalizer
             : _ambienceActive ? SoundMode.Ambience
             : _surroundActive ? SoundMode.Surround
             : SoundMode.None;
        return true;
    }

    private static EqPreset ToPreset(byte b) => b <= (byte)EqPreset.Custom ? (EqPreset)b : EqPreset.Custom;
    private static Ambience ToAmbience(byte b) => b <= (byte)Ambience.Game ? (Ambience)b : Ambience.Outdoors;
    private static int[] ToGains(ReadOnlySpan<byte> bytes)
    {
        var gains = new int[bytes.Length];
        for (var i = 0; i < bytes.Length; i++) gains[i] = (sbyte)bytes[i];
        return gains;
    }

    public void Dispose() => _transport.Received -= OnReceived;
}
