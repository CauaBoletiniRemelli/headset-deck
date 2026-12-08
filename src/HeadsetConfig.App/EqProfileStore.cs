using System.IO;
using HeadsetConfig.Core;

namespace HeadsetConfig.App;

/// <summary>Predefinições de EQ do usuário, salvas em %APPDATA%\HeadsetDeck\eq-presets.json (mesmo formato da exportação).</summary>
public static class EqProfileStore
{
    private static readonly string FilePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HeadsetDeck", "eq-presets.json");

    public static List<EqProfile> Load()
    {
        try
        {
            return File.Exists(FilePath) ? EqProfileFile.Parse(File.ReadAllText(FilePath)).ToList() : [];
        }
        catch (Exception ex) when (ex is IOException or FormatException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <exception cref="IOException">Se não for possível gravar.</exception>
    public static void Save(IEnumerable<EqProfile> profiles)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, EqProfileFile.Serialize(profiles));
    }
}
