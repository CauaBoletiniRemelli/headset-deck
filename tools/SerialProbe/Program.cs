// SerialProbe: ferramenta de investigação do protocolo do headset.
//
//   dotnet run --project tools/SerialProbe -- status [COMx]   lê o estado de todos os módulos (só leitura)
//   dotnet run --project tools/SerialProbe -- raw [COMx]      console: mostra quadros recebidos, envia hex digitado
//
// Feche o app original antes: só um programa pode usar a porta por vez.

using HeadsetConfig.Core;

var mode = args.FirstOrDefault() ?? "status";
var detected = DeviceLocator.Find();
var portName = args.Skip(1).FirstOrDefault() ?? detected?.PortName;
if (detected is not null)
    Console.WriteLine($"Headset {detected.Model.UsbId} ({(detected.Model.Tested ? "testado" : "não testado")}) em {detected.PortName}");
if (portName is null)
{
    Console.Error.WriteLine("Headset não encontrado. Conecte-o ou informe a porta (ex.: status COM9).");
    return 1;
}

using var transport = new SerialTransport(portName);
var assembler = new FrameAssembler();
transport.Received += (_, data) =>
{
    foreach (var packet in assembler.Push(data))
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} <- {packet}");
};

try { transport.Open(); }
catch (UnauthorizedAccessException)
{
    Console.Error.WriteLine($"{portName} está em uso por outro programa (o app original do fabricante ou o próprio Configurador). Feche-o e tente de novo.");
    return 2;
}
Console.WriteLine($"Conectado em {portName}.");

void Send(Packet p)
{
    Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} -> {p}");
    transport.Send(p.Encode());
    Thread.Sleep(150);
}

if (mode == "driver")
{
    transport.Dispose();
    return DriverTest.Run(portName);
}

if (mode == "status")
{
    var variant = args.Skip(2).FirstOrDefault() ?? "none";
    Console.WriteLine($"Handshake: {variant}");
    if (variant == "random")
        Send(new Packet(Module.System, 1, Random.Shared.GetItems<byte>(new byte[256].Select((_, i) => (byte)i).ToArray(), 32)));
    if (variant is "random" or "result")
        Send(new Packet(Module.System, 2, [0, 0]));

    foreach (var module in new[] { Module.Speaker, Module.Microphone, Module.Equalizer, Module.Effect, Module.Surround })
        Send(Packet.Read(module));
    Send(new Packet(Module.System, 3, [0]));   // bateria
    Thread.Sleep(1500);
    return 0;
}

Console.WriteLine("Digite um quadro em hex (sem o byte de tamanho: módulo subcomando parâmetros, ex.: 03 00 01 00). Linha vazia sai.");
while (Console.ReadLine() is { Length: > 0 } line)
{
    try
    {
        var bytes = Convert.FromHexString(line.Replace(" ", ""));
        Send(new Packet((Module)bytes[0], bytes[1], bytes[2..]));
    }
    catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException) { Console.WriteLine("Entrada inválida."); }
}
return 0;
