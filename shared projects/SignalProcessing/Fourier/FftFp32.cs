using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Transforms.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>
/// <para>Represents Complex Fast Fourier Transform:</para>
/// <list type="bullet">
///     <item>Direct FFT</item>
///     <item>Inverse FFT</item>
///     <item>Magnitude spectrum</item>
///     <item>Power spectrum</item>
/// </list>
/// </summary>
public class FftFp32 : IComplexTransformFp32
{
    /// <summary>
    /// Gets FFT size.
    /// </summary>
    public int Size => _fftSize;
    private readonly int _fftSize;

    /// <summary>
    /// Precomputed cosines.
    /// </summary>
    private readonly float[] _cosTbl;

    /// <summary>
    /// Precomputed sines.
    /// </summary>
    private readonly float[] _sinTbl;

    /// <summary>
    /// Intermediate buffer storing real parts of spectrum.
    /// </summary>
    private readonly float[] _realSpectrum;

    /// <summary>
    /// Intermediate buffer storing imaginary parts of spectrum.
    /// </summary>
    private readonly float[] _imagSpectrum;

    /// <summary>
    /// Constructs FFT transformer with given <paramref name="fftSize"/>. FFT size must be a power of two.
    /// </summary>
    /// <param name="fftSize">FFT size</param>
    public FftFp32(int fftSize = 512)
    {
        Guard.AgainstNotPowerOfTwo(fftSize, "FFT size");

        _fftSize = fftSize;
        _realSpectrum = new float[fftSize];
        _imagSpectrum = new float[fftSize];

        // int.Log2：勿用 (int)Math.Log —— 部分 2 幂浮点 Log 会略小于整数，表短一格后写表越界。
        var tblSize = int.Log2(fftSize);

        _cosTbl = new float[tblSize];
        _sinTbl = new float[tblSize];

        for (int i = 1, pos = 0; i < _fftSize; i *= 2, pos++)
        {
            _cosTbl[pos] = (float)Math.Cos(2 * Math.PI * i / _fftSize);
            _sinTbl[pos] = (float)Math.Sin(2 * Math.PI * i / _fftSize);
        }
    }

    /// <summary>
    /// Does Fast Fourier Transform in-place.
    /// </summary>
    /// <param name="re">Array of real parts</param>
    /// <param name="im">Array of imaginary parts</param>
    public void Direct(float[] re, float[] im) => Direct(re, im, null);

    /// <summary>
    /// Does Fast Fourier Transform in-place over spans (real/imaginary parts).
    /// </summary>
    /// <param name="re">Span of real parts</param>
    /// <param name="im">Span of imaginary parts</param>
    public void Direct(Span<float> re, Span<float> im) => Direct(re, im, null);

    /// <summary>
    /// Scalar in-place decimation-in-frequency FFT (forward), shared by the array and span overloads.
    /// </summary>
    private void DirectInPlace(Span<float> re, Span<float> im)
    {
        var L = _fftSize;
        var M = _fftSize >> 1;
        var S = _fftSize - 1;
        var ti = 0;
        while (L >= 2)
        {
            var l = L >> 1;
            var u1 = 1.0f;
            var u2 = 0.0f;
            var c = _cosTbl[ti];
            var s = -_sinTbl[ti];
            ti++;
            for (var j = 0; j < l; j++)
            {
                for (var i = j; i < _fftSize; i += L)
                {
                    var p = i + l;
                    var t1 = re[i] + re[p];
                    var t2 = im[i] + im[p];
                    var t3 = re[i] - re[p];
                    var t4 = im[i] - im[p];
                    re[p] = t3 * u1 - t4 * u2;
                    im[p] = t4 * u1 + t3 * u2;
                    re[i] = t1;
                    im[i] = t2;
                }
                var u3 = u1 * c - u2 * s;
                u2 = u2 * c + u1 * s;
                u1 = u3;
            }
            L >>= 1;
        }
        for (int i = 0, j = 0; i < S; i++)
        {
            if (i > j)
            {
                var t1 = re[j];
                var t2 = im[j];
                re[j] = re[i];
                im[j] = im[i];
                re[i] = t1;
                im[i] = t2;
            }
            var k = M;
            while (j >= k)
            {
                j -= k;
                k >>= 1;
            }
            j += k;
        }
    }

