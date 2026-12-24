namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;
using Vorcyc.Mathematics.Numerics;


/// <summary>Complex RLS in <typeparamref name="T"/>. The Hermitian inverse correlation matrix stays in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class ComplexRlsFilter<T> : ComplexAdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _lambda;
    private readonly T _initCorrMatrix;
    private readonly T _maxTrace;
    private readonly T[] _pRe;
    private readonly T[] _pIm;
    private readonly T[] _xRe;
    private readonly T[] _xIm;
    private readonly T[] _gRe;
    private readonly T[] _gIm;

    /// <summary>Constructs a complex RLS filter.</summary>
    public ComplexRlsFilter(int order, T lambda, T initCorrMatrix) : base(order)
    {
        AdaptiveArgument.Positive(lambda, nameof(lambda));
        AdaptiveArgument.InRange(lambda, T.Zero, T.One, nameof(lambda));
        AdaptiveArgument.Positive(initCorrMatrix, nameof(initCorrMatrix));
        var matrixLength = AdaptiveArgument.Count((long)order * order, nameof(order));
        _lambda = lambda;
        _initCorrMatrix = initCorrMatrix;
        var trace = T.CreateTruncating(order) * initCorrMatrix * AdaptiveArgument.GrowthFactor<T>();
        _maxTrace = T.IsFinite(trace) && trace > T.Zero ? trace : T.MaxValue / T.CreateTruncating(16);
        _pRe = new T[matrixLength];
        _pIm = new T[matrixLength];
        _xRe = new T[order];
        _xIm = new T[order];
        _gRe = new T[order];
        _gIm = new T[order];
        ResetState();
    }

    /// <inheritdoc />
    protected override void ResetState()
    {
        Array.Clear(_pRe);
        Array.Clear(_pIm);
        for (var i = 0; i < Order; i++)
            _pRe[i * Order + i] = _initCorrMatrix;
    }

    /// <inheritdoc />
    public override Complex<T> Process(Complex<T> input, Complex<T> desired, ComputingContext? context = null)
    {
        var n = Order;
        var offset = Push(input);
        var x = Regressor(offset);
        var yRe = T.Zero;
        var yIm = T.Zero;
        var silent = true;
        for (var i = 0; i < n; i++)
        {
            var xr = x[i].Real;
            var xi = x[i].Imaginary;
            _xRe[i] = xr;
            _xIm[i] = xi;
            yRe += _h[i].Real * xr - _h[i].Imaginary * xi;
            yIm += _h[i].Real * xi + _h[i].Imaginary * xr;
            silent &= xr == T.Zero && xi == T.Zero;
        }

        var y = new Complex<T>(yRe, yIm);
        if (silent)
            return y;

        var eRe = desired.Real - yRe;
        var eIm = desired.Imaginary - yIm;
        if (!T.IsFinite(eRe) || !T.IsFinite(eIm))
            return y;

        var fast = AdaptiveArgument.Vectorized<T>(n, context);
        if (fast)
            GainVectorized(n, context);
        else
            GainScalar(n);

        var den = _lambda;
        for (var k = 0; k < n; k++)
            den += _xRe[k] * _gRe[k] - _xIm[k] * _gIm[k];

        var invDen = T.One / den;
        var invLambda = T.One / _lambda;
        var trace = T.Zero;
        for (var i = 0; i < n; i++)
        {
            var row = i * n;
            for (var j = i; j < n; j++)
            {
                var ar = _gRe[i] * _gRe[j] + _gIm[i] * _gIm[j];
                var ai = _gIm[i] * _gRe[j] - _gRe[i] * _gIm[j];
                var vr = (_pRe[row + j] - ar * invDen) * invLambda;
                var vi = j == i ? T.Zero : (_pIm[row + j] - ai * invDen) * invLambda;
                _pRe[row + j] = vr;
                _pIm[row + j] = vi;
                _pRe[j * n + i] = vr;
                _pIm[j * n + i] = -vi;
            }
            trace += _pRe[row + i];
        }

        if (trace > _maxTrace)
        {
            var scale = _maxTrace / trace;
            for (var i = 0; i < _pRe.Length; i++)
            {
                _pRe[i] *= scale;
                _pIm[i] *= scale;
            }
        }

        for (var i = 0; i < n; i++)
        {
            var kr = _gRe[i] * invDen;
            var ki = _gIm[i] * invDen;
            _h[i].Real += kr * eRe - ki * eIm;
            _h[i].Imaginary += kr * eIm + ki * eRe;
        }

        return y;
    }

    private void GainScalar(int n)
    {
        for (var i = 0; i < n; i++)
        {
            var sr = T.Zero;
            var si = T.Zero;
            var row = i * n;
            for (var k = 0; k < n; k++)
            {
                var pr = _pRe[row + k];
                var pi = _pIm[row + k];
                var fr = _xRe[k];
                var fi = -_xIm[k];
                sr += pr * fr - pi * fi;
                si += pr * fi + pi * fr;
            }
            _gRe[i] = sr;
            _gIm[i] = si;
        }
    }

    private void GainVectorized(int n, ComputingContext? context)
    {
        var phiRe = _xRe;
        var phiIm = new T[n];
        for (var k = 0; k < n; k++)
            phiIm[k] = -_xIm[k];

        for (var i = 0; i < n; i++)
        {
            var row = i * n;
            var sr = SampleKernels.Dot(_pRe, row, phiRe, 0, n, context) - SampleKernels.Dot(_pIm, row, phiIm, 0, n, context);
            var si = SampleKernels.Dot(_pRe, row, phiIm, 0, n, context) + SampleKernels.Dot(_pIm, row, phiRe, 0, n, context);
            _gRe[i] = sr;
            _gIm[i] = si;
        }
    }
}
