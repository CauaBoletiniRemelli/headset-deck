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
    // Quais leituras já chegaram desde a conexão.
    private bool _gotEffect, _gotSurround;
    // O que o usuário pediu por último. Parte do estado lido e muda a cada comando.
    private HeadsetSettings? _desired;

    public Headset(SerialTransport transport)
    {
        _transport = transport;
        _transport.Received += OnReceived;
    }

    /// <summary>Disparado (fora da thread da interface) quando algum estado muda.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Disparado quando um comando do usuário muda as configurações, com o conjunto completo já atualizado.
    /// Não dispara em <see cref="Restore"/>.
    /// </summary>
    public event EventHandler<HeadsetSettings>? SettingsChanged;

    public FirmwareLayout Layout { get; private set; }
    public bool HasState => Layout is FirmwareLayout.Current or FirmwareLayout.Legacy;
    public bool HasMicrophoneState { get; private set; }

    /// <summary>Todas as leituras pedidas por <see cref="RequestState"/> já chegaram, e <see cref="Mode"/> é confiável.</summary>
    public bool IsStateComplete => Layout switch
    {
        FirmwareLayout.Current => HasMicrophoneState && _gotEffect && _gotSurround,
        // O firmware antigo informa o surround só por notificação, que pode não vir.
        FirmwareLayout.Legacy => HasMicrophoneState && _gotEffect,
        _ => false,
    };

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

    public void SetEqPreset(EqPreset preset)
    {
        WriteEq(preset, CustomEq);
        AfterModeCommand(SoundMode.Equalizer);
        Commit(s => s with { Mode = SoundMode.Equalizer, EqPreset = preset });
    }

    /// <summary>Ativa o EQ personalizado com os ganhos informados (dB, de 32 Hz a 16 kHz).</summary>
    public void SetCustomEq(IReadOnlyList<int> gainsDb)
    {
        if (gainsDb.Count != EqBands) throw new ArgumentException($"São {EqBands} bandas.", nameof(gainsDb));
        WriteEq(EqPreset.Custom, gainsDb);
        AfterModeCommand(SoundMode.Equalizer);
        Commit(s => s with { Mode = SoundMode.Equalizer, EqPreset = EqPreset.Custom, CustomEq = gainsDb.ToArray() });
    }

    public void SetAmbience(Ambience ambience)
    {
        WriteAmbience(ambience);
        AfterModeCommand(SoundMode.Ambience);
        Commit(s => s with { Mode = SoundMode.Ambience, Ambience = ambience });
    }

    public void SetSurround(bool on)
    {
        WriteSurround(on);
        AfterModeCommand(SoundMode.Surround);
        Commit(s => s with { Mode = SoundMode.Surround, SurroundOn = on });
    }

    /// <summary>Retorno de voz: ouvir o próprio microfone no fone.</summary>
    public void SetMonitor(bool on, int volumePercent)
    {
        WriteMonitor(on, volumePercent);
        Send(Packet.Read(Module.Microphone));
        Commit(s => s with { MonitorOn = on, MonitorVolume = Math.Clamp(volumePercent, 0, 100) });
    }

    /// <summary>Configurações atuais do aparelho, como lidas.</summary>
    public HeadsetSettings Snapshot() =>
        new(Mode, EqPreset, CustomEq.ToArray(), Ambience, SurroundOn, MonitorOn, MonitorVolume);

    /// <summary>
    /// Grava um conjunto completo de configurações, por exemplo as salvas antes de o headset perder energia.
    /// Use depois de <see cref="IsStateComplete"/>: o microfone e o surround reaproveitam valores lidos.
    /// </summary>
    public void Restore(HeadsetSettings settings)
    {
        _desired = settings;
        WriteMonitor(settings.MonitorOn, settings.MonitorVolume);

        // Sem modo ativo (padrão de fábrica), gravar qualquer um deles o ativaria.
        if (settings.Mode != SoundMode.None)
        {
            // Os modos são exclusivos: grava os inativos primeiro, para guardar a escolha de cada um,
            // e por último o que deve ficar ativo.
            var order = new[] { SoundMode.Equalizer, SoundMode.Ambience, SoundMode.Surround }
                .OrderBy(m => m == settings.Mode);
            foreach (var mode in order)
            {
                switch (mode)
                {
                    case SoundMode.Equalizer: WriteEq(settings.EqPreset, settings.CustomEq); break;
                    case SoundMode.Ambience: WriteAmbience(settings.Ambience); break;
                    case SoundMode.Surround: WriteSurround(settings.SurroundOn); break;
                }
            }
            AfterModeCommand(settings.Mode);
        }
        Send(Packet.Read(Module.Microphone));
    }

    private void Commit(Func<HeadsetSettings, HeadsetSettings> change)
    {
        HeadsetSettings updated;
        lock (_sync) updated = _desired = change(_desired ?? Snapshot());
        SettingsChanged?.Invoke(this, updated);
    }

    private void WriteEq(EqPreset preset, IReadOnlyList<int> gains)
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
    }

    private void WriteAmbience(Ambience ambience) =>
        Send(new Packet(Module.Effect, Packet.SetAll, [(byte)ambience]));

    private void WriteSurround(bool on)
    {
        // Sem estado lido, usa o padrão que o app original envia: [liga, 0, 1, 2].
        byte[] extra = _surroundExtra.Length > 0 ? _surroundExtra : Layout == FirmwareLayout.Legacy ? [0, 1, 2] : [0];
        Send(new Packet(Module.Surround, Packet.SetAll, [on ? (byte)1 : (byte)0, .. extra]));
    }

    private void WriteMonitor(bool on, int volumePercent)
    {
        byte[] data = [_micMute, _micVolume, on ? (byte)1 : (byte)0, (byte)Math.Clamp(volumePercent, 0, 100)];
        Send(new Packet(Module.Microphone, Packet.SetAll, data));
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

    private void Send(Packet packet)
    {
        lock (_sync)
        {
            if (!_transport.IsOpen) return;
            try
            {
                _transport.Send(packet.Encode());
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or TimeoutException)
            {
                // Headset desconectado com a porta aberta. A reconexão é detectada pela interface.
                return;
            }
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
                _gotEffect = true;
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
                _gotSurround = true;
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
