namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;


/// <summary>
/// Represents the adaptive line enhancer (ALE): an adaptive predictor that separates the narrowband (periodic) part of a signal from its
/// broadband (noise) part. The adaptive filter predicts the current sample from the samples that are at least <c>delay</c> samples old;
/// a sinusoid stays predictable over such a gap, while a noise that is uncorrelated over <c>delay</c> samples does not. The output of the filter is the
/// enhanced narrowband signal, the prediction error is the broadband residual.
/// </summary>
/// <remarks>
/// The delay has to be longer than the correlation length of the noise (1 for white noise) and the filter has to be longer than the period
/// of the lowest frequency that has to be enhanced; a longer filter gives a narrower pass band. The sample-by-sample algorithm is any
/// <see cref="AdaptiveFilterFp32"/>, <see cref="NlmsFilterFp32"/> by default.
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class AdaptiveLineEnhancerFp32
{
    private readonly AdaptiveFilterFp32 _filter;
    private readonly AdaptiveLineEnhancer<float> _impl;

    /// <summary>
    /// Constructs <see cref="AdaptiveLineEnhancerFp32"/> with an <see cref="NlmsFilterFp32"/> of the given <paramref name="order"/>.
    /// </summary>
    public AdaptiveLineEnhancerFp32(int order, int delay = 1, float mu = 0.05f, float eps = 1e-3f)
        : this(new NlmsFilterFp32(order, mu, eps), delay)
    {
    }

    /// <summary>
    /// Constructs <see cref="AdaptiveLineEnhancerFp32"/> around the given adaptive <paramref name="filter"/>.
    /// </summary>
    public AdaptiveLineEnhancerFp32(AdaptiveFilterFp32 filter, int delay = 1)
    {
        ArgumentNullException.ThrowIfNull(filter);
        Guard.AgainstNonPositive(delay, nameof(delay));
        _filter = filter;
        _impl = new AdaptiveLineEnhancer<float>(filter, delay);
    }

    /// <summary>Gets the adaptive filter (its <c>Kernel</c> is the predictor).</summary>
    public AdaptiveFilterFp32 Filter => _filter;

    /// <summary>Gets the decorrelation delay in samples.</summary>
    public int Delay => _impl.Delay;

    /// <summary>Processes one sample and returns the enhanced (narrowband) signal.</summary>
    public float Process(float input) => _impl.Process(input);

    /// <summary>Processes one sample and returns the enhanced signal and the broadband residual.</summary>
    public float Process(float input, out float residual) => _impl.Process(input, out residual);

    /// <summary>Processes a whole buffer. The recursion is serial in time.</summary>
    public void ProcessAll(ReadOnlySpan<float> input, Span<float> enhanced, Span<float> residual = default)
        => _impl.ProcessAll(input, enhanced, residual);

    /// <summary>Restarts the signal history and the adaptation state; the weights of the predictor are preserved.</summary>
    public void Reset() => _impl.Reset();
}
