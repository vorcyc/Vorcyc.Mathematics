namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>GMCC adaptive filter in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class GmccFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _alpha;
    private readonly T _beta;
    private readonly T _decay;

    /// <summary>Constructs a GMCC filter.</summary>
    public GmccFilter(int order, T mu, T alpha, T beta, T leakage = default) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Positive(beta, nameof(beta));
        if (!(T.IsFinite(alpha) && alpha >= T.One))
            throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "alpha must be a finite number, at least 1.");
        AdaptiveArgument.Leakage(leakage, mu);
        _mu = mu;
        _alpha = alpha;
        _beta = beta;
        _decay = T.One - leakage * mu;
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        var magnitude = T.Abs(e);
        var gain = magnitude > T.Zero
            ? T.Pow(magnitude, _alpha - T.One) * T.Exp(-T.Pow(magnitude / _beta, _alpha))
            : T.Zero;
        UpdateWeights(offset, _decay, _mu * Sign(e) * gain, context);
        return y;
    }
}
