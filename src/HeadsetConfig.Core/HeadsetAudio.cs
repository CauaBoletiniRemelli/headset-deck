using NAudio.CoreAudioApi;

namespace HeadsetConfig.Core;

/// <summary>
/// Controles que o próprio Windows já oferece para o headset (volume, balanço, mute, microfone).
/// Não dependem do protocolo serial do fabricante.
/// </summary>
public sealed class HeadsetAudio : IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private MMDevice? _speaker;
    private MMDevice? _microphone;

    /// <summary>Disparado quando o volume muda por fora (teclas do headset, mixer do Windows...).</summary>
    public event EventHandler? Changed;

    public bool HasSpeaker => _speaker is not null;
    public bool HasMicrophone => _microphone is not null;

    /// <summary>Nome do aparelho como o Windows o mostra (ex.: "H2015 Pro"), se o fone foi encontrado.</summary>
    public string? DeviceName => _speaker?.DeviceFriendlyName ?? _microphone?.DeviceFriendlyName;

    /// <summary>Associa-se aos endpoints de áudio do mesmo aparelho físico do headset detectado.</summary>
    public void Refresh(Guid? containerId)
    {
        Release();
        if (containerId is null) return;
        _speaker = Find(DataFlow.Render, containerId.Value);
        _microphone = Find(DataFlow.Capture, containerId.Value);
        if (_speaker is not null) _speaker.AudioEndpointVolume.OnVolumeNotification += OnNotify;
        if (_microphone is not null) _microphone.AudioEndpointVolume.OnVolumeNotification += OnNotify;
    }

    private MMDevice? Find(DataFlow flow, Guid containerId) =>
        _enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active)
            .FirstOrDefault(d => DeviceLocator.GetAudioEndpointContainer(d.ID) == containerId);

    private void OnNotify(AudioVolumeNotificationData _) => Changed?.Invoke(this, EventArgs.Empty);

    // ---- Fone ----

    /// <summary>Volume geral, 0–100.</summary>
    public int SpeakerVolume
    {
        get => ToPercent(_speaker?.AudioEndpointVolume.MasterVolumeLevelScalar);
        set { if (_speaker is not null) _speaker.AudioEndpointVolume.MasterVolumeLevelScalar = FromPercent(value); }
    }

    public bool SpeakerMuted
    {
        get => _speaker?.AudioEndpointVolume.Mute ?? false;
        set { if (_speaker is not null) _speaker.AudioEndpointVolume.Mute = value; }
    }

    /// <summary>Volume de um canal (0 = esquerdo, 1 = direito), 0–100.</summary>
    public int GetChannel(int channel)
    {
        var ch = _speaker?.AudioEndpointVolume.Channels;
        return ch is not null && channel < ch.Count ? ToPercent(ch[channel].VolumeLevelScalar) : 0;
    }

    public void SetChannel(int channel, int percent)
    {
        var ch = _speaker?.AudioEndpointVolume.Channels;
        if (ch is not null && channel < ch.Count) ch[channel].VolumeLevelScalar = FromPercent(percent);
    }

    // ---- Microfone ----

    public int MicrophoneVolume
    {
        get => ToPercent(_microphone?.AudioEndpointVolume.MasterVolumeLevelScalar);
        set { if (_microphone is not null) _microphone.AudioEndpointVolume.MasterVolumeLevelScalar = FromPercent(value); }
    }

    public bool MicrophoneMuted
    {
        get => _microphone?.AudioEndpointVolume.Mute ?? false;
        set { if (_microphone is not null) _microphone.AudioEndpointVolume.Mute = value; }
    }

    /// <summary>Nível de pico atual do microfone (0–1), para o medidor de entrada.</summary>
    public float MicrophonePeak => _microphone?.AudioMeterInformation.MasterPeakValue ?? 0f;

    private static int ToPercent(float? scalar) => (int)Math.Round((scalar ?? 0f) * 100);
    private static float FromPercent(int percent) => Math.Clamp(percent, 0, 100) / 100f;

    private void Release()
    {
        if (_speaker is not null) { _speaker.AudioEndpointVolume.OnVolumeNotification -= OnNotify; _speaker.Dispose(); }
        if (_microphone is not null) { _microphone.AudioEndpointVolume.OnVolumeNotification -= OnNotify; _microphone.Dispose(); }
        _speaker = _microphone = null;
    }

    public void Dispose()
    {
        Release();
        _enumerator.Dispose();
    }
}
