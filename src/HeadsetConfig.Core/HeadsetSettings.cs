namespace HeadsetConfig.Core;

/// <summary>
/// O que o usuário escolheu para o headset. O aparelho não guarda nada disso quando perde energia
/// (ver docs/protocolo.md), então o app salva e reaplica ao reconectar.
/// </summary>
public sealed record HeadsetSettings(
    SoundMode Mode,
    EqPreset EqPreset,
    int[] CustomEq,
    Ambience Ambience,
    bool SurroundOn,
    bool MonitorOn,
    int MonitorVolume)
{
    /// <summary>Falso para dados incompletos ou fora do intervalo (ex.: arquivo editado à mão).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsValid =>
        CustomEq is { Length: Headset.EqBands }
        && CustomEq.All(g => g is >= Headset.EqMinDb and <= Headset.EqMaxDb)
        && MonitorVolume is >= 0 and <= 100
        && Enum.IsDefined(Mode) && Enum.IsDefined(EqPreset) && Enum.IsDefined(Ambience);

    /// <summary>Compara valor a valor (o record compara a lista de ganhos por referência).</summary>
    public bool SameAs(HeadsetSettings other) =>
        Mode == other.Mode && EqPreset == other.EqPreset && CustomEq.SequenceEqual(other.CustomEq)
        && Ambience == other.Ambience && SurroundOn == other.SurroundOn
        && MonitorOn == other.MonitorOn && MonitorVolume == other.MonitorVolume;
}
