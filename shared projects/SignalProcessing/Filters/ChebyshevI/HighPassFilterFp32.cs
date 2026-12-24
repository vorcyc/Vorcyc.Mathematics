using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.ChebyshevI;

/// <summary>
/// Represents highpass Chebyshev-I filter.
/// </summary>
public class HighPassFilterFp32 : ZiFilterFp32
{
    /// <summary>
    /// Gets cutoff frequency.
    /// </summary>
    public float Frequency { get; private set; }

    /// <summary>
    /// Gets ripple (in dB).
    /// </summary>
    public float Ripple { get; private set; }

    /// <summary>
    /// Gets filter order.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs <see cref="HighPassFilterFp32"/> of given <paramref name="order"/> with given cutoff <paramref name="frequency"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="order">Filter order, at least 1</param>
    /// <param name="ripple">Ripple (in dB)</param>
    public HighPassFilterFp32(float frequency, int order, float ripple = 0.1f) : base(MakeTf(frequency, order, ripple))
    {
        Frequency = frequency;
        Ripple = ripple;
    }

    /// <summary>
    /// Generates transfer function.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="order">Filter order, at least 1</param>
    /// <param name="ripple">Ripple (in dB)</param>
    private static TransferFunctionFp32 MakeTf(float frequency, int order, float ripple = 0.1f)
    {
        var transfer = DesignFilter.IirHpTf(frequency, PrototypeChebyshevI.Poles(order, ripple));
        DesignFilter.ApplyEvenOrderPassbandPeak(transfer, order, ripple);
        return transfer;
    }

    /// <summary>
    /// Changes filter coefficients online (preserving the state of the filter).
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="ripple">Ripple (in dB)</param>
    public void Change(float frequency, float ripple = 0.1f)
    {
        Change(MakeTf(frequency, _a.Length - 1, ripple));

        Frequency = frequency;
        Ripple = ripple;
    }
}
