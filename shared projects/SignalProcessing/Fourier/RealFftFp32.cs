using Vorcyc.Mathematics.SignalProcessing.Transforms.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>
/// <para>Represents Complex Fast Fourier Transform (for real-valued input):</para>
/// <list type="bullet">
///     <item>Direct FFT for real-valued input</item>
///     <item>Inverse FFT with real-valued output</item>
///     <item>Magnitude spectrum</item>
///     <item>Power spectrum</item>
/// </list>
/// </summary>
public class RealFftFp32 : IComplexTransformFp32
{
    /// <summary>
    /// Gets FFT size.
    /// </summary>
    public int Size => _fftSize == 0 ? 1 : _fftSize * 2;

    /// <summary>
    /// Half of FFT size (for calculations).
    /// </summary>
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
    /// Precomputed coefficients.
    /// </summary>
    private readonly float[] _ar, _br, _ai, _bi;

    // Internal buffers

    private readonly float[] _re;
    private readonly float[] _im;
    private readonly float[] _realSpectrum;
    private readonly float[] _imagSpectrum;

    /// <summary>
    /// Constructs FFT transformer with given <paramref name="size"/>. FFT size must be a power of two.
    /// </summary>
    /// <param name="size">FFT size</param>
    public RealFftFp32(int size)
    {
        Guard.AgainstNotPowerOfTwo(size, "Size of FFT");

        _fftSize = size / 2;

        _re = new float[_fftSize];
        _im = new float[_fftSize];

        _realSpectrum = new float[_fftSize + 1];
        _imagSpectrum = new float[_fftSize + 1];

        // precompute coefficients:
        // int.Log2：勿用 (int)MathF.Log —— 部分 2 幂浮点 Log 会略小于整数，表短一格后写表越界。
        var tblSize = int.Log2(_fftSize);

        _cosTbl = new float[tblSize];
        _sinTbl = new float[tblSize];

        for (int i = 1, pos = 0; i < _fftSize; i *= 2, pos++)
        {
            _cosTbl[pos] = MathF.Cos(2 * ConstantsFp32.Pi * i / _fftSize);
            _sinTbl[pos] = MathF.Sin(2 * ConstantsFp32.Pi * i / _fftSize);
        }

        _ar = new float[_fftSize];
        _br = new float[_fftSize];
        _ai = new float[_fftSize];
        _bi = new float[_fftSize];

        var f = ConstantsFp32.Pi / _fftSize;

        for (var i = 0; i < _fftSize; i++)
        {
            _ar[i] = (0.5f * (1 - MathF.Sin(f * i)));
            _ai[i] = (-0.5f * MathF.Cos(f * i));
            _br[i] = (0.5f * (1 + MathF.Sin(f * i)));
            _bi[i] = (0.5f * MathF.Cos(f * i));
        }
    }

    /// <summary>
    /// <para>
    /// Does Fast Fourier Transform: 
    /// real <paramref name="input"/> -> complex (<paramref name="re"/>, <paramref name="im"/>).
    /// </para>
    /// </summary>
    /// <param name="input">Input data (real)</param>
    /// <param name="re">Output data (real parts)</param>
    /// <param name="im">Output data (imaginary parts)</param>
    public void Direct(float[] input, float[] re, float[] im)
        => Direct(input, re, im, context: null);

    /// <summary>
    /// <para>
    /// Does Fast Fourier Transform: real <paramref name="input"/> -> complex (<paramref name="re"/>, <paramref name="im"/>),
    /// selecting a scalar / SIMD / parallel kernel for the inner half-size complex FFT according to <paramref name="context"/>.
    /// </para>
    /// </summary>
    /// <param name="input">Input data (real)</param>
    /// <param name="re">Output data (real parts)</param>
    /// <param name="im">Output data (imaginary parts)</param>
    /// <param name="context">Optional execution policy.</param>
    public void Direct(float[] input, float[] re, float[] im, ComputingContext? context = null)
        => Direct((ReadOnlySpan<float>)input, re, im, context);

