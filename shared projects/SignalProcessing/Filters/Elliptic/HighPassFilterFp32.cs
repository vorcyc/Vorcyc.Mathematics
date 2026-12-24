using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Elliptic;

/// <summary>
/// Represents highpass elliptic filter.
/// </summary>
public class HighPassFilterFp32 : ZiFilterFp32
{
    /// <summary>
    /// Gets cutoff frequency.
    /// </summary>
    public float Frequency { get; private set; }

    /// <summary>
    /// Gets passband ripple (in dB).
    /// </summary>
    public float RipplePassband { get; private set; }

    /// <summary>
    /// Gets stopband ripple (in dB).
    /// </summary>
    public float RippleStopband { get; private set; }

    /// <summary>
    /// Gets filter order.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs <see cref="HighPassFilterFp32"/> of given <paramref name="order"/> with given cutoff <paramref name="frequency"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="order">Filter order, at least 1</param>
    /// <param name="ripplePass">Passband ripple (in dB)</param>
    /// <param name="rippleStop">Stopband ripple (in dB)</param>
    public HighPassFilterFp32(float frequency, int order, float ripplePass = 1f, float rippleStop = 20f) :
        base(MakeTf(frequency, order, ripplePass, rippleStop))
    {
        Frequency = frequency;
        RipplePassband = ripplePass;
        RippleStopband = rippleStop;
    }

    /// <summary>
    /// Generates transfer function.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="order">Filter order, at least 1</param>
    /// <param name="ripplePass">Passband ripple (in dB)</param>
    /// <param name="rippleStop">Stopband ripple (in dB)</param>
    private static TransferFunctionFp32 MakeTf(float frequency, int order, float ripplePass = 1f, float rippleStop = 20f)
    {
        var transfer = DesignFilter.IirHpTf(frequency,
                                    PrototypeElliptic.Poles(order, ripplePass, rippleStop),
                                    PrototypeElliptic.Zeros(order, ripplePass, rippleStop));
        DesignFilter.ApplyEvenOrderPassbandPeak(transfer, order, ripplePass);
        return transfer;
    }

    /// <summary>
    /// Changes filter coefficients online (preserving the state of the filter).
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="ripplePass">Passband ripple (in dB)</param>
    /// <param name="rippleStop">Stopband ripple (in dB)</param>
    public void Change(float frequency, float ripplePass = 1, float rippleStop = 20f)
    {
        Change(MakeTf(frequency, _a.Length - 1, ripplePass, rippleStop));

        Frequency = frequency;
        RipplePassband = ripplePass;
        RippleStopband = rippleStop;
    }
}
