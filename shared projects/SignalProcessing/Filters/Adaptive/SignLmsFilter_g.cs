namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Sign-sign LMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class SignLmsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _decay;

    /// <summary>Constructs a sign-sign LMS filter.</summary>
    public SignLmsFilter(int order, T mu, T leakage = default) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Leakage(leakage, mu);
        _mu = mu;
        _decay = T.One - leakage * mu;
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        var x = Regressor(offset);
        var signed = _mu * Sign(e);
        if (AdaptiveArgument.Vectorized<T>(Order, context))
        {
            var signs = new T[Order];
            for (var i = 0; i < x.Length; i++)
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
