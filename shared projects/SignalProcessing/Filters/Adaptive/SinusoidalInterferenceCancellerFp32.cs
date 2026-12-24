namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;


/// <summary>
/// Represents the adaptive canceller of a sinusoidal interference of a known frequency (Widrow).
/// </summary>
/// <remarks>
/// With the normalized step <c>mu</c> and <c>K</c> harmonics every notch has a −3 dB width of about <c>mu / (2π K)</c> cycles per sample.
/// The frequency may be changed while the filter is running (<see cref="Frequency"/>), the phase of the reference oscillator stays continuous.
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class SinusoidalInterferenceCancellerFp32
{
    private readonly SinusoidalInterferenceCanceller<float> _impl;

    /// <summary>Constructs <see cref="SinusoidalInterferenceCancellerFp32"/>.</summary>
    public SinusoidalInterferenceCancellerFp32(double frequency, int harmonics = 1, double mu = 0.02)
    {
        Guard.AgainstNonPositive(harmonics, nameof(harmonics));
        AdaptiveArgument.Positive(mu, nameof(mu));
        _impl = new SinusoidalInterferenceCanceller<float>(harmonics, AdaptiveArgument.Representable<float>(mu));
        Frequency = frequency;
    }

    /// <summary>Gets or sets the frequency of the interference in cycles per sample.</summary>
    public double Frequency
    {
        get => (double)_impl.Frequency;
        set => _impl.Frequency = AdaptiveArgument.Representable<float>(value);
    }

    /// <summary>Gets the number of harmonics.</summary>
    public int Harmonics => _impl.Harmonics;

    /// <summary>Gets the amplitude of the harmonic number <paramref name="harmonic"/>.</summary>
    public double Amplitude(int harmonic) => (double)_impl.Amplitude(harmonic);

    /// <summary>Processes one sample and returns the signal without the interference.</summary>
    public float Process(float input) => Process(input, out _);

    /// <summary>Processes one sample and returns the cleaned signal and the estimated interference.</summary>
    public float Process(float input, out float interference)
    {
        var cleaned = _impl.Process(input, out var estimate);
        interference = estimate;
        return cleaned;
    }

    /// <summary>Processes a whole buffer. The recursion is serial in time.</summary>
    public void ProcessAll(ReadOnlySpan<float> input, Span<float> output) => _impl.ProcessAll(input, output);

    /// <summary>Forgets the estimated amplitudes and phases and restarts the reference oscillator.</summary>
    public void Reset() => _impl.Reset();
}
