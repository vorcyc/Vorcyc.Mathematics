namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>QRD-RLS in <typeparamref name="T"/>. The triangular factor stays in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class QrdRlsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _sqrtLambda;
    private readonly T _sqrtDelta;
    private readonly T _floor;
    private readonly T[] _r;
    private readonly T[] _p;
    private readonly T[] _row;
    private readonly T[] _w;

    /// <summary>Constructs a QRD-RLS filter.</summary>
    public QrdRlsFilter(int order, T lambda, T initCorrMatrix) : base(order)
    {
        AdaptiveArgument.Positive(lambda, nameof(lambda));
        AdaptiveArgument.InRange(lambda, T.Zero, T.One, nameof(lambda));
        AdaptiveArgument.Positive(initCorrMatrix, nameof(initCorrMatrix));
        var factorLength = AdaptiveArgument.Count((long)_kernelSize * _kernelSize, nameof(order));
        _sqrtLambda = T.Sqrt(lambda);
        _sqrtDelta = T.One / T.Sqrt(initCorrMatrix);
        _floor = AdaptiveArgument.Representable<T>(1e-100);
        _r = new T[factorLength];
        _p = new T[_kernelSize];
        _row = new T[_kernelSize + 1];
        _w = new T[_kernelSize];
        ResetState();
    }

    /// <inheritdoc />
    protected override void ResetState()
    {
        Array.Clear(_r);
        for (var i = 0; i < _kernelSize; i++)
        {
            _r[i * _kernelSize + i] = _sqrtDelta;
            _p[i] = _sqrtDelta * _b[i];
            _w[i] = _b[i];
        }
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var n = _kernelSize;
        var y = Push(input, out var offset);
        var fast = AdaptiveArgument.Vectorized<T>(n, context);

        for (var i = 0; i < n; i++)
        {
            if (_b[i] != _w[i])
            {
                for (var k = 0; k < n; k++)
                    _w[k] = _b[k];
                for (var k = 0; k < n; k++)
                    _p[k] = RowDot(k * n + k, k, n - k, fast, context);
                break;
            }
        }

        var x = Regressor(offset);
        var silent = true;
        var finite = true;
        for (var i = 0; i < n; i++)
        {
            _row[i] = x[i];
            silent &= x[i] == T.Zero;
            finite &= T.IsFinite(x[i]);
        }

        if (silent)
            return y;
        if (!finite || !T.IsFinite(desired))
            return y;

        _row[n] = desired;
        for (var i = 0; i < n; i++)
        {
            var ri = i * n;
            var scale = _sqrtLambda;
            if (_r[ri + i] * scale < _floor)
                scale = T.One;

            for (var j = i; j < n; j++)
                _r[ri + j] *= scale;
            _p[i] *= scale;

            var diagonal = _r[ri + i];
            var element = _row[i];
            if (element == T.Zero)
                continue;

            var radius = T.Sqrt(diagonal * diagonal + element * element);
            var c = diagonal / radius;
            var s = element / radius;
            for (var j = i; j < n; j++)
            {
                var rij = _r[ri + j];
                var vj = _row[j];
                _r[ri + j] = c * rij + s * vj;
                _row[j] = c * vj - s * rij;
            }

            var pi = _p[i];
            var vd = _row[n];
            _p[i] = c * pi + s * vd;
            _row[n] = c * vd - s * pi;
        }

        for (var i = n - 1; i >= 0; i--)
        {
            var ri = i * n;
            var sum = _p[i];
            var tail = n - i - 1;
            if (tail > 0)
                sum -= RowDot(ri + i + 1, i + 1, tail, fast, context);
            _w[i] = sum / _r[ri + i];
            SetWeight(i, _w[i]);
        }

        return y;
    }

    private T RowDot(int rOffset, int wOffset, int count, bool fast, ComputingContext? context)
    {
        if (fast)
            return SampleKernels.Dot(_r, rOffset, _w, wOffset, count, context);

        var sum = T.Zero;
        for (var j = 0; j < count; j++)
            sum += _r[rOffset + j] * _w[wOffset + j];
        return sum;
    }
}