    /// <summary>
    /// Does Inverse Fast Fourier Transform in-place.
    /// </summary>
    /// <param name="re">Array of real parts</param>
    /// <param name="im">Array of imaginary parts</param>
    public void Inverse(float[] re, float[] im) => Inverse(re, im, null);

    /// <summary>
    /// Does Inverse Fast Fourier Transform in-place over spans (real/imaginary parts).
    /// </summary>
    /// <param name="re">Span of real parts</param>
    /// <param name="im">Span of imaginary parts</param>
    public void Inverse(Span<float> re, Span<float> im) => Inverse(re, im, null);

    /// <summary>
    /// Scalar in-place decimation-in-frequency FFT (inverse), shared by the array and span overloads.
    /// </summary>
    private void InverseInPlace(Span<float> re, Span<float> im)
    {
        var L = _fftSize;
        var M = _fftSize >> 1;
        var S = _fftSize - 1;
        var ti = 0;
        while (L >= 2)
        {
            var l = L >> 1;
            var u1 = 1.0f;
            var u2 = 0.0f;
            var c = _cosTbl[ti];
            var s = _sinTbl[ti];
            ti++;
            for (var j = 0; j < l; j++)
            {
                for (var i = j; i < _fftSize; i += L)
                {
                    var p = i + l;
                    var t1 = re[i] + re[p];
                    var t2 = im[i] + im[p];
                    var t3 = re[i] - re[p];
                    var t4 = im[i] - im[p];
                    re[p] = t3 * u1 - t4 * u2;
                    im[p] = t4 * u1 + t3 * u2;
                    re[i] = t1;
                    im[i] = t2;
                }
                var u3 = u1 * c - u2 * s;
                u2 = u2 * c + u1 * s;
                u1 = u3;
            }
            L >>= 1;
        }
        for (int i = 0, j = 0; i < S; i++)
        {
            if (i > j)
            {
                var t1 = re[j];
                var t2 = im[j];
                re[j] = re[i];
                im[j] = im[i];
                re[i] = t1;
                im[i] = t2;
            }
            var k = M;
            while (j >= k)
            {
                j -= k;
                k >>= 1;
            }
            j += k;
        }
    }

    /// <summary>
    /// Does normalized Inverse Fast Fourier Transform in-place.
    /// </summary>
    /// <param name="re">Array of real parts</param>
    /// <param name="im">Array of imaginary parts</param>
    public void InverseNorm(float[] re, float[] im) => InverseNorm(re, im, null);

    /// <summary>
    /// Does normalized Inverse Fast Fourier Transform in-place over spans.
    /// </summary>
    /// <param name="re">Span of real parts</param>
    /// <param name="im">Span of imaginary parts</param>
    public void InverseNorm(Span<float> re, Span<float> im) => InverseNorm(re, im, null);

    #region ComputingContext-aware overloads

    /// <summary>
    /// Does Fast Fourier Transform in-place, selecting a scalar / SIMD / parallel kernel
    /// according to <paramref name="context"/> (falls back to <see cref="ComputingContext.Resolve"/> when null).
    /// </summary>
    /// <param name="re">Array of real parts</param>
    /// <param name="im">Array of imaginary parts</param>
    /// <param name="context">Optional execution policy.</param>
    public void Direct(float[] re, float[] im, ComputingContext? context)
    {
        var mode = ComputingContextExecution.Select(context, _fftSize, System.Numerics.Vector.IsHardwareAccelerated, true, DispatchKeys.FftComplex, DispatchCut.Transform, "float");
        if (!FftButterflyFp32.WillAccelerate(mode, _fftSize))
        {
            DirectInPlace(re, im);
            return;
        }

        FftButterflyFp32.Transform(re, im, _fftSize, inverse: false, mode, context);
    }

