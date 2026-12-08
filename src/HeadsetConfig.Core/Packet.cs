namespace HeadsetConfig.Core;

/// <summary>Módulo de destino de um pacote (segundo byte do quadro).</summary>
public enum Module : byte
{
    System = 0,
    Speaker = 1,
    Microphone = 2,
    Equalizer = 3,
    Effect = 4,
    Surround = 5,
}

/// <summary>
/// Quadro de 64 bytes trocado com o headset:
/// <c>[tamanho] [módulo] [subcomando] [parâmetros…] [zeros até 64]</c>,
/// onde <c>tamanho = parâmetros + 2</c>.
/// No sentido headset → PC, o bit 0x80 do subcomando marca uma notificação/confirmação.
/// </summary>
public readonly record struct Packet(Module Module, byte Command, byte[] Parameters)
{
    public const int Size = 64;
    public const int MaxParameters = Size - 3;

    /// <summary>Subcomando "ler tudo" (vale para todos os módulos exceto System).</summary>
    public const byte GetAll = 0x00;
    /// <summary>Subcomando "gravar tudo".</summary>
    public const byte SetAll = 0x20;

    public bool IsNotification => (Command & 0x80) != 0;
    public byte BaseCommand => (byte)(Command & 0x7F);

    public byte[] Encode()
    {
        if (Parameters.Length > MaxParameters)
            throw new ArgumentException($"No máximo {MaxParameters} bytes de parâmetro por pacote.");
        var frame = new byte[Size];
        frame[0] = (byte)(Parameters.Length + 2);
        frame[1] = (byte)Module;
        frame[2] = Command;
        Parameters.CopyTo(frame, 3);
        return frame;
    }

    public static Packet Decode(ReadOnlySpan<byte> frame)
    {
        var length = Math.Clamp(frame[0] - 2, 0, MaxParameters);
        return new Packet((Module)frame[1], frame[2], frame.Slice(3, length).ToArray());
    }

    /// <summary>Pedido de leitura completa de um módulo.</summary>
    public static Packet Read(Module module) => new(module, GetAll, [1, 0]);

    public override string ToString() =>
        $"{Module}/{(IsNotification ? "notif " : "")}0x{BaseCommand:X2} [{Parameters.Length}] {Convert.ToHexString(Parameters)}";
}

/// <summary>Junta os bytes recebidos em quadros completos de 64 bytes.</summary>
public sealed class FrameAssembler
{
    private readonly List<byte> _buffer = [];

    public IEnumerable<Packet> Push(byte[] data)
    {
        _buffer.AddRange(data);
        while (_buffer.Count >= Packet.Size)
        {
            var frame = _buffer.GetRange(0, Packet.Size).ToArray();
            _buffer.RemoveRange(0, Packet.Size);
            yield return Packet.Decode(frame);
        }
    }
}
