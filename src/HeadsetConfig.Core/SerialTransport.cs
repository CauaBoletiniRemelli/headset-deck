using System.IO.Ports;

namespace HeadsetConfig.Core;

/// <summary>Canal bruto de bytes com a interface serial (CDC) do headset.</summary>
public sealed class SerialTransport : IDisposable
{
    private readonly SerialPort _port;

    public event EventHandler<byte[]>? Received;

    public string PortName => _port.PortName;
    public bool IsOpen => _port.IsOpen;

    public SerialTransport(string portName, int baudRate = 115200)
    {
        // Em USB CDC o baud rate é ignorado pelo dispositivo, mas o Windows exige um valor.
        _port = new SerialPort(portName, baudRate) { DtrEnable = true, RtsEnable = true, ReadTimeout = 500, WriteTimeout = 500 };
        _port.DataReceived += OnData;
    }

    /// <summary>Abre a porta. Falha se outro programa (ex.: o app original) estiver usando.</summary>
    public void Open() => _port.Open();

    public void Send(ReadOnlySpan<byte> data) => _port.BaseStream.Write(data);

    private void OnData(object sender, SerialDataReceivedEventArgs e)
    {
        var count = _port.BytesToRead;
        if (count <= 0) return;
        var buffer = new byte[count];
        var read = _port.Read(buffer, 0, count);
        Received?.Invoke(this, read == count ? buffer : buffer[..read]);
    }

    public void Dispose()
    {
        _port.DataReceived -= OnData;
        if (_port.IsOpen) _port.Close();
        _port.Dispose();
    }
}
