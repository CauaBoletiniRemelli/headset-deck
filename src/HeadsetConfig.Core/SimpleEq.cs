namespace HeadsetConfig.Core;

/// <summary>
/// Equalizador simplificado para quem não conhece frequências: poucos controles com nomes do dia a dia
/// (graves, corpo, clareza, brilho), cada um movendo um grupo de faixas do EQ de 10 bandas.
/// </summary>
public static class SimpleEq
{
    public const int Min = -6;
    public const int Max = 6;

    public sealed record Control(string Name, string Description, double[] Weights);

    /// <summary>Peso de cada controle em cada faixa (32 Hz … 16 kHz). Valor 1 move a faixa 1 dB por passo.</summary>
    public static readonly IReadOnlyList<Control> Controls =
    [
        new("Graves", "Batidas, explosões e baixo. Aumente para mais impacto.",
            [1.0, 1.0, 0.7, 0.3, 0, 0, 0, 0, 0, 0]),
        new("Corpo", "Calor e preenchimento do som. Diminua se soar abafado ou embolado.",
            [0, 0, 0, 0.6, 1.0, 0.6, 0, 0, 0, 0]),
        new("Clareza", "Vozes e diálogos mais nítidos. Ajuda a ouvir passos em jogos.",
            [0, 0, 0, 0, 0, 0.3, 1.0, 0.8, 0, 0]),
        new("Brilho", "Detalhes e agudos, como pratos e chiados. Diminua se cansar o ouvido.",
            [0, 0, 0, 0, 0, 0, 0, 0.3, 0.8, 1.0]),
    ];

    /// <summary>Ganhos das 10 faixas (dB) para os valores dos controles.</summary>
    public static int[] Compose(IReadOnlyList<int> values)
    {
        if (values.Count != Controls.Count) throw new ArgumentException($"São {Controls.Count} controles.", nameof(values));
        var gains = new int[Headset.EqBands];
        for (var band = 0; band < gains.Length; band++)
        {
            var sum = 0.0;
            for (var c = 0; c < Controls.Count; c++) sum += values[c] * Controls[c].Weights[band];
            gains[band] = Math.Clamp((int)Math.Round(sum, MidpointRounding.AwayFromZero), Headset.EqMinDb, Headset.EqMaxDb);
        }
        return gains;
    }

    /// <summary>
    /// Valores dos controles que mais se aproximam dos ganhos informados (mínimos quadrados),
    /// para mostrar algo coerente quando as faixas foram ajustadas uma a uma.
    /// </summary>
    public static int[] Estimate(IReadOnlyList<int> gains)
    {
        if (gains.Count != Headset.EqBands) throw new ArgumentException($"São {Headset.EqBands} bandas.", nameof(gains));
        var n = Controls.Count;
        // Equações normais: (WᵀW) x = Wᵀg, resolvidas por eliminação de Gauss.
        var m = new double[n, n + 1];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
                for (var b = 0; b < gains.Count; b++) m[i, j] += Controls[i].Weights[b] * Controls[j].Weights[b];
            for (var b = 0; b < gains.Count; b++) m[i, n] += Controls[i].Weights[b] * gains[b];
        }
        for (var col = 0; col < n; col++)
        {
            var pivot = col;
            for (var r = col + 1; r < n; r++) if (Math.Abs(m[r, col]) > Math.Abs(m[pivot, col])) pivot = r;
            for (var k = 0; k <= n; k++) (m[col, k], m[pivot, k]) = (m[pivot, k], m[col, k]);
            for (var r = 0; r < n; r++)
            {
                if (r == col) continue;
                var f = m[r, col] / m[col, col];
                for (var k = col; k <= n; k++) m[r, k] -= f * m[col, k];
            }
        }
        var result = new int[n];
        for (var i = 0; i < n; i++)
            result[i] = Math.Clamp((int)Math.Round(m[i, n] / m[i, i], MidpointRounding.AwayFromZero), Min, Max);
        return result;
    }
}
