namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;
using Vorcyc.Mathematics.Numerics;


/// <summary>Complex NLMS in <typeparamref name="T"/>. The regressor power stays in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class ComplexNlmsFilter<T> : ComplexAdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _eps;
    private readonly T _keep;
    private readonly T _limit;

    /// <summary>Constructs a complex NLMS filter.</summary>
    public ComplexNlmsFilter(int order, T mu, T eps, T leakage = default) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        AdaptiveArgument.Leakage(leakage, mu);
        _mu = mu;
        _eps = eps;
        _keep = T.One - leakage * mu;
        _limit = T.MaxValue / T.CreateTruncating(4);
    }

    /// <inheritdoc />
    public override Complex<T> Process(Complex<T> input, Complex<T> desired, ComputingContext? context = null)
    {
        var offset = Push(input);
        var y = Output(offset, context);
        var er = desired.Real - y.Real;
        var ei = desired.Imaginary - y.Imaginary;
        if (!T.IsFinite(er) || !T.IsFinite(ei))
            return y;

        var power = Power(offset, context);
        var norm = _eps + power;
        if (!(norm > T.Zero))
            return y;

        var step = _mu / norm;
        var change = step * (T.Abs(er) + T.Abs(ei)) * T.Sqrt(power);
        if (!T.IsFinite(change) || !(change < _limit))
            return y;

        AdaptTaps(offset, _keep, step * er, step * ei, context);
        return y;
    }
}
