using System.Runtime.InteropServices;

namespace HeadsetConfig.App;

/// <summary>
/// Pede ao Windows para avisar uma janela (WM_DEVICECHANGE) sempre que qualquer aparelho entra ou sai.
/// Sem isso, a janela só recebe o aviso genérico, que não chega com garantia a janelas escondidas,
/// como a do app quando está só na bandeja.
/// </summary>
public sealed class DeviceNotifications : IDisposable
{
    private const int DBT_DEVTYP_DEVICEINTERFACE = 5;
    private const int DEVICE_NOTIFY_WINDOW_HANDLE = 0;
    private const int DEVICE_NOTIFY_ALL_INTERFACE_CLASSES = 4;

    private IntPtr _handle;

    public DeviceNotifications(IntPtr window)
    {
        var filter = new DevBroadcastDeviceInterface
        {
            Size = Marshal.SizeOf<DevBroadcastDeviceInterface>(),
            DeviceType = DBT_DEVTYP_DEVICEINTERFACE,
        };
        _handle = RegisterDeviceNotification(window, ref filter, DEVICE_NOTIFY_WINDOW_HANDLE | DEVICE_NOTIFY_ALL_INTERFACE_CLASSES);
    }

    public const int DeviceArrival = 0x8000;
    public const int DeviceRemoveComplete = 0x8004;

    /// <summary>
    /// Caminho do aparelho num aviso de chegada/saída (ex.: \\?\USB#VID_373B&amp;PID_11CB&amp;MI_05#...),
    /// ou null se o aviso não for de uma interface de aparelho.
    /// </summary>
    public static string? InterfacePath(IntPtr lParam)
    {
        if (lParam == IntPtr.Zero || Marshal.ReadInt32(lParam, 4) != DBT_DEVTYP_DEVICEINTERFACE) return null;
        return Marshal.PtrToStringUni(lParam + Marshal.OffsetOf<DevBroadcastDeviceInterface>(nameof(DevBroadcastDeviceInterface.Name)));
    }

    public void Dispose()
    {
        if (_handle == IntPtr.Zero) return;
        UnregisterDeviceNotification(_handle);
        _handle = IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevBroadcastDeviceInterface
    {
        public int Size;
        public int DeviceType;
        public int Reserved;
        public Guid ClassGuid;
        public char Name;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterDeviceNotification(IntPtr recipient, ref DevBroadcastDeviceInterface filter, int flags);

    [DllImport("user32.dll")]
    private static extern bool UnregisterDeviceNotification(IntPtr handle);
}
