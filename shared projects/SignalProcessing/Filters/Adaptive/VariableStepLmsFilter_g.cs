namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Per-tap LMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class VariableStepLmsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T[] _mu;
    private readonly T _leakage;

    /// <summary>Constructs a per-tap LMS filter. <paramref name="mu"/> is copied.</summary>
    public VariableStepLmsFilter(int order, T[] mu, T leakage = default) : base(order)
    {
        _mu = (T[])mu.Clone();
        Guard.AgainstInequality(order, _mu.Length, "Filter order", "Steps array size");
        var largest = T.Zero;
        foreach (var step in _mu)
        {
            AdaptiveArgument.Positive(step, nameof(mu));
            if (step > largest)
                largest = step;
        }
        AdaptiveArgument.Leakage(leakage, largest);
        _leakage = leakage;
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        var x = Regressor(offset);
        if (AdaptiveArgument.Vectorized<T>(Order, context))
        {
            var grad = new T[Order];
            for (var i = 0; i < Order; i++)
            {
                _b[i] *= T.One - _leakage * _mu[i];
                grad[i] = _mu[i] * x[i];
            }
            SampleKernels.MultiplyAdd(_b, 0, grad, 0, Order, e, context);
            for (var i = 0; i < Order; i++)
                _b[Order + i] = _b[i];
            return y;
        }

        for (var i = 0; i < x.Length; i++)
            SetWeight(i, (T.One - _leakage * _mu[i]) * _b[i] + _mu[i] * e * x[i]);
        return y;
    }
}
