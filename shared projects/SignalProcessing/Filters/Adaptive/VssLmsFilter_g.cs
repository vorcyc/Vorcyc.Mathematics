namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Variable step-size LMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class VssLmsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _muInitial;
    private readonly T _alpha;
    private readonly T _gamma;
    private readonly T _muMin;
    private readonly T _muMax;
    private readonly T _leakage;
    private T _mu;

    /// <summary>Constructs a variable step-size LMS filter from already resolved bounds.</summary>
    public VssLmsFilter(int order, T mu, T alpha, T gamma, T muMin, T muMax, T leakage = default) : base(order)
    {
        AdaptiveArgument.Positive(muMax, nameof(muMax));
        AdaptiveArgument.Positive(muMin, nameof(muMin));
        AdaptiveArgument.Positive(alpha, nameof(alpha));
        AdaptiveArgument.InRange(alpha, T.Zero, T.One, nameof(alpha));
        AdaptiveArgument.Finite(gamma, nameof(gamma));
        AdaptiveArgument.Finite(mu, nameof(mu));
        if (muMin > muMax)
            throw new ArgumentOutOfRangeException(nameof(muMin));
        AdaptiveArgument.Leakage(leakage, muMax);
        _muInitial = T.Clamp(mu, muMin, muMax);
        _alpha = alpha;
        _gamma = gamma;
        _muMin = muMin;
        _muMax = muMax;
        _leakage = leakage;
        _mu = _muInitial;
    }

    /// <summary>Gets the current step size.</summary>
    public T Mu => _mu;

    /// <inheritdoc />
    protected override void ResetState() => _mu = _muInitial;

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        UpdateWeights(offset, T.One - _leakage * _mu, _mu * e, context);
        var next = _alpha * _mu + _gamma * e * e;
        _mu = T.Clamp(next, _muMin, _muMax);
        return y;
    }
}