    /// <summary>
    /// <para>
    /// Does Fast Fourier Transform: real <paramref name="input"/> -> complex (<paramref name="re"/>, <paramref name="im"/>),
    /// selecting a scalar / SIMD / parallel kernel for the inner half-size complex FFT according to <paramref name="context"/>.
    /// </para>
    /// </summary>
    /// <param name="input">Input data (real)</param>
    /// <param name="re">Output data (real parts)</param>
    /// <param name="im">Output data (imaginary parts)</param>
    /// <param name="context">Optional execution policy.</param>
    public void Direct(ReadOnlySpan<float> input, Span<float> re, Span<float> im, ComputingContext? context = null)
    {
        if (_fftSize == 0)
        {
            // Size == 1 base case: a single real sample is its own (real) DC coefficient.
            re[0] = input[0];
            im[0] = 0f;
            return;
        }

        // do half-size complex FFT:

        for (int i = 0, k = 0; i < _fftSize; i++)
        {
            _re[i] = input[k++];
            _im[i] = input[k++];
        }

        var mode = ComputingContextExecution.Select(context, Size, System.Numerics.Vector.IsHardwareAccelerated, true, DispatchKeys.FftReal, DispatchCut.Transform, "float");
        HalfSizeButterfly(inverse: false, mode, context);

        // do the last step:

        re[0] = _re[0] * _ar[0] - _im[0] * _ai[0] + _re[0] * _br[0] + _im[0] * _bi[0];
        im[0] = _im[0] * _ar[0] + _re[0] * _ai[0] + _re[0] * _bi[0] - _im[0] * _br[0];

        for (var k = 1; k < _fftSize; k++)
        {
            re[k] = _re[k] * _ar[k] - _im[k] * _ai[k] + _re[_fftSize - k] * _br[k] + _im[_fftSize - k] * _bi[k];
            im[k] = _im[k] * _ar[k] + _re[k] * _ai[k] + _re[_fftSize - k] * _bi[k] - _im[_fftSize - k] * _br[k];
        }

        re[_fftSize] = _re[0] - _im[0];
        im[_fftSize] = 0;
    }

    /// <summary>
    /// <para>
    /// Does Inverse Fast Fourier Transform: 
    /// complex (<paramref name="re"/>, <paramref name="im"/>) -> real <paramref name="output"/>.
    /// </para>
    /// </summary>
    /// <param name="re">Input data (real parts)</param>
    /// <param name="im">Input data (imaginary parts)</param>
    /// <param name="output">Output data (real)</param>
    public void Inverse(float[] re, float[] im, float[] output)
        => Inverse(re, im, output, context: null);

    /// <summary>
    /// <para>
    /// Does Inverse Fast Fourier Transform: complex (<paramref name="re"/>, <paramref name="im"/>) -> real <paramref name="output"/>,
    /// selecting a scalar / SIMD / parallel kernel for the inner half-size complex FFT according to <paramref name="context"/>.
    /// </para>
    /// </summary>
    /// <param name="re">Input data (real parts)</param>
    /// <param name="im">Input data (imaginary parts)</param>
    /// <param name="output">Output data (real)</param>
    /// <param name="context">Optional execution policy.</param>
    public void Inverse(float[] re, float[] im, float[] output, ComputingContext? context = null)
        => Inverse((ReadOnlySpan<float>)re, im, output, context);

