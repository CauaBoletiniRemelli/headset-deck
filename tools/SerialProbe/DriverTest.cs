using HeadsetConfig.Core;

static class DriverTest
{
    /// <summary>Exercita o Headset contra o aparelho real. Restaura o EQ plano ao final.</summary>
    public static int Run(string portName)
    {
        using var transport = new SerialTransport(portName);
        transport.Open();
        using var headset = new Headset(transport);

        void Dump(string title)
        {
            Thread.Sleep(600);
            Console.WriteLine($"[{title}] modo={headset.Mode} preset={headset.EqPreset} eq=[{string.Join(",", headset.CustomEq)}] " +
                              $"ambiente={headset.Ambience} surround={headset.SurroundOn} retorno={headset.MonitorOn}/{headset.MonitorVolume} " +
                              $"bateria={headset.BatteryPercent}%{(headset.IsCharging ? " carregando" : "")} firmware={headset.Layout}");
        }

        headset.RequestState();
        Dump("inicial");
        headset.SetCustomEq([3, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        Dump("eq +3 em 32Hz");
        headset.SetCustomEq(new int[Headset.EqBands]);
        Dump("eq restaurado");
        return 0;
    }
}
