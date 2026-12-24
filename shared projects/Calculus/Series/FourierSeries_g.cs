namespace Vorcyc.Mathematics.Calculus.Series;

using System.Numerics;


/// <summary>
/// Provides an instance class for computing Fourier series expansions, supporting generic floating-point types.
/// </summary>
/// <typeparam name="T">The floating-point type, must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class FourierSeries<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly SingleVariableFunction<T> _func;
    private readonly T _period;
    private readonly T _twoOverT;
    private readonly T _twoPiOverT;
    private readonly T _oneThird;
    private readonly T _two;
    private readonly T _four;

    private T[]? _aCoeffs;
    private T[]? _bCoeffs;
    private bool[]? _aValid;
    private bool[]? _bValid;
    private int _coeffSegments = -1;

    private T[]? _fSamples;
    private T[]? _sampleNodes;
    private int _sampleCount = -1;

    /// <summary>
    /// Creates a Fourier series for one period of <paramref name="func"/>.
    /// </summary>
    /// <param name="func">The periodic function.</param>
    /// <param name="period">The period T.</param>
    /// <param name="defaultH">Accepted by the signature and not used. The coefficient integrals use the segment count passed to <see cref="Calculate"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public FourierSeries(SingleVariableFunction<T> func, T period, T defaultH)
    {
        _func = func ?? throw new ArgumentNullException(nameof(func));
        _period = period;
        _ = defaultH;
        _twoOverT = T.CreateChecked(2) / period;
        _twoPiOverT = T.CreateChecked(2 * Math.PI) / period;
        _oneThird = T.One / T.CreateChecked(3);
        _two = T.CreateChecked(2);
        _four = T.CreateChecked(4);
    }

    /// <summary>
    /// Evaluates the truncated Fourier series at <paramref name="x"/>.
    /// </summary>
    /// <param name="x">The evaluation point.</param>
    /// <param name="order">The highest harmonic retained. It must be non-negative.</param>
    /// <param name="segments">The number of panels used to integrate the coefficients.</param>
    /// <returns>The partial sum through harmonic <paramref name="order"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="order"/> is negative, or when coefficient integration rejects <paramref name="segments"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when a computed coefficient is not finite.</exception>
    public T Calculate(T x, int order = 5, int segments = 1000)
    {
        if (order < 0) throw new ArgumentException("Order must be greater than or equal to 0.", nameof(order));

        EnsureSamples(segments);

        T sum = GetFourierCoefficient(true, 0, segments) / _two;

        for (int n = 1; n <= order; n++)
        {
            T a_n = GetFourierCoefficient(true, n, segments);
            T b_n = GetFourierCoefficient(false, n, segments);
            T nOmegaX = T.CreateChecked(n) * _twoPiOverT * x;
            sum += a_n * T.Cos(nOmegaX) + b_n * T.Sin(nOmegaX);
        }
        return sum;
    }

    /// <summary>
    /// Gets the Fourier series coefficient (aₙ or bₙ).
    /// </summary>
    /// <param name="isCosine">true for the cosine coefficient aₙ, false for the sine coefficient bₙ.</param>
    /// <param name="n">The harmonic order.</param>
    /// <param name="segments">The number of integration segments, default is 1000.</param>
    /// <returns>The <paramref name="n"/>th-order Fourier coefficient.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="n"/> is less than 0 or <paramref name="segments"/> is less than 1.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the integration result is invalid.</exception>
    public T GetFourierCoefficient(bool isCosine, int n, int segments = 1000)
    {
        if (n < 0) throw new ArgumentException("Order must be greater than or equal to 0.", nameof(n));
        if (segments < 1) throw new ArgumentException("Segment count must be greater than or equal to 1.", nameof(segments));

        EnsureSamples(segments);
        InvalidateCoeffCacheIfSegmentsChanged(segments);

        ref T slot = ref GetCoeffSlot(isCosine, n);
        ref bool valid = ref GetValidFlag(isCosine, n);
        if (!valid)
        {
            T coeff = IntegrateTrigProduct(n, isCosine);
            if (T.IsNaN(coeff) || T.IsInfinity(coeff))
                throw new InvalidOperationException($"Fourier coefficient a_{n} or b_{n} computation result is invalid.");

            slot = coeff;
            valid = true;
        }
        return slot;
    }

    /// <summary>
    /// Returns a function that evaluates the truncated Fourier series.
    /// </summary>
    /// <param name="order">The highest harmonic retained.</param>
    /// <param name="segments">The number of panels used to integrate the coefficients.</param>
    /// <returns>A function of the evaluation point. Evaluating it uses <see cref="Calculate"/>.</returns>
    public SingleVariableFunction<T> GetSeries(int order = 5, int segments = 1000)
    {
        return x => Calculate(x, order, segments);
    }

    /// <summary>
    /// Discards cached Fourier coefficients and integrand samples.
    /// </summary>
    public void ClearCache()
    {
        _coeffSegments = -1;
        _aValid?.AsSpan().Clear();
        _bValid?.AsSpan().Clear();
        _sampleCount = -1;
    }

    private void InvalidateCoeffCacheIfSegmentsChanged(int segments)
    {
        if (_coeffSegments == segments)
            return;

        _coeffSegments = segments;
        _aValid?.AsSpan().Clear();
        _bValid?.AsSpan().Clear();
    }

    private ref T GetCoeffSlot(bool isCosine, int n)
    {
        int need = n + 1;
        if (isCosine)
        {
            if (_aCoeffs is null || _aCoeffs.Length < need)
            {
                int newLen = Math.Max(need, (_aCoeffs?.Length ?? 0) * 2);
                Array.Resize(ref _aCoeffs, newLen);
                Array.Resize(ref _aValid, newLen);
            }
            return ref _aCoeffs[n];
        }

        if (_bCoeffs is null || _bCoeffs.Length < need)
        {
            int newLen = Math.Max(need, (_bCoeffs?.Length ?? 0) * 2);
            Array.Resize(ref _bCoeffs, newLen);
            Array.Resize(ref _bValid, newLen);
        }
        return ref _bCoeffs[n];
    }

    private ref bool GetValidFlag(bool isCosine, int n) =>
        ref (isCosine ? _aValid! : _bValid!)[n];

    private void EnsureSamples(int segments)
    {
        int n = segments % 2 == 0 ? segments : segments + 1;
        if (_fSamples != null && _sampleCount == n)
            return;

        _sampleCount = n;
        int nodeCount = n + 1;
        if (_fSamples == null || _fSamples.Length < nodeCount)
        {
            _fSamples = new T[nodeCount];
            _sampleNodes = new T[nodeCount];
        }

        T h = _period / T.CreateChecked(n);
        for (int j = 0; j <= n; j++)
        {
            T x = T.CreateChecked(j) * h;
            _sampleNodes![j] = x;
            _fSamples[j] = _func(x);
        }
    }

    private T IntegrateTrigProduct(int n, bool isCosine)
    {
        int nSeg = _sampleCount;
        T h = _period / T.CreateChecked(nSeg);
        T nOmega = T.CreateChecked(n) * _twoPiOverT;

        T EvalTrig(T x) => isCosine ? T.Cos(nOmega * x) : T.Sin(nOmega * x);

        T g0 = _fSamples![0] * EvalTrig(_sampleNodes![0]);
        T gn = _fSamples[nSeg] * EvalTrig(_sampleNodes[nSeg]);
        T sum = g0 + gn;

        for (int j = 1; j < nSeg; j++)
        {
            T g = _fSamples[j] * EvalTrig(_sampleNodes[j]);
            sum += (j & 1) == 1 ? _four * g : _two * g;
        }

        return sum * h * _oneThird * _twoOverT;
    }
}
