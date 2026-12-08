using HeadsetConfig.Core;

public class PacketTests
{
    [Fact]
    public void Encodes_a_64_byte_frame_with_length_module_and_command()
    {
        var frame = new Packet(Module.Microphone, Packet.SetAll, [0x00, 0x64, 0x01, 0x5A]).Encode();

        Assert.Equal(Packet.Size, frame.Length);
        Assert.Equal(new byte[] { 0x06, 0x02, 0x20, 0x00, 0x64, 0x01, 0x5A }, frame[..7]);
        Assert.All(frame[7..], b => Assert.Equal(0, b));
    }

    [Fact]
    public void Decodes_what_it_encodes()
    {
        var packet = new Packet(Module.Equalizer, Packet.GetAll, [1, 5, 0xFD, 3]);

        var decoded = Packet.Decode(packet.Encode());

        Assert.Equal(packet.Module, decoded.Module);
        Assert.Equal(packet.Command, decoded.Command);
        Assert.Equal(packet.Parameters, decoded.Parameters);
    }

    [Fact]
    public void Notification_bit_is_separated_from_the_command()
    {
        var packet = Packet.Decode(new Packet(Module.Surround, 0xA1, [1]).Encode());

        Assert.True(packet.IsNotification);
        Assert.Equal(0x21, packet.BaseCommand);
    }

    [Fact]
    public void Assembler_joins_frames_split_across_reads()
    {
        var a = new Packet(Module.System, 0x03, [0x00, 0x28]).Encode();
        var b = new Packet(Module.Effect, Packet.GetAll, [0x01, 0x02]).Encode();
        var stream = a.Concat(b).ToArray();
        var assembler = new FrameAssembler();

        var first = assembler.Push(stream[..40]).ToList();
        var rest = assembler.Push(stream[40..]).ToList();

        Assert.Empty(first);
        Assert.Equal([Module.System, Module.Effect], rest.Select(p => p.Module));
        Assert.Equal(0x28, rest[0].Parameters[1]);
    }
}
