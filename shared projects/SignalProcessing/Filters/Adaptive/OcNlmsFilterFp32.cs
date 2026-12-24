namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;


/// <summary>
/// Represents the online-centered NLMS (OCNLMS) Adaptive filter (Cejnek and Vrba): the regressor and the target are centered by their running
/// means over the last <c>memory</c> samples before the NLMS update, so the filter becomes independent of the (possibly drifting)
/// non-zero mean of the signals:
/// y = wT (x − m<sub>x</sub>) + m<sub>d</sub>, w += mu · e · (x − m<sub>x</sub>) / (eps + ‖x − m<sub>x</sub>‖²).
/// </summary>
/// <remarks>
/// <para>
/// m<sub>x</sub> is the mean of the <c>memory</c> regressors and m<sub>d</sub> the mean of the <c>memory</c> desired samples that precede the current sample
/// (both over the same window, which keeps m<sub>d</sub> = wT m<sub>x</sub> for a linear system); as long as less samples have been seen the means are taken over the
/// available ones and are zero for the very first sample. <c>Kernel</c> is the weight vector w; the output of the filter for a given regressor
/// additionally contains the mean terms.
/// </para>
/// <para>
/// The running means of a delay-line regressor are the moving averages of the input at the lags 0 … order − 1, so they cost O(order) per sample.
/// </para>
/// <para>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// </para>
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class OcNlmsFilterFp32 : AdaptiveFilterFp32
{
    private readonly OcNlmsFilter<float> _impl;

    /// <summary>
    /// Constructs <see cref="OcNlmsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order</param>
    /// <param name="mu">Step size, stable for 0 &lt; mu &lt; 2 regardless of the input scale</param>
    /// <param name="eps">Epsilon, regularizes the normalization (added to the power of the centered regressor)</param>
    /// <param name="memory">Number of the preceding samples used for the centering, at least 2</param>
    public OcNlmsFilterFp32(int order, float mu = 0.1f, float eps = 1, int memory = 100) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        if (memory < 2)
            throw new ArgumentOutOfRangeException(nameof(memory), "memory must be at least 2.");
        _impl = new OcNlmsFilter<float>(order, mu, eps, memory);
        Bind(_impl);
    }

    /// <summary>Gets the number of the preceding samples used for the centering.</summary>
    public int Memory => _impl.Memory;

    /// <summary>
    /// Applies the filter with its current weights to the entire <paramref name="signal"/> (no adaptation). The mean terms of the filter
    /// depend on the history of the signal, so the samples always go through <see cref="Process(float)"/> and
    /// <paramref name="method"/> is ignored.
    /// </summary>
    public override SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
        => SignalFp32.FromCopy(ProcessAllSamples(signal.Samples), signal.SamplingRate);

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}
