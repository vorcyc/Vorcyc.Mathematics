using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;
using Vorcyc.Mathematics.SignalProcessing.Operations.Tsm;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>
/// Provides methods for various DSP/audio operations: 
/// <list type="bullet">
///     <item>convolution</item>
///     <item>cross-correlation</item>
///     <item>block convolution</item>
///     <item>deconvolution</item>
///     <item>resampling</item>
///     <item>time-stretching</item>
///     <item>rectification</item>
///     <item>envelope detection</item>
///     <item>spectral subtraction</item>
///     <item>normalization (peak / RMS)</item>
///     <item>periodogram (Welch / Lomb-Scargle)</item>
/// </list>
/// </summary>
public static partial class Operation
{
    /// <summary>
    /// Does fast convolution of <paramref name="signal"/> with <paramref name="kernel"/> via FFT.
    /// </summary>
    /// <summary>
    /// Does fast convolution of <paramref name="signal"/> with <paramref name="kernel"/> via FFT.
    /// An explicit <see cref="CpuExecutionMode.Normal"/> is passed through and is not replaced by an ambient parallel scope.
    /// </summary>
    public static SignalFp32 Convolve(SignalFp32 signal, SignalFp32 kernel, ComputingContext? context = null)
    {
        float[] conv = Convolve<float>(signal.Samples.ToArray(), kernel.Samples.ToArray(), context);
        return SignalFp32.FromCopy(conv, signal.SamplingRate);
    }

    /// <summary>
    /// Does fast convolution of <paramref name="signal"/> with <paramref name="kernel"/> via FFT.
    /// </summary>
    public static ComplexDiscreteSignalFp32 Convolve(ComplexDiscreteSignalFp32 signal, ComplexDiscreteSignalFp32 kernel)
    {
        return new ComplexConvolverFp32().Convolve(signal, kernel);
    }

    /// <summary>
    /// Does fast convolution of <paramref name="signal"/> with <paramref name="kernel"/> via FFT.
    /// </summary>
    public static float[] Convolve(float[] signal, float[] kernel)
        => Convolve<float>(signal, kernel);