    /// <summary>
    /// Does Inverse Fast Fourier Transform in-place, selecting a scalar / SIMD / parallel kernel
    /// according to <paramref name="context"/>.
    /// </summary>
    /// <param name="re">Array of real parts</param>
    /// <param name="im">Array of imaginary parts</param>
    /// <param name="context">Optional execution policy.</param>
    public void Inverse(float[] re, float[] im, ComputingContext? context)
    {
        var mode = ComputingContextExecution.Select(context, _fftSize, System.Numerics.Vector.IsHardwareAccelerated, true, DispatchKeys.FftComplex, DispatchCut.Transform, "float");
        if (!FftButterflyFp32.WillAccelerate(mode, _fftSize))
        {
            InverseInPlace(re, im);
            return;
        }

        FftButterflyFp32.Transform(re, im, _fftSize, inverse: true, mode, context);
    }

    /// <summary>
    /// Does normalized Inverse Fast Fourier Transform in-place, honoring <paramref name="context"/>.
    /// </summary>
    /// <param name="re">Array of real parts</param>
    /// <param name="im">Array of imaginary parts</param>
    /// <param name="context">Optional execution policy.</param>
    public void InverseNorm(float[] re, float[] im, ComputingContext? context)
    {
        Inverse(re, im, context);

        for (int i = 0; i < _fftSize; i++)
        {
            re[i] /= _fftSize;
            im[i] /= _fftSize;
        }
    }

    /// <summary>
    /// Forward FFT in place over spans. A null <paramref name="context"/> follows <see cref="ComputingScope"/>.
    /// </summary>
    public void Direct(Span<float> re, Span<float> im, ComputingContext? context)
    {
        float[] reArray = re.ToArray();
        float[] imArray = im.ToArray();
        Direct(reArray, imArray, context);
        reArray.AsSpan(0, re.Length).CopyTo(re);
        imArray.AsSpan(0, im.Length).CopyTo(im);
    }

    /// <summary>
    /// Inverse FFT in place over spans. A null <paramref name="context"/> follows <see cref="ComputingScope"/>.
    /// </summary>
    public void Inverse(Span<float> re, Span<float> im, ComputingContext? context)
    {
        float[] reArray = re.ToArray();
        float[] imArray = im.ToArray();
        Inverse(reArray, imArray, context);
        reArray.AsSpan(0, re.Length).CopyTo(re);
        imArray.AsSpan(0, im.Length).CopyTo(im);
    }

    /// <summary>
    /// Normalized inverse FFT in place over spans. A null <paramref name="context"/> follows <see cref="ComputingScope"/>.
    /// </summary>
    public void InverseNorm(Span<float> re, Span<float> im, ComputingContext? context)
    {
        Inverse(re, im, context);

        for (int i = 0; i < _fftSize; i++)
        {
            re[i] /= _fftSize;
            im[i] /= _fftSize;
        }
    }

    #endregion

