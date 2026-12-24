namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the filtered-x LMS (FxLMS) Adaptive filter, the standard algorithm of active noise control (ANC):
/// the controller output <c>y</c> reaches the error sensor through a secondary path S, so the reference signal has to be filtered by
/// an estimate of S before it is used in the LMS update.
/// </summary>
/// <remarks>
/// A typical control loop: <c>e[n] = d[n] - (s * y)[n]</c> is measured, then <c>y[n] = filter.Process(x[n], e[n])</c> is sent to the secondary source.
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class FxLmsFilterFp32
{
    private readonly FxLmsFilter<float> _impl;

    /// <summary>
    /// Constructs <see cref="FxLmsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    public FxLmsFilterFp32(int order, ReadOnlySpan<float> secondaryPath, float mu = 0.1f, bool normalized = true, float eps = 1e-3f, float leakage = 0)
    {
        _impl = new FxLmsFilter<float>(order, secondaryPath, mu, normalized, eps, leakage);
    }

    /// <summary>Gets the order (number of taps) of the controller.</summary>
    public int Order => _impl.Order;

    /// <summary>Gets a copy of the weights of the controller.</summary>
    public float[] Kernel => _impl.Kernel;

    /// <summary>Inits the weights of the controller.</summary>
    public void Init(ReadOnlySpan<float> weights) => _impl.Init(weights);

    /// <summary>Clears the signal history; the weights are preserved.</summary>
    public void Reset() => _impl.Reset();

    /// <summary>
    /// Processes one sample: adapts the weights with the error sensor sample and returns the controller output for the new reference sample.
    /// </summary>
    public float Process(float reference, float error) => _impl.Process(reference, error);
}