    /// <summary>
    /// Fast convolution via FFT in <typeparamref name="T"/> (<see cref="float"/> or <see cref="double"/>).
    /// Result length is <c>signal.Length + kernel.Length - 1</c>.
    /// </summary>
    public static T[] Convolve<T>(T[] signal, T[] kernel, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => new Convolver<T>().Convolve(signal, kernel, context);

    /// <summary>
    /// Does fast cross-correlation between <paramref name="signal1"/> and <paramref name="signal2"/> via FFT.
    /// </summary>
    public static SignalFp32 CrossCorrelate(SignalFp32 signal1, SignalFp32 signal2, ComputingContext? context = null)
    {
        float[] corr = CrossCorrelate<float>(signal1.Samples.ToArray(), signal2.Samples.ToArray(), context);
        return SignalFp32.FromCopy(corr, signal1.SamplingRate);
    }

    /// <summary>
    /// Does fast cross-correlation between <paramref name="signal1"/> and <paramref name="signal2"/> via FFT.
    /// </summary>
    public static ComplexDiscreteSignalFp32 CrossCorrelate(ComplexDiscreteSignalFp32 signal1, ComplexDiscreteSignalFp32 signal2)
    {
        return new ComplexConvolverFp32().CrossCorrelate(signal1, signal2);
    }

    /// <summary>
    /// Fast cross-correlation of float arrays via FFT.
    /// </summary>
    public static float[] CrossCorrelate(float[] signal1, float[] signal2)
        => CrossCorrelate<float>(signal1, signal2);

    /// <summary>
    /// Fast cross-correlation via FFT in <typeparamref name="T"/> (<see cref="float"/> or <see cref="double"/>).
    /// Result length is <c>signal1.Length + signal2.Length - 1</c>.
    /// </summary>
    public static T[] CrossCorrelate<T>(T[] signal1, T[] signal2, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => new Convolver<T>().CrossCorrelate(signal1, signal2, context);

    /// <summary>
    /// Does block convolution of <paramref name="signal"/> with <paramref name="kernel"/> 
    /// (using either Overlap-Add or Overlap-Save algorithm).
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="kernel">Convolution kernel</param>
    /// <param name="fftSize">FFT size</param>
    /// <param name="method">Block convolution method (OverlapAdd / OverlapSave)</param>
    public static SignalFp32 BlockConvolve(SignalFp32 signal,
                                               SignalFp32 kernel,
                                               int fftSize,
                                               FilteringMethod method = FilteringMethod.OverlapSave,
                                               ComputingContext? context = null)
    {
        float[] filtered = BlockConvolve<float>(signal.Samples.ToArray(), kernel.Samples.ToArray(), fftSize, method, context);
        return SignalFp32.FromCopy(filtered, signal.SamplingRate);
    }

    /// <summary>
    /// Block convolution in <typeparamref name="T"/> (overlap-add or overlap-save).
    /// Result length is <c>signal.Length + kernel.Length - 1</c>.
    /// </summary>
    public static T[] BlockConvolve<T>(T[] signal,
                                       T[] kernel,
                                       int fftSize,
                                       FilteringMethod method = FilteringMethod.OverlapSave,
                                       ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (method == FilteringMethod.OverlapAdd)
            return new OlaBlockConvolver<T>(kernel, fftSize).ApplyTo(signal, context);
        return new OlsBlockConvolver<T>(kernel, fftSize).ApplyTo(signal, context);
    }

    /// <summary>
    /// Fast convolution of complex signals in <typeparamref name="T"/>.
    /// </summary>
    public static ComplexDiscreteSignal<T> Convolve<T>(
        ComplexDiscreteSignal<T> signal,
        ComplexDiscreteSignal<T> kernel,
        int fftSize = 0,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => new ComplexConvolver<T>().Convolve(signal, kernel, fftSize, context);

    /// <summary>
    /// Fast cross-correlation of complex signals in <typeparamref name="T"/>.
    /// </summary>
    public static ComplexDiscreteSignal<T> CrossCorrelate<T>(
        ComplexDiscreteSignal<T> signal1,
        ComplexDiscreteSignal<T> signal2,
        int fftSize = 0,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => new ComplexConvolver<T>().CrossCorrelate(signal1, signal2, fftSize, context);

    /// <summary>
    /// Deconvolves <paramref name="signal"/> and <paramref name="kernel"/>.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="kernel">Kernel</param>
    public static ComplexDiscreteSignalFp32 Deconvolve(ComplexDiscreteSignalFp32 signal, ComplexDiscreteSignalFp32 kernel)
    {
        return new ComplexConvolverFp32().Deconvolve(signal, kernel);
    }

    /// <summary>
    /// Deconvolution of complex signals in <typeparamref name="T"/>.
    /// </summary>
    public static ComplexDiscreteSignal<T> Deconvolve<T>(
        ComplexDiscreteSignal<T> signal,
        ComplexDiscreteSignal<T> kernel,
        int fftSize = 0,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => new ComplexConvolver<T>().Deconvolve(signal, kernel, fftSize, context);

    /// <summary>
    /// Does interpolation of <paramref name="signal"/> followed by lowpass filtering.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="factor">Interpolation factor (e.g. factor=2 if 8000 Hz -> 16000 Hz)</param>
    /// <param name="filter">Lowpass anti-aliasing filter</param>
    public static SignalFp32 Interpolate(SignalFp32 signal, int factor, FirFilterFp32? filter = null)
    {
        return new Resampler().Interpolate(signal, factor, filter);
    }

    /// <summary>
    /// Does decimation of <paramref name="signal"/> preceded by lowpass filtering.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="factor">Decimation factor (e.g. factor=2 if 16000 Hz -> 8000 Hz)</param>
    /// <param name="filter">Lowpass anti-aliasing filter</param>
    public static SignalFp32 Decimate(SignalFp32 signal, int factor, FirFilterFp32? filter = null)
    {
        return new Resampler().Decimate(signal, factor, filter);
    }

    /// <summary>
    /// Does band-limited resampling of <paramref name="signal"/>.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="newSamplingRate">Desired sampling rate</param>
    /// <param name="filter">Lowpass anti-aliasing filter</param>
    /// <param name="order">Order</param>
    public static SignalFp32 Resample(SignalFp32 signal, float newSamplingRate, FirFilterFp32? filter = null, int order = 15)
    {
        return new Resampler().Resample(signal, newSamplingRate, filter, order);
    }

    /// <summary>
    /// Does simple resampling of <paramref name="signal"/> (as the combination of interpolation and decimation).
    /// </summary>
    /// <param name="signal">Input signal</param>
    /// <param name="up">Interpolation factor</param>
    /// <param name="down">Decimation factor</param>
    /// <param name="filter">Lowpass anti-aliasing filter</param>
    public static SignalFp32 ResampleUpDown(SignalFp32 signal, int up, int down, FirFilterFp32? filter = null)
    {
        return new Resampler().ResampleUpDown(signal, up, down, filter);
    }

    /// <summary>Interpolates a double signal.</summary>
    public static Signal<double> Interpolate(Signal<double> signal, int factor, FirFilter<double>? filter = null, ComputingContext? context = null)
        => new Resampler().Interpolate(signal, factor, filter, context);

    /// <summary>Interpolates a <see cref="SignalFp64"/>.</summary>
    public static SignalFp64 Interpolate(SignalFp64 signal, int factor, FirFilter<double>? filter = null, ComputingContext? context = null)
        => new Resampler().Interpolate(signal, factor, filter, context);

    /// <summary>Decimates a double signal.</summary>
    public static Signal<double> Decimate(Signal<double> signal, int factor, FirFilter<double>? filter = null, ComputingContext? context = null)
        => new Resampler().Decimate(signal, factor, filter, context);

    /// <summary>Decimates a <see cref="SignalFp64"/>.</summary>
    public static SignalFp64 Decimate(SignalFp64 signal, int factor, FirFilter<double>? filter = null, ComputingContext? context = null)
        => new Resampler().Decimate(signal, factor, filter, context);

    /// <summary>Band-limited resample of a double signal.</summary>
    public static Signal<double> Resample(Signal<double> signal, double newSamplingRate, FirFilter<double>? filter = null, int order = 15, ComputingContext? context = null)
        => new Resampler().Resample(signal, newSamplingRate, filter, order, context);

    /// <summary>Band-limited resample of a <see cref="SignalFp64"/>.</summary>
    public static SignalFp64 Resample(SignalFp64 signal, double newSamplingRate, FirFilter<double>? filter = null, int order = 15, ComputingContext? context = null)
        => new Resampler().Resample(signal, newSamplingRate, filter, order, context);

    /// <summary>Rational resample of a double signal.</summary>
    public static Signal<double> ResampleUpDown(Signal<double> signal, int up, int down, FirFilter<double>? filter = null, ComputingContext? context = null)
        => new Resampler().ResampleUpDown(signal, up, down, filter, context);

    /// <summary>Rational resample of a <see cref="SignalFp64"/>.</summary>
    public static SignalFp64 ResampleUpDown(SignalFp64 signal, int up, int down, FirFilter<double>? filter = null, ComputingContext? context = null)
        => new Resampler().ResampleUpDown(signal, up, down, filter, context);

    /// <summary>
    /// Does time stretching of <paramref name="signal"/> with parameters set by user.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="stretch">Stretch factor (ratio)</param>
    /// <param name="windowSize">Window size (for vocoders - FFT size)</param>
    /// <param name="hopSize">Hop length</param>
    /// <param name="algorithm">Algorithm for TSM</param>
    public static SignalFp32 TimeStretch(SignalFp32 signal,
                                             float stretch,
                                             int windowSize,
                                             int hopSize,
                                             TsmAlgorithm algorithm = TsmAlgorithm.PhaseVocoderPhaseLocking)
    {
        if (MathF.Abs(stretch - 1.0f) < 1e-10f)
        {
            return signal.Clone();
        }

        IFilterFp32 stretchFilter;

        switch (algorithm)
        {
            case TsmAlgorithm.PhaseVocoderFp32:
                stretchFilter = new PhaseVocoderFp32(stretch, hopSize, windowSize);
                break;
            case TsmAlgorithm.PhaseVocoderPhaseLocking:
                stretchFilter = new PhaseLockingVocoderFp32(stretch, hopSize, windowSize);
                break;
            case TsmAlgorithm.PaulStretchFp32:
                stretchFilter = new PaulStretchFp32(stretch, hopSize, windowSize);
                break;
            default:
                stretchFilter = new WsolaFp32(stretch, windowSize, hopSize);
                break;
        }

        return stretchFilter.ApplyTo(signal, FilteringMethod.Auto);
    }

    /// <summary>
    /// Does time stretching of <paramref name="signal"/> with auto-derived parameters.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="stretch">Stretch factor (ratio)</param>
    /// <param name="algorithm">Algorithm for TSM</param>
    public static SignalFp32 TimeStretch(SignalFp32 signal,
                                             double stretch,
                                             TsmAlgorithm algorithm = TsmAlgorithm.PhaseVocoderPhaseLocking)
    {
        if (Math.Abs(stretch - 1.0) < 1e-10)
        {
            return signal.Clone();
        }

        IFilterFp32 stretchFilter;

        var frameSize = ((int)(1024 * signal.SamplingRate / 16000)).NextPowerOf2;

        switch (algorithm)
        {
            case TsmAlgorithm.PhaseVocoderFp32:
                stretchFilter = new PhaseVocoderFp32(stretch, frameSize / 10, frameSize);
                break;
            case TsmAlgorithm.PhaseVocoderPhaseLocking:
                stretchFilter = new PhaseLockingVocoderFp32(stretch, frameSize / 8, frameSize);
                break;
            case TsmAlgorithm.PaulStretchFp32:
                stretchFilter = new PaulStretchFp32(stretch, frameSize / 10, frameSize * 4);
                break;
            default:
                stretchFilter = new WsolaFp32(stretch);
                break;
        }

        return stretchFilter.ApplyTo(signal, FilteringMethod.Auto);
    }

    /// <summary>
    /// Extracts the envelope of <paramref name="signal"/>.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="attackTime">Attack time (in seconds)</param>
    /// <param name="releaseTime">Release time (in seconds)</param>
    public static SignalFp32 Envelope(SignalFp32 signal, float attackTime = 0.01f, float releaseTime = 0.05f)
    {
        var envelopeFollower = new EnvelopeFollowerFp32((int)signal.SamplingRate, attackTime, releaseTime);
        var output = new float[signal.Length];
        var samples = signal.Samples;
        for (var i = 0; i < output.Length; i++)
        {
            output[i] = envelopeFollower.Process(samples[i]);
        }

        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }

    /// <summary>
    /// Full-rectifies <paramref name="signal"/>.
    /// </summary>
    public static SignalFp32 FullRectify(SignalFp32 signal, ComputingContext? context = null)
    {
        var samples = signal.Samples.ToArray();
        var output = new float[samples.Length];
        ComputingContextExecution.ForEach(context, 0, output.Length, i =>
        {
            float sample = samples[i];
            output[i] = sample < 0 ? -sample : sample;
        });

        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }

    /// <summary>
    /// Half-rectifies <paramref name="signal"/>.
    /// </summary>
    public static SignalFp32 HalfRectify(SignalFp32 signal, ComputingContext? context = null)
    {
        var samples = signal.Samples.ToArray();
        var output = new float[samples.Length];
        ComputingContextExecution.ForEach(context, 0, output.Length, i =>
        {
            float sample = samples[i];
            output[i] = sample < 0 ? 0 : sample;
        });

        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }

    /// <summary>
    /// De-noises <paramref name="signal"/> using spectral subtraction. 
    /// Subtracts <paramref name="noise"/> from <paramref name="signal"/>.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="noise">Noise signal</param>
    /// <param name="fftSize">FFT size</param>
    /// <param name="hopSize">Hop size (number of samples)</param>
    public static SignalFp32 SpectralSubtract(SignalFp32 signal,
                                                  SignalFp32 noise,
                                                  int fftSize = 1024,
                                                  int hopSize = 256)
    {
        return new SpectralSubtractorFp32(noise, fftSize, hopSize).ApplyTo(signal);
    }

    /// <summary>
    /// Normalizes peak level.
    /// </summary>
    /// <param name="samples">Samples</param>
    /// <param name="peakDb">Peak level in decibels (dbFS), e.g. -1dB, -3dB, etc.</param>
    public static void NormalizePeak(float[] samples, float peakDb) => NormalizePeak(samples.AsSpan(), peakDb);

    /// <summary>
    /// Normalizes peak level in-place.
    /// </summary>
    public static void NormalizePeak(Span<float> samples, float peakDb)
    {
        var peak = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            peak = Math.Max(peak, Math.Abs(samples[i]));
        }

        var norm = Scale.FromDecibel(peakDb) / peak;
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] *= norm;
        }
    }

    /// <summary>
    /// Normalizes peak level.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="peakDb">Peak level in decibels (dBFS), e.g. -1dB, -3dB, etc.</param>
    public static SignalFp32 NormalizePeak(SignalFp32 signal, float peakDb)
    {
        var normalized = signal.Clone();
        NormalizePeak(normalized.Samples, peakDb);
        normalized.NotifySamplesModified();
        return normalized;
    }

    /// <summary>
    /// Changes peak level relatively to input <paramref name="samples"/> (in-place).
    /// </summary>
    /// <param name="samples">Samples</param>
    /// <param name="peakDb">Peak change in decibels, e.g. -6dB - decrease peak level twice</param>
    public static void ChangePeak(float[] samples, float peakDb) => ChangePeak(samples.AsSpan(), peakDb);

    /// <summary>
    /// Changes peak level in-place.
    /// </summary>
    public static void ChangePeak(Span<float> samples, float peakDb)
    {
        var norm = Scale.FromDecibel(peakDb);
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] *= norm;
        }
    }

