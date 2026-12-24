namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the Affine Projection Algorithm (APA) Adaptive filter: the weights are updated so that the a posteriori errors of the
/// last <c>projectionOrder</c> regressors are reduced at once, w += mu · U (UT U + delta I)^-1 e.
/// It converges much faster than <see cref="NlmsFilterFp32"/> for colored (correlated) inputs; with <c>projectionOrder = 1</c> it is NLMS.
/// The cost is O(order · projectionOrder²) per sample.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class ApaFilterFp32 : AdaptiveFilterFp32
{
    private readonly ApaFilter<float> _impl;

    /// <summary>
    /// Constructs <see cref="ApaFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order</param>
    /// <param name="projectionOrder">Number of regressors used by one update, usually 2..16</param>
    /// <param name="mu">Step size, stable for 0 &lt; mu &lt; 2 regardless of the input scale</param>
    /// <param name="delta">Regularization of the projection matrix; keep it small compared to the expected power of the input over <paramref name="order"/> samples</param>
    public ApaFilterFp32(int order, int projectionOrder = 4, float mu = 0.5f, float delta = 1e-3f) : base(order)
    {
        Guard.AgainstNonPositive(projectionOrder, nameof(projectionOrder));
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Positive(delta, nameof(delta));
        _impl = new ApaFilter<float>(order, projectionOrder, mu, delta);
        Bind(_impl);
    }

    /// <summary>Gets the number of regressors used by one update.</summary>
    public int ProjectionOrder => _impl.ProjectionOrder;

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}
