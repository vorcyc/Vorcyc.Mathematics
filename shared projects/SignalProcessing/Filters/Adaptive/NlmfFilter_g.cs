namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>NLMF adaptive filter in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class NlmfFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _eps;
    private readonly T _decay;
    private readonly T _four;

    /// <summary>Constructs an NLMF filter.</summary>
    public NlmfFilter(int order, T mu, T eps, T leakage = default) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        AdaptiveArgument.Leakage(leakage, mu);
        _mu = mu;
        _eps = eps;
        _decay = T.One - leakage * mu;
        _four = T.CreateTruncating(4);
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        var norm = _eps + Power(offset, context);
        if (!(norm > T.Zero))
            return y;

        var cube = _four * _mu * e * e * e;
        if (AdaptiveArgument.Vectorized<T>(Order, context))
        {
            UpdateWeights(offset, _decay, cube / norm, context);
            return y;
        }

        var x = Regressor(offset);
        for (var i = 0; i < x.Length; i++)
            SetWeight(i, _decay * _b[i] + cube * x[i] / norm);
        return y;
    }
}
