using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.Calculus.Series;

/// <summary>Fourier series estimated from periodic samples in <typeparamref name="T"/>.</summary>
public sealed class FourierSeriesFromSamples<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    readonly T[] _samples;
    readonly T _period;
    readonly int _sampleCount;
    readonly T[] _realSpectrum;
    readonly T[] _imagSpectrum;
    readonly T _cosScale;
    readonly T _sinScale;
    readonly T _twoPiOverPeriod;
    T[]? _aCoeffs;
    T[]? _bCoeffs;
    int _cachedMaxOrder = -1;

    /// <summary>Creates an estimator from one period of samples.</summary>
    public FourierSeriesFromSamples(ReadOnlySpan<T> samples, T period)
    {
        if (samples.IsEmpty) throw new ArgumentException("Samples cannot be empty.", nameof(samples));
        if (period <= T.Zero) throw new ArgumentException("Period must be positive.", nameof(period));
        if (!samples.Length.IsPowerOf2)
            throw new ArgumentException("Sample count must be a power of 2.", nameof(samples));

        _sampleCount = samples.Length;
        _period = period;
        _samples = samples.ToArray();
        _realSpectrum = new T[_sampleCount];
        _imagSpectrum = new T[_sampleCount];
        _cosScale = T.CreateTruncating(2) / T.CreateTruncating(_sampleCount);
        _sinScale = -_cosScale;
        _twoPiOverPeriod = T.CreateTruncating(2) * T.Pi / _period;
        _samples.CopyTo(_realSpectrum, 0);
        Array.Clear(_imagSpectrum);
        if (typeof(T) == typeof(float))
        {
            var fft = new FftFp32(_sampleCount);
            fft.Direct((float[])(object)_realSpectrum, (float[])(object)_imagSpectrum);
        }
        else if (typeof(T) == typeof(double))
        {
            var fft = new FftFp64(_sampleCount);
            fft.Direct((double[])(object)_realSpectrum, (double[])(object)_imagSpectrum);
        }
        else
        {
            throw new NotSupportedException("FourierSeriesFromSamples<T> supports float and double only.");
        }
    }

    /// <summary>Sample count.</summary>
    public int SampleCount => _sampleCount;

    /// <summary>Period.</summary>
    public T Period => _period;

    /// <summary>Cosine coefficient a_n.</summary>
    public T GetCosineCoefficient(int n)
    {
        ValidateHarmonic(n);
        EnsureHarmonicCoeffs(n);
        return _aCoeffs![n];
    }

    /// <summary>Sine coefficient b_n.</summary>
    public T GetSineCoefficient(int n)
    {
        ValidateHarmonic(n);
        EnsureHarmonicCoeffs(n);
        return _bCoeffs![n];
    }

    /// <summary>Reconstructs f(x) through the given order.</summary>
    public T Evaluate(T x, int order)
    {
        if (order < 0) throw new ArgumentException("Order must be non-negative.", nameof(order));
        EnsureHarmonicCoeffs(order);
        T sum = _aCoeffs![0] * T.CreateTruncating(0.5);
        for (int n = 1; n <= order; n++)
        {
            T angle = T.CreateTruncating(n) * _twoPiOverPeriod * x;
            sum += _aCoeffs[n] * T.Cos(angle) + _bCoeffs![n] * T.Sin(angle);
        }

        return sum;
    }

    void EnsureHarmonicCoeffs(int order)
    {
        if (_cachedMaxOrder >= order)
            return;
        int need = order + 1;
        if (_aCoeffs is null || _aCoeffs.Length < need)
        {
            _aCoeffs = new T[need];
            _bCoeffs = new T[need];
            _cachedMaxOrder = -1;
        }

        int start = _cachedMaxOrder + 1;
        for (int n = start; n <= order; n++)
        {
            if (n == 0)
            {
                _aCoeffs[0] = _cosScale * _realSpectrum[0];
                _bCoeffs![0] = T.Zero;
                continue;
            }

            _aCoeffs[n] = _cosScale * _realSpectrum[n];
            _bCoeffs![n] = _sinScale * _imagSpectrum[n];
        }

        _cachedMaxOrder = order;
    }

    void ValidateHarmonic(int n)
    {
        if (n < 0) throw new ArgumentException("Harmonic order must be non-negative.", nameof(n));
        if (n > _sampleCount / 2)
            throw new ArgumentException($"Harmonic order cannot exceed {_sampleCount / 2}.", nameof(n));
    }
}
