namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>PNLMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class PnlmsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _rho;
    private readonly T _delta;
    private readonly T _eps;
    private readonly T[] _gains;

    /// <summary>Constructs a PNLMS filter.</summary>
    public PnlmsFilter(int order, T mu, T rho, T delta, T eps) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Positive(rho, nameof(rho));
        AdaptiveArgument.InRange(rho, T.Zero, T.One, nameof(rho));
        AdaptiveArgument.Positive(delta, nameof(delta));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        _mu = mu;
        _rho = rho;
        _delta = delta;
        _eps = eps;
        _gains = new T[_kernelSize];
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        var x = Regressor(offset);
        var n = x.Length;
        var largest = _delta;
        for (var i = 0; i < n; i++)
        {
            var mag = T.Abs(_b[i]);
            if (mag > largest)
                largest = mag;
        }

        var floor = _rho * largest;
        var sum = T.Zero;
        for (var i = 0; i < n; i++)
        {
            var mag = T.Abs(_b[i]);
            var g = mag > floor ? mag : floor;
            _gains[i] = g;
            sum += g;
        }

        var scale = T.CreateTruncating(n) / sum;
        var power = T.Zero;
        for (var i = 0; i < n; i++)
        {
            _gains[i] *= scale;
            power += _gains[i] * x[i] * x[i];
        }

        var denominator = _eps + power;
        if (!(denominator > T.Zero))
            return y;

        var step = _mu * e / denominator;
        if (AdaptiveArgument.Vectorized<T>(n, context))
        {
            var dir = new T[n];
            for (var i = 0; i < n; i++)
                dir[i] = _gains[i] * x[i];
            SampleKernels.MultiplyAdd(_b, 0, dir, 0, n, step, context);
            for (var i = 0; i < n; i++)
                _b[n + i] = _b[i];
        }
        else
        {
            for (var i = 0; i < n; i++)
                SetWeight(i, _b[i] + step * _gains[i] * x[i]);
        }
        return y;
    }
}
