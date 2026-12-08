using HeadsetConfig.Core;

public class EqProfileFileTests
{
    private static readonly int[] Bass = [6, 4, 2, 0, 0, 0, 0, 0, 0, -3];

    [Fact]
    public void Exported_file_imports_back_unchanged()
    {
        var original = new[] { new EqProfile("Graves", Bass), new EqProfile("Plano", new int[10]) };

        var parsed = EqProfileFile.Parse(EqProfileFile.Serialize(original));

        Assert.Equal(original.Select(p => p.Name), parsed.Select(p => p.Name));
        Assert.Equal(Bass, parsed[0].Gains);
    }

    [Fact]
    public void File_contains_readable_band_frequencies()
    {
        var json = EqProfileFile.Serialize([new EqProfile("Graves", Bass)]);

        Assert.Contains("\"format\": \"headset-deck-eq\"", json);
        Assert.Contains("16000", json);
    }

    [Fact]
    public void Gains_out_of_range_are_clamped()
    {
        const string json = """
            { "format": "headset-deck-eq", "version": 1,
              "presets": [ { "name": "Exagerado", "gains_db": [30, -30, 0, 0, 0, 0, 0, 0, 0, 12] } ] }
            """;

        var gains = EqProfileFile.Parse(json)[0].Gains;

        Assert.Equal(12, gains[0]);
        Assert.Equal(-12, gains[1]);
    }

    [Fact]
    public void Long_names_are_trimmed_to_the_limit()
    {
        var json = EqProfileFile.Serialize([new EqProfile(new string('a', 100), Bass)]);

        Assert.Equal(EqProfile.MaxNameLength, EqProfileFile.Parse(json)[0].Name.Length);
    }

    [Theory]
    [InlineData("isto não é json")]
    [InlineData("""{ "format": "outro-app", "version": 1, "presets": [] }""")]
    [InlineData("""{ "format": "headset-deck-eq", "version": 1 }""")]
    [InlineData("""{ "format": "headset-deck-eq", "version": 1, "presets": [ { "name": "Curta", "gains_db": [1, 2, 3] } ] }""")]
    [InlineData("""{ "format": "headset-deck-eq", "version": 1, "presets": [ { "name": "  ", "gains_db": [0,0,0,0,0,0,0,0,0,0] } ] }""")]
    public void Invalid_files_are_rejected_with_a_message(string json)
    {
        var error = Assert.Throws<FormatException>(() => EqProfileFile.Parse(json));
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    [Fact]
    public void Files_from_a_newer_version_ask_for_an_update()
    {
        const string json = """{ "format": "headset-deck-eq", "version": 99, "presets": [] }""";

        var error = Assert.Throws<FormatException>(() => EqProfileFile.Parse(json));

        Assert.Contains("versão mais nova", error.Message);
    }

    [Fact]
    public void Repeated_names_get_a_number()
    {
        string[] existing = ["Graves", "graves (2)"];

        Assert.Equal("Agudos", EqProfileFile.UniqueName("Agudos", existing));
        Assert.Equal("Graves (3)", EqProfileFile.UniqueName("Graves", existing));
    }
}
