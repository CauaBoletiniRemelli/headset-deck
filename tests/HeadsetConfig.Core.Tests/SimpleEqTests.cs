using HeadsetConfig.Core;

public class SimpleEqTests
{
    [Fact]
    public void All_zero_is_flat()
    {
        Assert.All(SimpleEq.Compose([0, 0, 0, 0]), g => Assert.Equal(0, g));
    }

    [Fact]
    public void Bass_only_moves_low_bands()
    {
        var gains = SimpleEq.Compose([4, 0, 0, 0]);

        Assert.Equal(4, gains[0]);
        Assert.Equal(4, gains[1]);
        Assert.All(gains[4..], g => Assert.Equal(0, g));
    }

    [Fact]
    public void Extremes_stay_within_headset_range()
    {
        Assert.All(SimpleEq.Compose([6, 6, 6, 6]), g => Assert.InRange(g, Headset.EqMinDb, Headset.EqMaxDb));
        Assert.All(SimpleEq.Compose([-6, -6, -6, -6]), g => Assert.InRange(g, Headset.EqMinDb, Headset.EqMaxDb));
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(5, -2, 3, 1)]
    [InlineData(-6, 6, -3, 2)]
    public void Estimate_recovers_composed_values(int bass, int body, int clarity, int brilliance)
    {
        int[] values = [bass, body, clarity, brilliance];

        Assert.Equal(values, SimpleEq.Estimate(SimpleEq.Compose(values)));
    }

    [Fact]
    public void Estimate_of_extreme_curve_is_clamped()
    {
        var values = SimpleEq.Estimate([12, 12, 12, 12, 12, 12, 12, 12, 12, 12]);

        Assert.All(values, v => Assert.InRange(v, SimpleEq.Min, SimpleEq.Max));
    }
}
