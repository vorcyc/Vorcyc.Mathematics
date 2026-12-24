namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Sliding-window RLS in <typeparamref name="T"/>. The inverse correlation matrix stays in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class SlidingWindowRlsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly int _window;
    private readonly T _delta;
    private readonly T _downdateFloor;
    private readonly int _refreshInterval;
    private readonly T[] _windowRegressors;
    private readonly T[] _windowTargets;
    private int _head;
    private int _count;
    private long _sinceRefresh;
    private readonly T[] _w;
    private readonly T[] _prior;
    private readonly T[] _p;
    private readonly T[] _x;
    private readonly T[] _o;
    private readonly T[] _px;

    /// <summary>Constructs a sliding-window RLS filter that owns its regressor window.</summary>
    public SlidingWindowRlsFilter(int order, int window, T delta, int refreshInterval) : this(order, window, delta, refreshInterval, new T[CheckedLength(order, window)])
    {
    }

    /// <summary>Constructs a sliding-window RLS filter that stores regressors in <paramref name="windowRegressors"/>.</summary>
    public SlidingWindowRlsFilter(int order, int window, T delta, int refreshInterval, T[] windowRegressors) : base(order)
    {
        Guard.AgainstNonPositive(window, nameof(window));
        AdaptiveArgument.Positive(delta, nameof(delta));
        if (window < order)
            throw new ArgumentOutOfRangeException(nameof(window), "window must not be shorter than order.");
        if (refreshInterval < 0)
            throw new ArgumentOutOfRangeException(nameof(refreshInterval), "refreshInterval must not be negative.");
        var windowLength = CheckedLength(order, window);
        var matrixLength = AdaptiveArgument.Count((long)order * order, nameof(order));
        if (windowRegressors is null || windowRegressors.Length != windowLength)
            throw new ArgumentException("The regressor window must contain window · order samples.", nameof(windowRegressors));

        _window = window;
        _delta = delta;
        // 1 - xᵀPx is a cancellation. Double can trust 1e-9; float has already lost the bits below about 1e-5.
        _downdateFloor = T.CreateTruncating(typeof(T) == typeof(float) ? 1e-5 : 1e-9);
        _refreshInterval = refreshInterval;
        _windowRegressors = windowRegressors;
        _windowTargets = new T[window];
        _w = new T[order];
        _prior = new T[order];
        _p = new T[matrixLength];
        _x = new T[order];
        _o = new T[order];
        _px = new T[order];
        ResetState();
    }

    private static int CheckedLength(int order, int window) => AdaptiveArgument.Count((long)window * order, nameof(window));

    /// <summary>Gets the length of the window in samples.</summary>
    public int Window => _window;

    /// <summary>Ring index of the oldest sample. Shared with the float wrapper.</summary>
    internal int Head
    {
        get => _head;
        set => _head = value;
    }

    /// <summary>Samples since the last refresh attempt. Shared with the float wrapper.</summary>
    internal long SinceRefresh
    {
        get => _sinceRefresh;
        set => _sinceRefresh = value;
    }

    /// <inheritdoc />
    protected override void ResetState()
    {
        for (var i = 0; i < _kernelSize; i++)
        {
            _w[i] = _b[i];
            _prior[i] = _b[i];
        }

        Array.Clear(_p);
        var inv = T.One / _delta;
        for (var i = 0; i < _kernelSize; i++)
            _p[i * _kernelSize + i] = inv;

        _head = 0;
        _count = 0;
        _sinceRefresh = 0;
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
        => Step(this, ref _head, ref _sinceRefresh, _windowRegressors, input, desired, context);

    /// <summary>
    /// One sliding-window update. <paramref name="head"/> and <paramref name="sinceRefresh"/> are the live cursor
    /// (the non-generic filter keeps those fields itself) and <paramref name="windowRegressors"/> is its regressor buffer.
    /// </summary>
    internal static T Step(SlidingWindowRlsFilter<T> filter, ref int head, ref long sinceRefresh, T[] windowRegressors, T input, T desired, ComputingContext? context)
    {
        if (!ReferenceEquals(windowRegressors, filter._windowRegressors))
            throw new ArgumentException("The regressor window is the buffer stored on the filter.", nameof(windowRegressors));
        filter._head = head;
        filter._sinceRefresh = sinceRefresh;
        var y = filter.Update(input, desired, context);
        head = filter._head;
        sinceRefresh = filter._sinceRefresh;
        return y;
    }

    T Update(T input, T desired, ComputingContext? context)
    {
        var n = _kernelSize;
        Push(input, out var offset);
        var regressor = Regressor(offset);
        var fast = AdaptiveArgument.Vectorized<T>(n, context);
        for (var i = 0; i < n; i++)
            _x[i] = regressor[i];

        var y = fast
            ? SampleKernels.Dot(_w, 0, _x, 0, n, context)
            : Dot(_w, _x, n);

        if (!T.IsFinite(y) || !T.IsFinite(desired))
            return y;

        var leaves = _count == _window;
        var leavingTarget = T.Zero;
        if (leaves)
        {
            var slot = _head * n;
            for (var i = 0; i < n; i++)
                _o[i] = _windowRegressors[slot + i];
            leavingTarget = _windowTargets[_head];
        }

        var denominator = T.One;
        for (var i = 0; i < n; i++)
        {
            var row = i * n;
            var s = fast
                ? SampleKernels.Dot(_p, row, _x, 0, n, context)
                : RowDot(row, _x, n);
            _px[i] = s;
            denominator += s * _x[i];
        }

        var error = desired - y;
        var invDenominator = T.One / denominator;
        for (var i = 0; i < n; i++)
            _w[i] += _px[i] * invDenominator * error;
        RankOneUpdate(-invDenominator);

        var target = leaves ? _head : (_head + _count) % _window;
        for (var i = 0; i < n; i++)
            _windowRegressors[target * n + i] = _x[i];
        _windowTargets[target] = desired;
        if (leaves)
            _head = (_head + 1) % _window;
        else
            _count++;

        if (leaves)
        {
            var xPx = T.Zero;
            var leavingError = leavingTarget;
            for (var i = 0; i < n; i++)
            {
                var row = i * n;
                var s = fast
                    ? SampleKernels.Dot(_p, row, _o, 0, n, context)
                    : RowDot(row, _o, n);
                _px[i] = s;
                xPx += s * _o[i];
                leavingError -= _w[i] * _o[i];
            }

            var rest = T.One - xPx;
            if (rest > _downdateFloor)
            {
                var invRest = T.One / rest;
                for (var i = 0; i < n; i++)
                    _w[i] -= leavingError * _px[i] * invRest;
                RankOneUpdate(invRest);
            }
            else
                Refresh();

            // A float downdate can leave a diagonal that is no longer positive while rest still looks safe. Recompute.
            if (!InverseIsUsable())
                Refresh();
        }

        // A float downdate of a short window (fewer than two orders of rows) drifts even when the residual looks small.
        // Recompute those windows from the stored regressors. Longer windows keep the rank-one downdate.
        if (typeof(T) == typeof(float) && _count == _window && _window < 2 * _kernelSize)
            Refresh();

        if (_refreshInterval > 0 && ++_sinceRefresh >= _refreshInterval)
            Refresh();

        for (var i = 0; i < n; i++)
            SetWeight(i, _w[i]);
        return y;
    }

    private bool InverseIsUsable()
    {
        var n = _kernelSize;
        for (var i = 0; i < n; i++)
        {
            var d = _p[i * n + i];
            if (!(d > T.Zero) || !T.IsFinite(d))
                return false;
        }

        for (var i = 0; i < _w.Length; i++)
        {
            if (!T.IsFinite(_w[i]))
                return false;
        }

        return true;
    }

    private void RankOneUpdate(T scale)
    {
        var n = _kernelSize;
        for (var i = 0; i < n; i++)
        {
            var row = i * n;
            var left = scale * _px[i];
            for (var k = i; k < n; k++)
            {
                var v = _p[row + k] + left * _px[k];
                _p[row + k] = v;
                _p[k * n + i] = v;
            }
        }
    }

    private void Refresh()
    {
        _sinceRefresh = 0;
        var n = _kernelSize;
        var a = new T[n * n];
        var rhs = new T[n];
        for (var i = 0; i < n; i++)
        {
            a[i * n + i] = _delta;
            rhs[i] = _delta * _prior[i];
        }

        for (var t = 0; t < _count; t++)
        {
            var slot = t * n;
            var sample = _windowTargets[t];
            for (var i = 0; i < n; i++)
            {
                var xi = _windowRegressors[slot + i];
                rhs[i] += sample * xi;
                var row = i * n;
                for (var k = i; k < n; k++)
                    a[row + k] += xi * _windowRegressors[slot + k];
            }
        }

        for (var i = 0; i < n; i++)
        {
            for (var k = 0; k < i; k++)
                a[i * n + k] = a[k * n + i];
        }

        TryInvertAndSolve(a, rhs, n);
    }

    private bool TryInvertAndSolve(T[] a, T[] rhs, int n)
    {
        var l = new T[n * n];
        for (var j = 0; j < n; j++)
        {
            var d = a[j * n + j];
            for (var p = 0; p < j; p++)
                d -= l[j * n + p] * l[j * n + p];
            if (!(d > T.Zero))
                return false;

            var ljj = T.Sqrt(d);
            l[j * n + j] = ljj;
            for (var i = j + 1; i < n; i++)
            {
                var s = a[i * n + j];
                for (var p = 0; p < j; p++)
                    s -= l[i * n + p] * l[j * n + p];
                l[i * n + j] = s / ljj;
            }
        }

        var column = new T[n];
        for (var c = 0; c < n; c++)
        {
            for (var i = 0; i < n; i++)
            {
                var s = i == c ? T.One : T.Zero;
                for (var p = 0; p < i; p++)
                    s -= l[i * n + p] * column[p];
                column[i] = s / l[i * n + i];
            }
            for (var i = n - 1; i >= 0; i--)
            {
                var s = column[i];
                for (var p = i + 1; p < n; p++)
                    s -= l[p * n + i] * column[p];
                column[i] = s / l[i * n + i];
            }
            for (var i = 0; i < n; i++)
                _p[i * n + c] = column[i];
        }

        for (var i = 0; i < n; i++)
        {
            var s = T.Zero;
            for (var k = 0; k < n; k++)
                s += _p[i * n + k] * rhs[k];
            _w[i] = s;
        }

        return true;
    }

    private T RowDot(int row, T[] vector, int n)
    {
        var s = T.Zero;
        for (var k = 0; k < n; k++)
            s += _p[row + k] * vector[k];
        return s;
    }

    private static T Dot(T[] left, T[] right, int n)
    {
        var s = T.Zero;
        for (var i = 0; i < n; i++)
            s += left[i] * right[i];
        return s;
    }
}
