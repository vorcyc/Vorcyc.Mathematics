using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing;

public static partial class Scale
{
    /// <summary>
    /// Converts a magnitude to a decibel level: 20 log10(value / valueReference + epsilon).
    /// </summary>
    /// <param name="value">Magnitude.</param>
    /// <param name="valueReference">Reference magnitude.</param>
    public static T ToDecibel<T>(T value, T valueReference)
        where T : struct, IFloatingPointIeee754<T>
    {
        return T.CreateChecked(20) * T.Log10(value / valueReference + T.Epsilon);
    }

    /// <summary>
    /// Converts a magnitude to a decibel level without a reference: 20 log10(value).
    /// </summary>
    /// <param name="value">Magnitude.</param>
    public static T ToDecibel<T>(T value)
        where T : struct, IFloatingPointIeee754<T>
    {
        return T.CreateChecked(20) * T.Log10(value);
    }

    /// <summary>
    /// Converts power to a decibel level: 10 log10(value / reference + epsilon).
    /// </summary>
    /// <param name="value">Power.</param>
    /// <param name="valueReference">Reference power. Null uses 1.</param>
    public static T ToDecibelPower<T>(T value, T? valueReference = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var refValue = valueReference is null ? T.One : valueReference.Value;
        return T.CreateChecked(10) * T.Log10(value / refValue + T.Epsilon);
    }

    /// <summary>
    /// Converts a decibel level to a magnitude: reference * 10^(level / 20).
    /// </summary>
    /// <param name="level">Decibel level.</param>
    /// <param name="valueReference">Reference magnitude.</param>
    public static T FromDecibel<T>(T level, T valueReference)
        where T : struct, IFloatingPointIeee754<T>
    {
        return valueReference * T.Pow(T.CreateChecked(10), level / T.CreateChecked(20));
    }

    /// <summary>
    /// Converts a decibel level to a magnitude with reference 1: 10^(level / 20).
    /// </summary>
    /// <param name="level">Decibel level.</param>
    public static T FromDecibel<T>(T level)
        where T : struct, IFloatingPointIeee754<T>
    {
        return T.Pow(T.CreateChecked(10), level / T.CreateChecked(20));
    }

    /// <summary>
    /// Converts a decibel level to power: reference * 10^(level / 10).
    /// </summary>
    /// <param name="level">Decibel level.</param>
    /// <param name="valueReference">Reference power. Null uses 1.</param>
    public static T FromDecibelPower<T>(T level, T? valueReference = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var refValue = valueReference is null ? T.One : valueReference.Value;
        return refValue * T.Pow(T.CreateChecked(10), level / T.CreateChecked(10));
    }

    /// <summary>
    /// Converts hertz to mel frequency: 1127 ln(herz / 700 + 1).
    /// </summary>
    public static T HerzToMel<T>(T herz)
        where T : struct, IFloatingPointIeee754<T>
    {
        return T.CreateChecked(1127) * T.Log(herz / T.CreateChecked(700) + T.One); // 实际上应该是1127.01048，但HTK和Kaldi似乎使用1127
    }

    /// <summary>
    /// Converts a mel frequency back to hertz.
    /// </summary>
    public static T MelToHerz<T>(T mel)
        where T : struct, IFloatingPointIeee754<T>
    {
        return (T.Exp(mel / T.CreateChecked(1127)) - T.One) * T.CreateChecked(700);
    }

    /// <summary>
    /// Converts hertz to mel with the Slaney scale: linear below 1000 Hz with a slope of 200/3, and logarithmic above it.
    /// </summary>
    public static T HerzToMelSlaney<T>(T herz)
        where T : struct, IFloatingPointIeee754<T>
    {
        T minHerz = T.Zero;
        T sp = T.CreateChecked(200) / T.CreateChecked(3);
        T minLogHerz = T.CreateChecked(1000);
        T minLogMel = (minLogHerz - minHerz) / sp;
        var logStep = T.Log(T.CreateChecked(6.4)) / T.CreateChecked(27);
        return herz < minLogHerz ? (herz - minHerz) / sp : minLogMel + T.Log(herz / minLogHerz) / logStep;
    }

    /// <summary>
    /// Converts a Slaney mel value back to hertz.
    /// </summary>
    public static T MelToHerzSlaney<T>(T mel)
        where T : struct, IFloatingPointIeee754<T>
    {
        T minHerz = T.Zero;
        T sp = T.CreateChecked(200.0 / 3);
        T minLogHerz = T.CreateChecked(1000);
        T minLogMel = (minLogHerz - minHerz) / sp;

        var logStep = T.Log(T.CreateChecked(6.4)) / T.CreateChecked(27);

        return mel < minLogMel ? minHerz + sp * mel : minLogHerz * T.Exp(logStep * (mel - minLogMel));
    }

