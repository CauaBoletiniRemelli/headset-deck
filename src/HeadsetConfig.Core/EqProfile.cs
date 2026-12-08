using System.Text.Json;
using System.Text.Json.Serialization;

namespace HeadsetConfig.Core;

/// <summary>Predefinição de EQ criada pelo usuário: um nome e o ganho de cada faixa.</summary>
public sealed record EqProfile(string Name, int[] Gains)
{
    public const int MaxNameLength = 40;

    public override string ToString() => Name;
}

/// <summary>
/// Formato de arquivo das predefinições (exportação, importação e armazenamento local):
/// <code>
/// { "format": "headset-deck-eq", "version": 1, "bands_hz": [32, …, 16000],
///   "presets": [ { "name": "Graves", "gains_db": [6, 4, 2, 0, 0, 0, 0, 0, 0, 0] } ] }
/// </code>
/// </summary>
public static class EqProfileFile
{
    public const string Format = "headset-deck-eq";
    public const int Version = 1;
    public const string Extension = ".json";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string Serialize(IEnumerable<EqProfile> profiles) => JsonSerializer.Serialize(new FileDto
    {
        Format = Format,
        Version = Version,
        BandsHz = Headset.EqFrequencies,
        Presets = profiles.Select(p => new PresetDto { Name = p.Name, GainsDb = p.Gains }).ToList(),
    }, Options);

    /// <summary>Lê e valida um arquivo. Ganhos fora da faixa são ajustados para −12…+12 dB.</summary>
    /// <exception cref="FormatException">Com uma mensagem pronta para mostrar ao usuário.</exception>
    public static IReadOnlyList<EqProfile> Parse(string json)
    {
        FileDto? file;
        try { file = JsonSerializer.Deserialize<FileDto>(json, Options); }
        catch (JsonException) { throw new FormatException("O arquivo não é uma predefinição de EQ válida."); }

        if (file?.Format != Format || file.Presets is null)
            throw new FormatException("O arquivo não é uma predefinição de EQ do Headset Deck.");
        if (file.Version > Version)
            throw new FormatException("O arquivo foi criado por uma versão mais nova do Headset Deck. Atualize o app para importá-lo.");

        var result = new List<EqProfile>();
        foreach (var preset in file.Presets)
        {
            var name = preset.Name?.Trim();
            if (string.IsNullOrEmpty(name) || preset.GainsDb is not { Length: Headset.EqBands })
                throw new FormatException($"Uma das predefinições do arquivo está incompleta (são necessárias {Headset.EqBands} faixas e um nome).");
            if (name.Length > EqProfile.MaxNameLength) name = name[..EqProfile.MaxNameLength];
            result.Add(new EqProfile(name, preset.GainsDb.Select(g => Math.Clamp(g, Headset.EqMinDb, Headset.EqMaxDb)).ToArray()));
        }
        return result;
    }

    /// <summary>Devolve <paramref name="name"/> ou, se já existir, "nome (2)", "nome (3)"…</summary>
    public static string UniqueName(string name, IEnumerable<string> existing)
    {
        var taken = new HashSet<string>(existing, StringComparer.CurrentCultureIgnoreCase);
        if (!taken.Contains(name)) return name;
        for (var i = 2; ; i++)
            if (!taken.Contains($"{name} ({i})")) return $"{name} ({i})";
    }

    private sealed class FileDto
    {
        [JsonPropertyName("format")] public string? Format { get; set; }
        [JsonPropertyName("version")] public int Version { get; set; }
        [JsonPropertyName("bands_hz")] public int[]? BandsHz { get; set; }
        [JsonPropertyName("presets")] public List<PresetDto>? Presets { get; set; }
    }

    private sealed class PresetDto
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("gains_db")] public int[]? GainsDb { get; set; }
    }
}
