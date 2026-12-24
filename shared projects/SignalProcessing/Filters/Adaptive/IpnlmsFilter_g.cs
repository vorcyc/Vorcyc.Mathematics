namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>IPNLMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class IpnlmsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _alpha;
    private readonly T _eps;
    private readonly T _l1Floor;
    private readonly T[] _gains;

    /// <summary>Constructs an IPNLMS filter.</summary>
    public IpnlmsFilter(int order, T mu, T alpha, T eps) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        if (!(alpha >= -T.One && alpha < T.One))
            throw new ArgumentOutOfRangeException(nameof(alpha), "alpha must be in [-1, 1).");
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        _mu = mu;
        _alpha = alpha;
        _eps = eps;
        _l1Floor = AdaptiveArgument.Representable<T>(1e-6);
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
        var l1 = T.Zero;
        for (var i = 0; i < n; i++)
            l1 += T.Abs(_b[i]);

        var twoN = T.CreateTruncating(2 * n);
        var equal = (T.One - _alpha) / twoN;
        var proportional = (T.One + _alpha) / (T.CreateTruncating(2) * l1 + _l1Floor);
        var power = T.Zero;
        for (var i = 0; i < n; i++)
        {
            _gains[i] = equal + proportional * T.Abs(_b[i]);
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
