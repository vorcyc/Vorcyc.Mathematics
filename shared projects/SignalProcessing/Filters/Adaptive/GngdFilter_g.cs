namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>GNGD adaptive filter in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class GngdFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _epsInitial;
    private readonly T _rho;
    private readonly T _decay;
    private T _eps;
    private T _prevError;
    private T _prevNorm;
    private bool _hasPrevious;
    private long _previousCount;

    /// <summary>Constructs a GNGD filter.</summary>
    public GngdFilter(int order, T mu, T eps, T rho, T leakage = default) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        AdaptiveArgument.Finite(rho, nameof(rho));
        AdaptiveArgument.Leakage(leakage, mu);
        _mu = mu;
        _epsInitial = eps;
        _rho = rho;
        _decay = T.One - leakage * mu;
        _eps = eps;
    }

    /// <summary>Gets the current regularization term.</summary>
    public T Epsilon => _eps;

    /// <inheritdoc />
    protected override void ResetState() => _eps = _epsInitial;

    /// <inheritdoc />
    protected override void ResetHistory()
    {
        _prevError = T.Zero;
        _prevNorm = T.Zero;
        _hasPrevious = false;
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var oldest = LeavingSample;
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        var x = Regressor(offset);
        var norm = Power(offset, context);
        if (_hasPrevious && _previousCount == SampleCount - 1)
        {
            var dot = x[^1] * oldest;
            for (var i = 0; i < x.Length - 1; i++)
                dot += x[i] * x[i + 1];

            var previousDenominator = _eps + _prevNorm;
            if (previousDenominator > T.Zero)
            {
                var nextEps = _eps - _rho * _mu * e * _prevError * dot / (previousDenominator * previousDenominator);
                if (T.IsFinite(nextEps))
                    _eps = nextEps > T.Zero ? nextEps : T.Zero;
            }
        }

        var denominator = _eps + norm;
        if (denominator > T.Zero)
            UpdateWeights(offset, _decay, _mu * e / denominator, context);

        _prevError = e;
        _prevNorm = norm;
        _hasPrevious = true;
        _previousCount = SampleCount;
        return y;
    }
}
