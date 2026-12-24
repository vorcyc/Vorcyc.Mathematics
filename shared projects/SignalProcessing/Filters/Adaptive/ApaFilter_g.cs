namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Affine projection filter in <typeparamref name="T"/>. The Gram matrix stays in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class ApaFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly int _projection;
    private readonly T _mu;
    private readonly T _delta;
    private readonly T[] _history;
    private readonly T[] _desiredHistory;
    private readonly T[] _gram;
    private readonly T[] _errors;
    private readonly T[] _solution;

    /// <summary>Constructs an affine projection filter.</summary>
    public ApaFilter(int order, int projectionOrder, T mu, T delta) : base(order)
    {
        Guard.AgainstNonPositive(projectionOrder, nameof(projectionOrder));
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Positive(delta, nameof(delta));
        var historyLength = AdaptiveArgument.Count(order + (long)projectionOrder - 1, nameof(projectionOrder));
        var gramLength = AdaptiveArgument.Count((long)projectionOrder * projectionOrder, nameof(projectionOrder));
        _projection = projectionOrder;
        _mu = mu;
        _delta = delta;
        _history = new T[historyLength];
        _desiredHistory = new T[projectionOrder];
        _gram = new T[gramLength];
        _errors = new T[projectionOrder];
        _solution = new T[projectionOrder];
    }

    /// <summary>Gets the number of regressors used by one update.</summary>
    public int ProjectionOrder => _projection;

    /// <inheritdoc />
    protected override void ResetHistory()
    {
        Array.Clear(_history);
        Array.Clear(_desiredHistory);
    }

    /// <inheritdoc />
    public override T Process(T sample)
    {
        Array.Copy(_history, 0, _history, 1, _history.Length - 1);
        _history[0] = sample;
        var y = FilterCurrentSample(sample);
        Array.Copy(_desiredHistory, 0, _desiredHistory, 1, _projection - 1);
        _desiredHistory[0] = y;
        return y;
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out _);
        var n = _kernelSize;
        var k = _projection;
        _desiredHistory[0] = desired;
        var fast = AdaptiveArgument.Vectorized<T>(n, context);

        for (var j = 0; j < k; j++)
        {
            var estimate = fast
                ? SampleKernels.Dot(_b, 0, _history, j, n, context)
                : Estimate(j, n);
            _errors[j] = _desiredHistory[j] - estimate;
            if (!T.IsFinite(_errors[j]))
                return y;
        }

        for (var j = 0; j < k; j++)
        {
            for (var l = j; l < k; l++)
            {
                var sum = fast
                    ? SampleKernels.Dot(_history, j, _history, l, n, context)
                    : HistoryDot(j, l, n);
                _gram[j * k + l] = sum;
                _gram[l * k + j] = sum;
            }
            _gram[j * k + j] += _delta;
        }

        if (!SolveSymmetricPositiveDefinite(_gram, _errors, _solution, k))
            return y;

        if (fast)
        {
            var dir = new T[n];
            for (var j = 0; j < k; j++)
                SampleKernels.MultiplyAdd(dir, 0, _history, j, n, _solution[j], context);
            SampleKernels.MultiplyAdd(_b, 0, dir, 0, n, _mu, context);
            for (var i = 0; i < n; i++)
                _b[n + i] = _b[i];
        }
        else
        {
            for (var i = 0; i < n; i++)
            {
                var correction = T.Zero;
                for (var j = 0; j < k; j++)
                    correction += _solution[j] * _history[j + i];
                SetWeight(i, _b[i] + _mu * correction);
            }
        }

        return y;
    }

    private T Estimate(int j, int n)
    {
        var estimate = T.Zero;
        for (var i = 0; i < n; i++)
            estimate += _b[i] * _history[j + i];
        return estimate;
    }

    private T HistoryDot(int j, int l, int n)
    {
        var sum = T.Zero;
        for (var i = 0; i < n; i++)
            sum += _history[j + i] * _history[l + i];
        return sum;
    }

    private static bool SolveSymmetricPositiveDefinite(T[] a, T[] b, T[] x, int k)
    {
        for (var j = 0; j < k; j++)
        {
            var d = a[j * k + j];
            for (var p = 0; p < j; p++)
                d -= a[j * k + p] * a[j * k + p];
            if (!(d > T.Zero))
                return false;

            var l = T.Sqrt(d);
            a[j * k + j] = l;
            for (var i = j + 1; i < k; i++)
            {
                var s = a[i * k + j];
                for (var p = 0; p < j; p++)
                    s -= a[i * k + p] * a[j * k + p];
                a[i * k + j] = s / l;
            }
        }

        for (var i = 0; i < k; i++)
        {
            var s = b[i];
            for (var p = 0; p < i; p++)
                s -= a[i * k + p] * x[p];
            x[i] = s / a[i * k + i];
        }

        for (var i = k - 1; i >= 0; i--)
        {
            var s = x[i];
            for (var p = i + 1; p < k; p++)
                s -= a[p * k + i] * x[p];
            x[i] = s / a[i * k + i];
        }

        return true;
    }
}
