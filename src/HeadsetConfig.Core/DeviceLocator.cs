using System.IO.Ports;
using Microsoft.Win32;

namespace HeadsetConfig.Core;

/// <summary>Um modelo de headset conhecido (pelo ID USB).</summary>
/// <param name="Tested">True se já foi confirmado num aparelho real.</param>
public sealed record SupportedModel(string VendorId, string ProductId, bool Tested)
{
    public string UsbId => $"{VendorId}:{ProductId}";
}

/// <summary>Headset encontrado no computador.</summary>
/// <param name="ContainerId">Identificador que o Windows dá a todas as partes do mesmo aparelho físico.</param>
public sealed record DetectedHeadset(SupportedModel Model, string PortName, Guid? ContainerId);

/// <summary>Procura headsets compatíveis e a porta COM da interface serial de controle.</summary>
public static class DeviceLocator
{
    /// <summary>
    /// IDs USB que usam o mesmo protocolo de controle.
    /// Para adicionar um modelo, veja "Contribuindo" no README.
    /// </summary>
    public static readonly IReadOnlyList<SupportedModel> Models =
    [
        new("373B", "11CB", Tested: true),   // H2015 Pro
        new("373B", "11CA", Tested: false),
        new("373B", "1203", Tested: false),
        new("373B", "1204", Tested: false),
        new("3206", "0861", Tested: false),
        new("3206", "0871", Tested: false),
        new("3206", "0881", Tested: false),
    ];

    private const string UsbEnum = @"SYSTEM\CurrentControlSet\Enum\USB";

    /// <summary>Retorna o primeiro headset compatível conectado, ou null.</summary>
    public static DetectedHeadset? Find() => FindAll().FirstOrDefault();

    public static IEnumerable<DetectedHeadset> FindAll()
    {
        // O registro guarda também aparelhos já desconectados; a porta COM existir indica que está presente.
        var presentPorts = new HashSet<string>(SerialPort.GetPortNames(), StringComparer.OrdinalIgnoreCase);
        using var usb = Registry.LocalMachine.OpenSubKey(UsbEnum);
        if (usb is null) yield break;
        var keys = usb.GetSubKeyNames();

        foreach (var model in Models)
        {
            var prefix = $"VID_{model.VendorId}&PID_{model.ProductId}";
            // Aparelho composto: uma chave por interface (…&MI_05). Simples: a chave é o próprio prefixo.
            foreach (var key in keys.Where(k => k.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                                             || k.StartsWith(prefix + "&", StringComparison.OrdinalIgnoreCase)))
            {
                using var device = usb.OpenSubKey(key);
                if (device is null) continue;
                foreach (var instance in device.GetSubKeyNames())
                {
                    using var node = device.OpenSubKey(instance);
                    using var parameters = node?.OpenSubKey("Device Parameters");
                    if (parameters?.GetValue("PortName") is not string port || !presentPorts.Contains(port)) continue;
                    yield return new DetectedHeadset(model, port, ParseGuid(node!.GetValue("ContainerID")));
                }
            }
        }
    }

    /// <summary>ContainerID de um endpoint de áudio (ID no formato do MMDevice).</summary>
    public static Guid? GetAudioEndpointContainer(string endpointId)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\SWD\MMDEVAPI\{endpointId}");
        return ParseGuid(key?.GetValue("ContainerID"));
    }

    private static Guid? ParseGuid(object? value) => Guid.TryParse(value as string, out var g) ? g : null;
}
