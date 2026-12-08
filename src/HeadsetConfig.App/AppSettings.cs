using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using HeadsetConfig.Core;
using Microsoft.Win32;

namespace HeadsetConfig.App;

public enum AppTheme { System, Light, Dark }

/// <summary>Preferências do usuário, salvas em %APPDATA%\HeadsetDeck\settings.json.</summary>
public sealed class AppSettings
{
    private static readonly string FilePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HeadsetDeck", "settings.json");

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>Fechar a janela deixa o app rodando na bandeja, em vez de encerrar.</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>Reaplicar <see cref="Headset"/> quando o headset é conectado (ele volta ao padrão de fábrica ao perder energia).</summary>
    public bool RestoreOnConnect { get; set; } = true;

    /// <summary>EQ personalizado no modo simples (graves, clareza…) em vez das 10 faixas.</summary>
    public bool SimpleEq { get; set; } = true;

    /// <summary>Últimas configurações escolhidas para o headset.</summary>
    public HeadsetSettings? Headset { get; set; }

    /// <summary>O aviso "o app continua na bandeja" já foi mostrado uma vez.</summary>
    public bool TrayHintShown { get; set; }

    public static AppSettings Load()
    {
        try
        {
            var settings = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new()
                : new();
            if (settings.Headset is { IsValid: false }) settings.Headset = null; // editado à mão ou de outra versão
            return settings;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new(); // arquivo corrompido ou inacessível: volta ao padrão
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Não salvar a preferência não deve derrubar o app.
        }
    }

    /// <summary>Tema que o Windows está usando para apps agora.</summary>
    public static bool IsSystemDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }
}