    /// <summary>
    /// <para>
    /// Does Inverse Fast Fourier Transform: complex (<paramref name="re"/>, <paramref name="im"/>) -> real <paramref name="output"/>,
    /// selecting a scalar / SIMD / parallel kernel for the inner half-size complex FFT according to <paramref name="context"/>.
    /// </para>
    /// </summary>
    /// <param name="re">Input data (real parts)</param>
    /// <param name="im">Input data (imaginary parts)</param>
    /// <param name="output">Output data (real)</param>
    /// <param name="context">Optional execution policy.</param>
    public void Inverse(ReadOnlySpan<float> re, ReadOnlySpan<float> im, Span<float> output, ComputingContext? context = null)
    {
        if (_fftSize == 0)
        {
            // Size == 1 base case: the single DC coefficient reconstructs the one real sample.
            output[0] = re[0];
            return;
        }

        // do the first step:

        for (var k = 0; k < _fftSize; k++)
        {
            _re[k] = re[k] * _ar[k] + im[k] * _ai[k] + re[_fftSize - k] * _br[k] - im[_fftSize - k] * _bi[k];
            _im[k] = im[k] * _ar[k] - re[k] * _ai[k] - re[_fftSize - k] * _bi[k] - im[_fftSize - k] * _br[k];
        }

        // do half-size complex FFT:

        var mode = ComputingContextExecution.Select(context, Size, System.Numerics.Vector.IsHardwareAccelerated, true, DispatchKeys.FftReal, DispatchCut.Transform, "float");
        HalfSizeButterfly(inverse: true, mode, context);

        // fill output:

        for (int i = 0, k = 0; i < _fftSize; i++)
        {
            output[k++] = _re[i] * 2;
            output[k++] = _im[i] * 2;
        }
    }

    /// <summary>
    /// <para>
    /// Does normalized Inverse Fast Fourier Transform: 
    /// complex (<paramref name="re"/>, <paramref name="im"/>) -> real <paramref name="output"/>.
    /// </para>
    /// </summary>
    /// <param name="re">Input data (real parts)</param>
    /// <param name="im">Input data (imaginary parts)</param>
    /// <param name="output">Output data (real)</param>
    public void InverseNorm(float[] re, float[] im, float[] output)
        => InverseNorm(re, im, output, context: null);

    /// <summary>
    /// <para>
    /// Does normalized Inverse Fast Fourier Transform: complex (<paramref name="re"/>, <paramref name="im"/>) -> real <paramref name="output"/>,
    /// selecting a scalar / SIMD / parallel kernel for the inner half-size complex FFT according to <paramref name="context"/>.
    /// </para>
    /// </summary>
    /// <param name="re">Input data (real parts)</param>
    /// <param name="im">Input data (imaginary parts)</param>
    /// <param name="output">Output data (real)</param>
    /// <param name="context">Optional execution policy.</param>
    public void InverseNorm(float[] re, float[] im, float[] output, ComputingContext? context = null)
        => InverseNorm((ReadOnlySpan<float>)re, im, output, context);

    /// <summary>
    /// <para>
    /// Does normalized Inverse Fast Fourier Transform: complex (<paramref name="re"/>, <paramref name="im"/>) -> real <paramref name="output"/>,
    /// selecting a scalar / SIMD / parallel kernel for the inner half-size complex FFT according to <paramref name="context"/>.
    /// </para>
    /// </summary>
    /// <param name="re">Input data (real parts)</param>
    /// <param name="im">Input data (imaginary parts)</param>
    /// <param name="output">Output data (real)</param>
    /// <param name="context">Optional execution policy.</param>
    public void InverseNorm(ReadOnlySpan<float> re, ReadOnlySpan<float> im, Span<float> output, ComputingContext? context = null)
    {
        if (_fftSize == 0)
        {
            // Size == 1 base case: the single DC coefficient reconstructs the one real sample.
            output[0] = re[0];
            return;
        }

        // do the first step:

        for (var k = 0; k < _fftSize; k++)
        {
            _re[k] = re[k] * _ar[k] + im[k] * _ai[k] + re[_fftSize - k] * _br[k] - im[_fftSize - k] * _bi[k];
            _im[k] = im[k] * _ar[k] - re[k] * _ai[k] - re[_fftSize - k] * _bi[k] - im[_fftSize - k] * _br[k];
        }

        // do half-size complex FFT:

        var mode = ComputingContextExecution.Select(context, Size, System.Numerics.Vector.IsHardwareAccelerated, true, DispatchKeys.FftReal, DispatchCut.Transform, "float");
        HalfSizeButterfly(inverse: true, mode, context);

        // fill output with normalization:

        for (int i = 0, k = 0; i < _fftSize; i++)
        {
            output[k++] = _re[i] / _fftSize;
            output[k++] = _im[i] / _fftSize;
        }
    }