    /// <summary>
    /// Changes peak level relatively to input <paramref name="signal"/>.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="peakDb">Peak change in decibels, e.g. -6dB - decrease peak level twice</param>
    public static SignalFp32 ChangePeak(SignalFp32 signal, float peakDb)
    {
        var modified = signal.Clone();
        ChangePeak(modified.Samples, peakDb);
        modified.NotifySamplesModified();
        return modified;
    }

    /// <summary>
    /// Normalizes RMS.
    /// </summary>
    /// <param name="samples">Samples</param>
    /// <param name="rmsDb">RMS in decibels (dBFS), e.g. -6dB, -18dB, -26dB, etc.</param>
    public static void NormalizeRms(float[] samples, float rmsDb) => NormalizeRms(samples.AsSpan(), rmsDb);

    /// <summary>
    /// Normalizes RMS in-place.
    /// </summary>
    public static void NormalizeRms(Span<float> samples, float rmsDb)
    {
        var sum = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            sum += samples[i] * samples[i];
        }

        var norm = MathF.Sqrt(samples.Length * MathF.Pow(10, rmsDb / 10) / sum);
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] *= norm;
        }
    }

    /// <summary>
    /// Normalizes RMS.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="rmsDb">RMS in decibels (dBFS), e.g. -6dB, -18dB, -26dB, etc.</param>
    public static SignalFp32 NormalizeRms(SignalFp32 signal, float rmsDb)
    {
        var normalized = signal.Clone();
        NormalizeRms(normalized.Samples, rmsDb);
        normalized.NotifySamplesModified();
        return normalized;
    }

    /// <summary>
    /// Changes RMS relatively to input <paramref name="samples"/>.
    /// </summary>
    /// <param name="samples">Samples</param>
    /// <param name="rmsDb">RMS change in decibels, e.g. -6dB - decrease RMS twice</param>
    public static void ChangeRms(float[] samples, float rmsDb) => ChangeRms(samples.AsSpan(), rmsDb);

    /// <summary>
    /// Changes RMS in-place.
    /// </summary>
    public static void ChangeRms(Span<float> samples, float rmsDb)
    {
        var sum = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            sum += samples[i] * samples[i];
        }

        var rmsDbActual = -20 * MathF.Log10(MathF.Sqrt(sum / samples.Length));
        rmsDb -= rmsDbActual;

        var norm = MathF.Sqrt(samples.Length * MathF.Pow(10, rmsDb / 10) / sum);
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] *= norm;
        }
    }

    /// <summary>
    /// Changes RMS relatively to input <paramref name="signal"/>.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="rmsDb">RMS change in decibels, e.g. -6dB - decrease RMS twice</param>
    public static SignalFp32 ChangeRms(SignalFp32 signal, float rmsDb)
    {
        var modified = signal.Clone();
        ChangeRms(modified.Samples, rmsDb);
        modified.NotifySamplesModified();
        return modified;
    }

    /// <summary>
    /// Computes periodogram using Welch's method.
    /// If <paramref name="samplingRate"/>=0 then power spectrum is evaluated, otherwise power spectral density is evaluated.
    /// Averages <b>complete</b> STFT windows only (trailing incomplete samples are discarded), matching SciPy / MATLAB <c>welch</c>.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="windowSize">Window size (number of samples)</param>
    /// <param name="hopSize">Hop size (number of samples)</param>
    /// <param name="window">Windowing function</param>
    /// <param name="fftSize">FFT size</param>
    /// <param name="samplingRate">If sampling rate=0 then power spectrum is evaluated, otherwise power spectral density is evaluated</param>
    /// <param name="context">Optional execution policy (frame-level parallel when beneficial)</param>
    /// <remarks>
    /// <para>Calls <c>Welch&lt;float&gt;</c>.</para>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from a double accumulation cast back to <c>float</c>. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static float[] Welch(SignalFp32 signal,
                                int windowSize = 1024,
                                int hopSize = 256,
                                WindowType window = WindowType.Hann,
                                int fftSize = 0,
                                int samplingRate = 0,
                                ComputingContext? context = null)
        => Welch<float>(signal.Samples, windowSize, hopSize, window, fftSize, samplingRate, context);

    /// <summary>
    /// Computes the Lomb-Scargle periodogram.
    /// </summary>
    /// <param name="x">Sample times</param>
    /// <param name="y">SignalFp32 values at sample times</param>
    /// <param name="freqs">Angular frequencies for output periodogram</param>
    /// <param name="subtractMean">Subtract mean from values before periodogram evaluation</param>
    /// <param name="normalize">Normalize periodogram by the residuals of the data around a constant reference model(at zero)</param>
    /// <remarks>
    /// <para>Calls <c>LombScargle&lt;float&gt;</c> after applying <paramref name="subtractMean"/> to <paramref name="y"/>.</para>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from a double accumulation cast back to <c>float</c>. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static float[] LombScargle(float[] x,
                                      float[] y,
                                      float[] freqs,
                                      bool subtractMean = false,
                                      bool normalize = false,
                                      ComputingContext? context = null)
    {
        Guard.AgainstInequality(x.Length, y.Length, "X array size", "Y array size");
        if (subtractMean)
        {
            var mean = y.Average();
            for (var i = 0; i < y.Length; i++)
                y[i] -= mean;
        }

        return LombScargle<float>(x, y, freqs, subtractMean: false, normalize, context);
    }


