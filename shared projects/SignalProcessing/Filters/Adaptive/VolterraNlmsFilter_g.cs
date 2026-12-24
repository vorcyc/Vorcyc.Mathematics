namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;


/// <summary>Second-order Volterra NLMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class VolterraNlmsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _quadraticMu;
    private readonly T _eps;
    private readonly T _two;
    private readonly T[] _q;

    /// <summary>Constructs a second-order Volterra NLMS filter.</summary>
    public VolterraNlmsFilter(int order, int quadraticOrder, T mu, T quadraticMu, T eps) : base(order)
    {
        Guard.AgainstNonPositive(quadraticOrder, nameof(quadraticOrder));
        if (quadraticOrder > order)
            throw new ArgumentOutOfRangeException(nameof(quadraticOrder), "quadraticOrder must not exceed the order of the linear part.");
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Positive(quadraticMu, nameof(quadraticMu));
        if (!(mu + quadraticMu < T.CreateTruncating(2)))
            throw new ArgumentOutOfRangeException(nameof(quadraticMu), "mu + quadraticMu must be less than 2.");
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        var terms = AdaptiveArgument.Count((long)quadraticOrder * (quadraticOrder + 1) / 2, nameof(quadraticOrder));
        QuadraticOrder = quadraticOrder;
        _mu = mu;
        _quadraticMu = quadraticMu;
        _eps = eps;
        _two = T.CreateTruncating(2);
        _q = new T[terms];
    }

    /// <summary>Gets the memory of the quadratic part.</summary>
    public int QuadraticOrder { get; }

    /// <summary>Gets a copy of the quadratic coefficients.</summary>
    public T[] QuadraticKernel => (T[])_q.Clone();

    /// <summary>Gets the position of the coefficient of the product at lags <paramref name="i"/> and <paramref name="j"/>.</summary>
    public int QuadraticIndex(int i, int j)
    {
        if ((uint)i >= (uint)QuadraticOrder)
            throw new ArgumentOutOfRangeException(nameof(i));
        if ((uint)j >= (uint)QuadraticOrder)
            throw new ArgumentOutOfRangeException(nameof(j));
        if (i > j)
            (i, j) = (j, i);
        return i * QuadraticOrder - i * (i - 1) / 2 + (j - i);
    }

    /// <summary>Inits the quadratic coefficients.</summary>
    public void InitQuadratic(ReadOnlySpan<T> weights)
    {
        if (weights.Length != _q.Length)
            throw new ArgumentException("The number of weights must be equal to QuadraticOrder·(QuadraticOrder + 1)/2.", nameof(weights));
        AdaptiveArgument.AllFinite(weights, nameof(weights));
        weights.CopyTo(_q);
    }

    /// <inheritdoc />
    public override T Process(T sample)
    {
        var offset = _delayLineOffset;
        var linear = FilterCurrentSample(sample);
        return linear + QuadraticOutput(Regressor(offset));
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        var m = QuadraticOrder;
        var x = Regressor(offset);
        var linearPower = T.Zero;
        var sumSquares = T.Zero;
        var sumFourth = T.Zero;
        for (var i = 0; i < x.Length; i++)
        {
            var s = x[i] * x[i];
            linearPower += s;
            if (i < m)
            {
                sumSquares += s;
                sumFourth += s * s;
            }
        }

        var quadraticPower = (sumSquares * sumSquares + sumFourth) / _two;
        var linearNorm = _eps + linearPower;
        if (linearNorm > T.Zero)
            UpdateWeights(offset, T.One, _mu * e / linearNorm, context);

        var quadraticNorm = _eps + quadraticPower;
        if (quadraticNorm > T.Zero)
        {
            var step = _quadraticMu * e / quadraticNorm;
            var index = 0;
            for (var i = 0; i < m; i++)
            {
                for (var j = i; j < m; j++, index++)
                    _q[index] += step * x[i] * x[j];
            }
        }

        return y;
    }

    T QuadraticOutput(ReadOnlySpan<T> x)
    {
        var m = QuadraticOrder;
        var quadratic = T.Zero;
        var index = 0;
        for (var i = 0; i < m; i++)
        {
            var inner = T.Zero;
            for (var j = i; j < m; j++)
                inner += _q[index++] * x[j];
            quadratic += inner * x[i];
        }
        return quadratic;
    }
}
