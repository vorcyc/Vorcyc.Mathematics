namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Normalized sign-sign LMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class NssLmsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _eps;
    private readonly T _decay;
    private readonly T _limit;

    /// <summary>Constructs a normalized sign-sign LMS filter.</summary>
    public NssLmsFilter(int order, T mu, T eps, T leakage = default) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        AdaptiveArgument.Leakage(leakage, mu);
        _mu = mu;
        _eps = eps;
        _decay = T.One - leakage * mu;
        _limit = T.MaxValue / T.CreateTruncating(4);
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        var denominator = _eps + Power(offset, context);
        if (!(denominator > T.Zero))
            return y;
        var step = _mu / denominator;
        if (!T.IsFinite(step) || !(step < _limit))
            return y;

        var x = Regressor(offset);
        var signed = step * Sign(e);
        if (AdaptiveArgument.Vectorized<T>(Order, context))
        {
            var signs = new T[Order];
            for (var i = 0; i < Order; i++)
                signs[i] = Sign(x[i]);
            if (_decay != T.One)
            {
                for (var i = 0; i < Order; i++)
                    _b[i] *= _decay;
            }
            SampleKernels.MultiplyAdd(_b, 0, signs, 0, Order, signed, context);
            for (var i = 0; i < Order; i++)
                _b[Order + i] = _b[i];
            return y;
        }

        for (var i = 0; i < x.Length; i++)
            SetWeight(i, _decay * _b[i] + signed * Sign(x[i]));
        return y;
    }
}
