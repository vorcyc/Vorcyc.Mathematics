namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;


/// <summary>
/// Represents the adaptive IIR notch filter (Nehorai 1985) that tracks the frequency of a sinusoid.
/// </summary>
/// <remarks>
/// The pole radius <c>r</c> sets the width of the notch, about 2π(1 − r) in radians per sample at −3 dB.
/// For a known frequency use <see cref="SinusoidalInterferenceCancellerFp32"/>.
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class AdaptiveNotchFilterFp32
{
    private readonly AdaptiveNotchFilter<float> _impl;
    private readonly double _initialFrequency;
    private readonly double _poleRadius;

    /// <summary>Constructs <see cref="AdaptiveNotchFilterFp32"/>.</summary>
    public AdaptiveNotchFilterFp32(double initialFrequency = 0.1, double poleRadius = 0.95, double mu = 0.01, double averaging = 0.99)
    {
        if (!(initialFrequency > 0 && initialFrequency < 0.5))
            throw new ArgumentOutOfRangeException(nameof(initialFrequency), "initialFrequency must be in (0, 0.5).");
        if (!(poleRadius > 0 && poleRadius < 1))
            throw new ArgumentOutOfRangeException(nameof(poleRadius), "poleRadius must be in (0, 1).");
        if (!(mu > 0 && double.IsFinite(mu)))
            throw new ArgumentOutOfRangeException(nameof(mu), mu, "mu must be a positive finite number.");
        if (!(averaging >= 0 && averaging < 1))
            throw new ArgumentOutOfRangeException(nameof(averaging), "averaging must be in [0, 1).");

        _initialFrequency = initialFrequency;
        _poleRadius = poleRadius;
        _impl = new AdaptiveNotchFilter<float>(
            AdaptiveArgument.Representable<float>(initialFrequency),
            AdaptiveArgument.Representable<float>(poleRadius),
            AdaptiveArgument.Representable<float>(mu),
            AdaptiveArgument.Representable<float>(averaging));
    }

    /// <summary>Gets the current frequency of the notch in cycles per sample.</summary>
    public double Frequency
    {
        get
        {
            // The coefficient is float. While it is still the initial value, report the frequency the caller asked for.
            if (_impl.Coefficient == _impl.InitialCoefficient)
                return _initialFrequency;
            var a = (double)_impl.Coefficient;
            return Math.Acos(Math.Clamp(-a / 2.0, -1.0, 1.0)) / (2.0 * Math.PI);
        }
    }

    /// <summary>Gets the pole radius the filter was constructed with.</summary>
    public double PoleRadius => _poleRadius;

    /// <summary>Processes one sample and returns the notch-filtered sample.</summary>
    public float Process(float input) => _impl.Process(input);

    /// <summary>Processes a whole buffer. The recursion is serial in time.</summary>
    public void ProcessAll(ReadOnlySpan<float> input, Span<float> output) => _impl.ProcessAll(input, output);

    /// <summary>Restores the starting frequency and clears the signal history.</summary>
    public void Reset() => _impl.Reset();
}