    /// <summary>
    /// Converts hertz to bark with the Traunmuller (1990) formula: 26.81 herz / (1960 + herz) - 0.53.
    /// </summary>
    public static T HerzToBark<T>(T herz)
        where T : struct, IFloatingPointIeee754<T>
    {
        return (T.CreateChecked(26.81) * herz) / (T.CreateChecked(1960) + herz) - T.CreateChecked(0.53);
    }

    /// <summary>
    /// Converts a Traunmuller (1990) bark value back to hertz.
    /// </summary>
    public static T BarkToHerz<T>(T bark)
        where T : struct, IFloatingPointIeee754<T>
    {
        return T.CreateChecked(1960) / (T.CreateChecked(26.81) / (bark + T.CreateChecked(0.53)) - T.One);
    }

    /// <summary>
    /// Converts hertz to bark with the Wang (1992) formula used by Slaney's auditory toolbox: 6 asinh(herz / 600).
    /// </summary>
    public static T HerzToBarkSlaney<T>(T herz)
        where T : struct, IFloatingPointIeee754<T>
    {
        return T.CreateChecked(6) * VMath.Asinh(herz / T.CreateChecked(600));
    }

    /// <summary>
    /// Converts a Wang bark value back to hertz: 600 sinh(bark / 6).
    /// </summary>
    public static T BarkToHerzSlaney<T>(T bark)
        where T : struct, IFloatingPointIeee754<T>
    {
        return T.CreateChecked(600) * T.Sinh(bark / T.CreateChecked(6));
    }

    /// <summary>
    /// Converts hertz to the ERB-rate scale.
    /// </summary>
    public static T HerzToErb<T>(T herz)
        where T : struct, IFloatingPointIeee754<T>
    {
        return T.CreateChecked(9.26449) * T.Log(T.One + herz) / T.CreateChecked(24.7 * 9.26449);
    }

    /// <summary>
    /// Converts an ERB-rate value back to hertz.
    /// </summary>
    public static T ErbToHerz<T>(T erb)
        where T : struct, IFloatingPointIeee754<T>
    {
        return (T.Exp(erb / T.CreateChecked(9.26449)) - T.One) * T.CreateChecked(24.7 * 9.26449);
    }

    /// <summary>
    /// Converts hertz to octaves for a librosa-style chroma filter bank. A440 is shifted by tuning / binsPerOctave, and the result is log2(16 * herz / A440).
    /// </summary>
    public static T HerzToOctave<T>(T herz, T tuning = default, int binsPerOctave = 12)
        where T : struct, IFloatingPointIeee754<T>
    {
        var a440 = T.CreateChecked(440.0) * T.Pow(T.CreateChecked(2.0), tuning / T.CreateChecked(binsPerOctave));

        return T.Log(T.CreateChecked(16) * herz / a440, T.CreateChecked(2));
    }

    /// <summary>
    /// Returns A, B, or C frequency weighting in decibels. Any weightingType other than B or C selects A-weighting.
    /// </summary>
    /// <param name="frequency">Frequency in hertz.</param>
    /// <param name="weightingType">Weighting name. "B" and "C" select those curves; every other value selects A-weighting.</param>
    public static T LoudnessWeighting<T>(T frequency, string weightingType = "A")
        where T : struct, IFloatingPointIeee754<T>
    {
        var level2 = frequency * frequency;

        switch (weightingType.ToUpper())
        {
            case "B":
                {
                    var r = (level2 * frequency * T.CreateChecked(148693636)) /
                             (
                                (level2 + T.CreateChecked(424.36)) *
                                 T.Sqrt(level2 + T.CreateChecked(25122.25)) *
                                (level2 + T.CreateChecked(148693636))
                             );
                    return T.CreateChecked(20) * T.Log10(r) + T.CreateChecked(0.17);
                }

            case "C":
                {
                    var r = (level2 * T.CreateChecked(148693636)) /
                             (
                                 (level2 + T.CreateChecked(424.36)) *
                                 (level2 + T.CreateChecked(148693636))
                             );
                    return T.CreateChecked(20) * T.Log10(r) + T.CreateChecked(0.06);
                }

            default:
                {
                    var r = (level2 * level2 * T.CreateChecked(148693636)) /
                             (
                                 (level2 + T.CreateChecked(424.36)) *
                                  T.Sqrt((level2 + T.CreateChecked(11599.29)) * (level2 + T.CreateChecked(544496.41))) *
                                 (level2 + T.CreateChecked(148693636))
                             );
                    return T.CreateChecked(20) * T.Log10(r) + T.CreateChecked(2.0);
                }
        }
    }
}