#if DEBUG

    /****************************************************************************
     * 
     *    The following methods are included mainly for educational purposes
     * 
     ***************************************************************************/

    /// <summary>
    /// Direct convolution by formula in time domain
    /// </summary>
    public static SignalFp32 ConvolveDirect(SignalFp32 signal1, SignalFp32 signal2)
    {
        var a = signal1.Samples;
        var b = signal2.Samples;
        var length = a.Length + b.Length - 1;

        var conv = new float[length];

        for (var n = 0; n < length; n++)
        {
            for (var k = 0; k < b.Length; k++)
            {
                if (n >= k && n - k < a.Length)
                {
                    conv[n] += a[n - k] * b[k];
                }
            }
        }

        return SignalFp32.FromCopy(conv, signal1.SamplingRate);
    }

    /// <summary>
    /// Direct cross-correlation by formula in time domain
    /// </summary>
    public static SignalFp32 CrossCorrelateDirect(SignalFp32 signal1, SignalFp32 signal2)
    {
        var a = signal1.Samples;
        var b = signal2.Samples;
        var length = a.Length + b.Length - 1;

        var corr = new float[length];

        for (var n = 0; n < length; n++)
        {
            var pos = b.Length - 1;
            for (var k = 0; k < b.Length; k++)
            {
                if (n >= k && n - k < a.Length)
                {
                    corr[n] += a[n - k] * b[pos];
                }
                pos--;
            }
        }

        return SignalFp32.FromCopy(corr, signal1.SamplingRate);
    }
#endif
}