    /// <summary>
    /// Does Fast Fourier Transform: 
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void Direct(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
    {
        inRe.FastCopyTo(outRe, inRe.Length);
        inIm.FastCopyTo(outIm, inIm.Length);

        Direct(outRe, outIm, null);
    }

    /// <summary>
    /// Does Fast Fourier Transform:
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void Direct(ReadOnlySpan<float> inRe, ReadOnlySpan<float> inIm, Span<float> outRe, Span<float> outIm)
    {
        inRe.CopyTo(outRe);
        inIm.CopyTo(outIm);

        Direct(outRe, outIm, null);
    }

    /// <summary>
    /// Does normalized Fast Fourier Transform: 
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void DirectNorm(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
    {
        Direct(inRe, inIm, outRe, outIm);
    }

    /// <summary>
    /// Does normalized Fast Fourier Transform:
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void DirectNorm(ReadOnlySpan<float> inRe, ReadOnlySpan<float> inIm, Span<float> outRe, Span<float> outIm)
    {
        Direct(inRe, inIm, outRe, outIm);
    }

    /// <summary>
    /// Does Inverse Fast Fourier Transform: 
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void Inverse(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
    {
        inRe.FastCopyTo(outRe, inRe.Length);
        inIm.FastCopyTo(outIm, inIm.Length);

        Inverse(outRe, outIm, null);
    }

    /// <summary>
    /// Does Inverse Fast Fourier Transform:
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void Inverse(ReadOnlySpan<float> inRe, ReadOnlySpan<float> inIm, Span<float> outRe, Span<float> outIm)
    {
        inRe.CopyTo(outRe);
        inIm.CopyTo(outIm);

        Inverse(outRe, outIm, null);
    }

    /// <summary>
    /// Does normalized Inverse Fast Fourier Transform: 
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void InverseNorm(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
    {
        inRe.FastCopyTo(outRe, inRe.Length);
        inIm.FastCopyTo(outIm, inIm.Length);

        InverseNorm(outRe, outIm, null);
    }

    /// <summary>
    /// Does normalized Inverse Fast Fourier Transform:
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void InverseNorm(ReadOnlySpan<float> inRe, ReadOnlySpan<float> inIm, Span<float> outRe, Span<float> outIm)
    {
        inRe.CopyTo(outRe);
        inIm.CopyTo(outIm);

        InverseNorm(outRe, outIm, null);
    }

    /// <summary>
    /// <para>Computes magnitude spectrum from <paramref name="samples"/>:</para>
    /// <code>
    ///     spectrum = sqrt(re * re + im * im)
    /// </code>
    /// <para>Method fills array <paramref name="spectrum"/>. It must have size at least fftSize/2+1.</para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="spectrum">Magnitude spectrum</param>
    /// <param name="normalize">Normalize by FFT size or not</param>
    public void MagnitudeSpectrum(float[] samples, float[] spectrum, bool normalize = false)
        => MagnitudeSpectrum(samples.AsSpan(), spectrum, normalize);

    /// <summary>
    /// Computes magnitude spectrum from a sample span.
    /// </summary>
    public void MagnitudeSpectrum(ReadOnlySpan<float> samples, float[] spectrum, bool normalize = false)
        => MagnitudeSpectrum(samples, spectrum.AsSpan(), normalize, context: null);

    /// <summary>
    /// Computes magnitude spectrum from a sample span into a destination span.
    /// </summary>
    public void MagnitudeSpectrum(ReadOnlySpan<float> samples, Span<float> spectrum, bool normalize = false)
        => MagnitudeSpectrum(samples, spectrum, normalize, context: null);

    /// <summary>
    /// Computes magnitude spectrum, selecting a CPU kernel for the inner FFT according to <paramref name="context"/>.
    /// </summary>
    public void MagnitudeSpectrum(ReadOnlySpan<float> samples, Span<float> spectrum, bool normalize, ComputingContext? context)
    {
        Array.Clear(_realSpectrum, 0, _fftSize);
        Array.Clear(_imagSpectrum, 0, _fftSize);

        samples.Slice(0, Math.Min(samples.Length, _fftSize)).CopyTo(_realSpectrum);

        Direct(_realSpectrum, _imagSpectrum, context);

        var n = _fftSize / 2;
        float inv = normalize ? 1f / _fftSize : 1f;

        if (normalize)
        {
            spectrum[0] = MathF.Abs(_realSpectrum[0]) * inv;
            spectrum[n] = MathF.Abs(_realSpectrum[n]) * inv;

            for (var i = 1; i < n; i++)
            {
                spectrum[i] = MathF.Sqrt(_realSpectrum[i] * _realSpectrum[i] + _imagSpectrum[i] * _imagSpectrum[i]) * inv;
            }
        }
        else
        {
            spectrum[0] = MathF.Abs(_realSpectrum[0]);
            spectrum[n] = MathF.Abs(_realSpectrum[n]);

            for (var i = 1; i < n; i++)
            {
                spectrum[i] = MathF.Sqrt(_realSpectrum[i] * _realSpectrum[i] + _imagSpectrum[i] * _imagSpectrum[i]);
            }
        }
    }

    /// <summary>
    /// <para>Computes power spectrum from <paramref name="samples"/>:</para>
    /// <code>
    ///     spectrum = (re * re + im * im)
    /// </code>
    /// <para>Method fills array <paramref name="spectrum"/>. It must have size at least fftSize/2+1.</para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="spectrum">Magnitude spectrum</param>
    /// <param name="normalize">Normalize by FFT size or not</param>
    public void PowerSpectrum(float[] samples, float[] spectrum, bool normalize = true)
        => PowerSpectrum(samples.AsSpan(), spectrum, normalize);

    /// <summary>
    /// Computes power spectrum from a sample span.
    /// </summary>
    public void PowerSpectrum(ReadOnlySpan<float> samples, float[] spectrum, bool normalize = true)
        => PowerSpectrum(samples, spectrum.AsSpan(), normalize, context: null);

    /// <summary>
    /// Computes power spectrum from a sample span into a destination span.
    /// </summary>
    public void PowerSpectrum(ReadOnlySpan<float> samples, Span<float> spectrum, bool normalize = true)
        => PowerSpectrum(samples, spectrum, normalize, context: null);

    /// <summary>
    /// Computes power spectrum, selecting a CPU kernel for the inner FFT according to <paramref name="context"/>.
    /// </summary>
    public void PowerSpectrum(ReadOnlySpan<float> samples, Span<float> spectrum, bool normalize, ComputingContext? context)
    {
        Array.Clear(_realSpectrum, 0, _fftSize);
        Array.Clear(_imagSpectrum, 0, _fftSize);

        samples.Slice(0, Math.Min(samples.Length, _fftSize)).CopyTo(_realSpectrum);

        Direct(_realSpectrum, _imagSpectrum, context);

        var n = _fftSize / 2;
        float inv = normalize ? 1f / _fftSize : 1f;

        if (normalize)
        {
            spectrum[0] = _realSpectrum[0] * _realSpectrum[0] * inv;
            spectrum[n] = _realSpectrum[n] * _realSpectrum[n] * inv;

            for (var i = 1; i < n; i++)
            {
                spectrum[i] = (_realSpectrum[i] * _realSpectrum[i] + _imagSpectrum[i] * _imagSpectrum[i]) * inv;
            }
        }
        else
        {
            spectrum[0] = _realSpectrum[0] * _realSpectrum[0];
            spectrum[n] = _realSpectrum[n] * _realSpectrum[n];

            for (var i = 1; i < n; i++)
            {
                spectrum[i] = _realSpectrum[i] * _realSpectrum[i] + _imagSpectrum[i] * _imagSpectrum[i];
            }
        }
    }

    /// <summary>
    /// <para>Computes and returns magnitude spectrum from <paramref name="signal"/>:</para>
    /// <code>
    ///     spectrum = sqrt(re * re + im * im)
    /// </code>
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="normalize">Normalize by FFT size or not</param>
    public SignalFp32 MagnitudeSpectrum(SignalFp32 signal, bool normalize = false)
    {
        var spectrum = new float[_fftSize / 2 + 1];
        MagnitudeSpectrum(signal.Samples, spectrum, normalize);
        return SignalFp32.FromCopy(spectrum, signal.SamplingRate);
    }

    /// <summary>
    /// <para>Computes and returns power spectrum from <paramref name="signal"/>:</para>
    /// <code>
    ///     spectrum = (re * re + im * im)
    /// </code>
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="normalize">Normalize by FFT size or not</param>
    public float[] PowerSpectrum(SignalFp32 signal, bool normalize = true)
    {
        var spectrum = new float[_fftSize / 2 + 1];
        PowerSpectrum(signal.Samples, spectrum, normalize);
        return spectrum;
    }

    /// <summary>
    /// FFT shift in-place. Throws <see cref="ArgumentException"/> if array of <paramref name="samples"/> has odd length.
    /// </summary>
    public static void Shift(float[] samples) => Shift(samples.AsSpan());

    /// <summary>
    /// FFT shift in-place over a span. Throws <see cref="ArgumentException"/> if <paramref name="samples"/> has odd length.
    /// </summary>
    public static void Shift(Span<float> samples)
    {
        if ((samples.Length & 1) == 1)
        {
            throw new ArgumentException("FFT shift is not supported for arrays with odd lengths");
        }

        var mid = samples.Length / 2;

        for (var i = 0; i < samples.Length / 2; i++)
        {
            var shift = i + mid;
            var tmp = samples[i];
            samples[i] = samples[shift];
            samples[shift] = tmp;
        }
    }
}
