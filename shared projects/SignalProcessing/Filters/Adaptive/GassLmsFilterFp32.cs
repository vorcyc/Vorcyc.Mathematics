namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the gradient adaptive step-size LMS Adaptive filter: the step size is adapted by a gradient descent
/// on the squared error, mu(n) = mu(n-1) + rho · e(n) · x(n)T psi(n), where psi(n) tracks the derivative of the weights
/// with respect to the step size (see <see cref="GassVariant"/>); the new step size is used for the weight update of the same
/// sample, w(n+1) = w(n) + mu(n) · e(n) · x(n). The step size is kept within [muMin, muMax].
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class GassLmsFilterFp32 : AdaptiveFilterFp32
{
    private readonly GassLmsFilter<float> _impl;

    /// <summary>
    /// Constructs <see cref="GassLmsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    public GassLmsFilterFp32(int order, GassVariant variant = GassVariant.Benveniste, float? mu = null, float? rho = null, float alpha = 0.9f, float? muMin = null, float? muMax = null, float leakage = 0) : base(order)
    {
        var max = muMax ?? 0.1f / order;
        var min = muMin ?? max / 10;
        AdaptiveArgument.Positive(max, nameof(muMax));
        AdaptiveArgument.Positive(min, nameof(muMin));
        if (!(alpha >= 0f && alpha < 1f))
            throw new ArgumentOutOfRangeException(nameof(alpha), "alpha must be in [0, 1).");
        if (mu is { } initial)
            AdaptiveArgument.Finite(initial, nameof(mu));
        if (rho is { } metaStep)
            AdaptiveArgument.Finite(metaStep, nameof(rho));
        Guard.AgainstExceedance(min, max, nameof(muMin), nameof(muMax));
        AdaptiveArgument.Leakage(leakage, max);
        var start = Math.Clamp(mu ?? max / 2, min, max);
        var meta = rho ?? 0.01f / ((float)order * order);
        _impl = new GassLmsFilter<float>(order, variant, start, meta, alpha, min, max, leakage);
        Bind(_impl);
    }

    /// <summary>Gets the current step size.</summary>
    public float Mu => _impl.Mu;

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}
