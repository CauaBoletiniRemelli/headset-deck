using System.Text.Json;
using System.Text.Json.Serialization;
using HeadsetConfig.Core;

public class HeadsetSettingsTests
{
    private static HeadsetSettings Sample() =>
        new(SoundMode.Equalizer, EqPreset.Custom, [1, 0, 0, 0, 0, 0, 0, 0, 0, 1], Ambience.Game, false, false, 37);

    [Fact]
    public void Same_values_in_different_arrays_are_the_same()
    {
        var a = Sample();
        var b = Sample(); // outra lista de ganhos, mesmos valores

        Assert.True(a.SameAs(b));
    }

    [Fact]
    public void Any_difference_counts()
    {
        var a = Sample();

        Assert.False(a.SameAs(a with { CustomEq = [1, 0, 0, 0, 0, 0, 0, 0, 0, 2] }));
        Assert.False(a.SameAs(a with { MonitorOn = true }));
        Assert.False(a.SameAs(a with { Mode = SoundMode.None }));
    }

    [Fact]
    public void Rejects_out_of_range_data()
    {
        Assert.True(Sample().IsValid);
        Assert.False((Sample() with { CustomEq = [0, 0, 0] }).IsValid);
        Assert.False((Sample() with { CustomEq = [13, 0, 0, 0, 0, 0, 0, 0, 0, 0] }).IsValid);
        Assert.False((Sample() with { MonitorVolume = 101 }).IsValid);
        Assert.False((Sample() with { Mode = (SoundMode)9 }).IsValid);
    }

    [Fact]
    public void Round_trips_through_json_without_computed_properties()
    {
        var options = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };

        var json = JsonSerializer.Serialize(Sample(), options);
        var back = JsonSerializer.Deserialize<HeadsetSettings>(json, options)!;

        Assert.DoesNotContain(nameof(HeadsetSettings.IsValid), json);
        Assert.True(back.SameAs(Sample()));
    }
}
