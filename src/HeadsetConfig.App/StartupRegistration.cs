using Microsoft.Win32;

namespace HeadsetConfig.App;

/// <summary>
/// "Iniciar com o Windows": um valor em HKCU\...\Run, só para o usuário atual e sem pedir administrador.
/// O registro é a única fonte da verdade, então a opção também reflete o que o usuário mudar no Gerenciador de Tarefas.
/// </summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "HeadsetDeck";

    /// <summary>Argumento usado na inicialização com o Windows: abre direto na bandeja.</summary>
    public const string TrayArgument = "--tray";

    private static string Command => $"\"{Environment.ProcessPath}\" {TrayArgument}";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, Command);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// A versão portátil pode ter mudado de pasta: se o executável registrado não existe mais,
    /// aponta o registro para o atual. Um registrado que ainda existe (ex.: a versão instalada) é mantido.
    /// </summary>
    public static void RefreshPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue(ValueName) is string current && current != Command
                && !System.IO.File.Exists(ExecutableOf(current)))
                key.SetValue(ValueName, Command);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            // Sem permissão para corrigir: mantém como está.
        }
    }

    // "C:\pasta\HeadsetDeck.exe" --tray  ->  C:\pasta\HeadsetDeck.exe
    private static string ExecutableOf(string command) =>
        command.StartsWith('"') && command.IndexOf('"', 1) is var end and > 0
            ? command[1..end]
            : command.Split(' ')[0];
}
