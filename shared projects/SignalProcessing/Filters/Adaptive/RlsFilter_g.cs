namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>RLS adaptive filter in <typeparamref name="T"/>. The inverse correlation matrix stays in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class RlsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _lambda;
    private readonly T _initCorrMatrix;
    private readonly T _maxTrace;
    private readonly T[] _p;
    private readonly T[] _gains;
    private readonly T[] _x;

    /// <summary>Constructs an RLS filter.</summary>
    public RlsFilter(int order, T lambda, T initCorrMatrix) : base(order)
    {
        AdaptiveArgument.Positive(lambda, nameof(lambda));
        AdaptiveArgument.InRange(lambda, T.Zero, T.One, nameof(lambda));
        AdaptiveArgument.Positive(initCorrMatrix, nameof(initCorrMatrix));
        var matrixLength = AdaptiveArgument.Count((long)_kernelSize * _kernelSize, nameof(order));
        _lambda = lambda;
        _initCorrMatrix = initCorrMatrix;
        var trace = T.CreateTruncating(_kernelSize) * initCorrMatrix * AdaptiveArgument.GrowthFactor<T>();
        _maxTrace = T.IsFinite(trace) && trace > T.Zero ? trace : T.MaxValue / T.CreateTruncating(16);
        _p = new T[matrixLength];
        _gains = new T[_kernelSize];
        _x = new T[_kernelSize];
        ResetState();
    }

    /// <inheritdoc />
    protected override void ResetState()
    {
        Array.Clear(_p);
        for (var i = 0; i < _kernelSize; i++)
            _p[i * _kernelSize + i] = _initCorrMatrix;
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var n = _kernelSize;
        Push(input, out var offset);
        var fast = AdaptiveArgument.Vectorized<T>(n, context);

        var y = T.Zero;
        var silent = true;
        if (fast)
        {
            for (var i = 0; i < n; i++)
            {
                _x[i] = Regressor(offset)[i];
                silent &= _x[i] == T.Zero;
            }
            y = SampleKernels.Dot(_b, 0, _x, 0, n, context);
        }
        else
        {
            var x = Regressor(offset);
            for (var i = 0; i < n; i++)
            {
                _x[i] = x[i];
                y += _b[i] * _x[i];
                silent &= _x[i] == T.Zero;
            }
        }

        if (silent)
            return T.Zero;

        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        for (var i = 0; i < n; i++)
        {
            var row = i * n;
            _gains[i] = fast
                ? SampleKernels.Dot(_p, row, _x, 0, n, context)
                : RowDot(row, n);
        }

        var g = _lambda;
        var gainsFinite = true;
        for (var k = 0; k < n; k++)
        {
            gainsFinite &= T.IsFinite(_gains[k]);
            g += _gains[k] * _x[k];
        }
        if (!gainsFinite || !T.IsFinite(g) || g == T.Zero)
        {
            // The rank-1 product overflowed. Put the inverse correlation back on its diagonal bound and leave the weights.
            for (var i = 0; i < _p.Length; i++)
                _p[i] = T.Zero;
            for (var i = 0; i < n; i++)
                _p[i * n + i] = _initCorrMatrix;
            return y;
        }
        var invG = T.One / g;
        var invLambda = T.One / _lambda;
        var trace = T.Zero;
        for (var i = 0; i < n; i++)
        {
            var row = i * n;
            for (var j = i; j < n; j++)
            {
                var v = (_p[row + j] - _gains[i] * _gains[j] * invG) * invLambda;
                _p[row + j] = v;
                _p[j * n + i] = v;
            }
            trace += _p[row + i];
        }

        if (trace > _maxTrace)
        {
            var scale = _maxTrace / trace;
            for (var i = 0; i < _p.Length; i++)
                _p[i] *= scale;
        }

        if (fast)
            SampleKernels.MultiplyAdd(_b, 0, _gains, 0, n, invG * e, context);
        for (var i = 0; i < n; i++)
        {
            if (!fast)
                _b[i] += _gains[i] * invG * e;
            _b[n + i] = _b[i];
        }
        return y;
    }

    private T RowDot(int row, int n)
    {
        var s = T.Zero;
        for (var k = 0; k < n; k++)
            s += _p[row + k] * _x[k];
        return s;
    }
}