    /// <summary>
    /// Runs the inner half-size complex FFT over the internal <see cref="_re"/>/<see cref="_im"/> buffers,
    /// dispatching to the shared SIMD/parallel <see cref="FftButterflyFp32"/> kernel when it is beneficial,
    /// otherwise falling back to the original scalar butterfly that uses the precomputed twiddle tables.
    /// </summary>
    /// <param name="inverse">Direction of the transform (Direct uses s = -sin, Inverse uses s = +sin).</param>
    /// <param name="mode">Resolved CPU execution mode.</param>
    /// <param name="context">Optional execution policy (for parallel dispatch).</param>
    private void HalfSizeButterfly(bool inverse, CpuExecutionMode mode, ComputingContext? context)
    {
        if (FftButterflyFp32.WillAccelerate(mode, _fftSize))
        {
            FftButterflyFp32.Transform(_re, _im, _fftSize, inverse, mode, context);
            return;
        }

        // original scalar path using precomputed twiddle tables:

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
            var s = inverse ? _sinTbl[ti] : -_sinTbl[ti];
            ti++;
            for (var j = 0; j < l; j++)
            {
                for (var i = j; i < _fftSize; i += L)
                {
                    var p = i + l;
                    var t1 = _re[i] + _re[p];
                    var t2 = _im[i] + _im[p];
                    var t3 = _re[i] - _re[p];
                    var t4 = _im[i] - _im[p];
                    _re[p] = t3 * u1 - t4 * u2;
                    _im[p] = t4 * u1 + t3 * u2;
                    _re[i] = t1;
                    _im[i] = t2;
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
                var t1 = _re[j];
                var t2 = _im[j];
                _re[j] = _re[i];
                _im[j] = _im[i];
                _re[i] = t1;
                _im[i] = t2;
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
    /// <para>
    /// Does Fast Fourier Transform: 
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </para>
    /// <para><paramref name="inIm"/> is ignored.</para>
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void Direct(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
    {
        Direct(inRe, outRe, outIm);
    }

    /// <summary>
    /// <para>
    /// Does normalized Fast Fourier Transform: 
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </para>
    /// <para><paramref name="inIm"/> is ignored.</para>
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void DirectNorm(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
    {
        Direct(inRe, outRe, outIm);
    }

    /// <summary>
    /// <para>
    /// Does Inverse Fast Fourier Transform: 
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </para>
    /// <para><paramref name="outIm"/> is ignored.</para>
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void Inverse(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
    {
        Inverse(inRe, inIm, outRe);
    }

    /// <summary>
    /// <para>
    /// Does normalized Inverse Fast Fourier Transform: 
    /// complex (<paramref name="inRe"/>, <paramref name="inIm"/>) -> complex(<paramref name="outRe"/>, <paramref name="outIm"/>).
    /// </para>
    /// <para><paramref name="outIm"/> is ignored.</para>
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void InverseNorm(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
    {
        InverseNorm(inRe, inIm, outRe);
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
        => MagnitudeSpectrum(samples, spectrum.AsSpan(), normalize);

    /// <summary>
    /// Computes magnitude spectrum from a sample span into a destination span.
    /// </summary>
    public void MagnitudeSpectrum(ReadOnlySpan<float> samples, Span<float> spectrum, bool normalize = false)
        => MagnitudeSpectrum(samples, spectrum, normalize, context: null);

    /// <summary>Magnitude spectrum with optional <paramref name="context"/> for the inner FFT.</summary>
    public void MagnitudeSpectrum(ReadOnlySpan<float> samples, Span<float> spectrum, bool normalize, ComputingContext? context = null)
    {
        DirectFromSpan(samples, context);

        // Since for realFFT: im[0] = im[fftSize/2] = 0
        // we don't process separately these elements (like in case of FFT)

        float inv = normalize ? 1f / Size : 1f;
        if (normalize)
        {
            for (var i = 0; i < spectrum.Length; i++)
            {
                spectrum[i] = MathF.Sqrt(_realSpectrum[i] * _realSpectrum[i] + _imagSpectrum[i] * _imagSpectrum[i]) * inv;
            }
        }
        else
        {
            for (var i = 0; i < spectrum.Length; i++)
            {
                spectrum[i] = MathF.Sqrt(_realSpectrum[i] * _realSpectrum[i] + _imagSpectrum[i] * _imagSpectrum[i]);
            }
        }
    }

    /// <summary>
    /// <para>Computes power spectrum from <paramref name="samples"/>:</para>
    /// <code>
    ///     spectrum = sqrt(re * re + im * im)
    /// </code>
    /// <para>Method fills array <paramref name="spectrum"/>. It must have size at least fftSize/2+1.</para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="spectrum">Magnitude spectrum</param>
    /// <param name="normalize">Normalize by FFT size or not</param>
    public void PowerSpectrum(float[] samples, float[] spectrum, bool normalize = true)
        => PowerSpectrum(samples.AsSpan(), spectrum.AsSpan(), normalize, context: null);

    /// <summary>
    /// Computes power spectrum from a sample array, honoring <paramref name="context"/> for the inner FFT.
    /// </summary>
    public void PowerSpectrum(float[] samples, float[] spectrum, bool normalize, ComputingContext? context = null)
        => PowerSpectrum(samples.AsSpan(), spectrum.AsSpan(), normalize, context);

    /// <summary>
    /// Computes power spectrum from a sample span.
    /// </summary>
    public void PowerSpectrum(ReadOnlySpan<float> samples, float[] spectrum, bool normalize = true)
        => PowerSpectrum(samples, spectrum.AsSpan(), normalize, context: null);

    /// <summary>
    /// Computes power spectrum from a sample span, honoring <paramref name="context"/> for the inner FFT.
    /// </summary>
    public void PowerSpectrum(ReadOnlySpan<float> samples, float[] spectrum, bool normalize, ComputingContext? context = null)
        => PowerSpectrum(samples, spectrum.AsSpan(), normalize, context);

    /// <summary>
    /// Computes power spectrum from a sample span into a destination span.
    /// </summary>
    public void PowerSpectrum(ReadOnlySpan<float> samples, Span<float> spectrum, bool normalize = true)
        => PowerSpectrum(samples, spectrum, normalize, context: null);

    /// <summary>
    /// Computes power spectrum from a sample span into a destination span,
    /// selecting a scalar / SIMD / parallel kernel for the inner half-size complex FFT according to <paramref name="context"/>.
    /// </summary>
    public void PowerSpectrum(ReadOnlySpan<float> samples, Span<float> spectrum, bool normalize, ComputingContext? context = null)
    {
        DirectFromSpan(samples, context);

        // Since for realFFT: im[0] = im[fftSize/2] = 0
        // we don't process separately these elements (like in case of FFT)

        if (normalize)
        {
            float inv = 1f / Size;
            for (var i = 0; i < spectrum.Length; i++)
            {
                spectrum[i] = (_realSpectrum[i] * _realSpectrum[i] + _imagSpectrum[i] * _imagSpectrum[i]) * inv;
            }
        }
        else
        {
            for (var i = 0; i < spectrum.Length; i++)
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
        var spectrum = new float[_fftSize + 1];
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
    public SignalFp32 PowerSpectrum(SignalFp32 signal, bool normalize = true)
    {
        var spectrum = new float[_fftSize + 1];
        PowerSpectrum(signal.Samples, spectrum, normalize);
        return SignalFp32.FromCopy(spectrum, signal.SamplingRate);
    }

    /// <summary>
    /// Computes and returns power spectrum array from <paramref name="signal"/>.
    /// </summary>
    public float[] PowerSpectrumArray(SignalFp32 signal, bool normalize = true)
    {
        var spectrum = new float[_fftSize + 1];
        PowerSpectrum(signal.Samples, spectrum, normalize);
        return spectrum;
    }

    private void DirectFromSpan(ReadOnlySpan<float> samples, ComputingContext? context = null)
    {
        var buffer = new float[Size];
        samples.Slice(0, Math.Min(samples.Length, Size)).CopyTo(buffer);
        Direct(buffer, _realSpectrum, _imagSpectrum, context);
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
