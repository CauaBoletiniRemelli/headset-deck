using System.Diagnostics;
using System.IO;

namespace HeadsetConfig.App;

/// <summary>Registro de diagnóstico, só nas compilações de desenvolvimento: %LOCALAPPDATA%\HeadsetDeck\debug.log.</summary>
public static class DebugLog
{
    [Conditional("DEBUG")]
    public static void Write(string message)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HeadsetDeck");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "debug.log"), $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch (IOException) { }
    }
}
