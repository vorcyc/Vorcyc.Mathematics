using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

public static partial class Operation
{
    /// <summary>
    /// Thomson multitaper spectrum in <typeparamref name="T"/>.
    /// </summary>
    /// <remarks>
    /// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
    /// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static T[] Pmtm<T>(
        ReadOnlySpan<T> samples,
        double timeBandwidth = 4.0,
        int taperCount = 0,
        int windowSize = 0,
        int hopSize = 0,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (timeBandwidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(timeBandwidth));
        if (windowSize <= 0)
            windowSize = samples.Length <= 512 ? samples.Length : 512;
        if (windowSize < 8 || windowSize > samples.Length)
            throw new ArgumentException("The multitaper window must fit inside the signal and contain at least 8 samples.");
        if (hopSize <= 0)
            hopSize = Math.Max(1, windowSize / 2);

        int resolvedFft = ResolveFftSize(windowSize, fftSize);
        int tapers = taperCount > 0 ? taperCount : Math.Max(1, 2 * (int)Math.Floor(timeBandwidth) - 1);
        tapers = Math.Min(tapers, windowSize - 1);

        var (windows, lambdas) = DiscreteProlateSpheroidal<T>(windowSize, timeBandwidth, tapers);
        int frames = (samples.Length - windowSize) / hopSize + 1;
        int bins = resolvedFft / 2 + 1;
        var accumulator = new T[bins];
        var fft = FftBackend<T>.Open(resolvedFft);
        var frame = new T[resolvedFft];
        var real = new T[bins];
        var imag = new T[bins];
        var taperedPower = new T[tapers][];
        for (int taper = 0; taper < tapers; taper++)
            taperedPower[taper] = new T[bins];

        T length = Num<T>(windowSize);
        T fftNorm = Num<T>(resolvedFft);
        T floor = Num<T>(1e-12);
        bool frameParallel = ComputingContextExecution.UseParallelIndexed(context, frames, (long)resolvedFft * Math.Max(tapers, 1));
        if (!frameParallel)
        {
        for (int frameIndex = 0; frameIndex < frames; frameIndex++)
        {
            int offset = frameIndex * hopSize;
            T mean = T.Zero;
            for (int i = 0; i < windowSize; i++)
                mean += samples[offset + i];
            mean /= length;
            T variance = T.Zero;
            for (int i = 0; i < windowSize; i++)
            {
                T delta = samples[offset + i] - mean;
                variance += delta * delta;
            }

            variance /= length;
            if (variance < floor)
                variance = floor;

            for (int taper = 0; taper < tapers; taper++)
            {
                Array.Clear(frame);
                for (int i = 0; i < windowSize; i++)
                    frame[i] = windows[taper][i] * samples[offset + i];
                fft.Direct(frame, real, imag, context);
                for (int bin = 0; bin < bins; bin++)
                    taperedPower[taper][bin] = (real[bin] * real[bin] + imag[bin] * imag[bin]) / fftNorm;
            }

            T[] combined = AdaptiveCombine(taperedPower, lambdas, variance);
            for (int bin = 0; bin < bins; bin++)
                accumulator[bin] += combined[bin];
        }
        }
        else
        {
            var data = samples.ToArray();
            var parts = new T[frames][];
            var fftContext = SampleKernels.Nested(context, true);
            ComputingContextExecution.ForEach(context, 0, frames, frameIndex =>
            {
                parts[frameIndex] = PmtmOneFrame(data, frameIndex * hopSize, windowSize, windows, lambdas, tapers, resolvedFft, bins, length, fftNorm, floor, fftContext);
            }, workPerItem: (long)resolvedFft * Math.Max(tapers, 1));
            for (int frameIndex = 0; frameIndex < frames; frameIndex++)
            {
                T[] part = parts[frameIndex];
                for (int bin = 0; bin < bins; bin++)
                    accumulator[bin] += part[bin];
            }
        }

        var spectrum = new T[bins];
        T invFrames = T.One / Num<T>(frames);
        T rate = Num<T>(samplingRate);
        for (int bin = 0; bin < bins; bin++)
        {
            T value = accumulator[bin] * invFrames;
            if (samplingRate > 0)
                value /= rate;
            spectrum[bin] = value;
        }

        ApplyOnesidedDoubling(spectrum);
        return spectrum;
    }

    static T[] PmtmOneFrame<T>(
        T[] samples,
        int offset,
        int windowSize,
        T[][] windows,
        T[] lambdas,
        int tapers,
        int resolvedFft,
        int bins,
        T length,
        T fftNorm,
        T floor,
        ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        T mean = T.Zero;
        for (int i = 0; i < windowSize; i++)
            mean += samples[offset + i];
        mean /= length;
        T variance = T.Zero;
        for (int i = 0; i < windowSize; i++)
        {
            T delta = samples[offset + i] - mean;
            variance += delta * delta;
        }

        variance /= length;
        if (variance < floor)
            variance = floor;

        var fft = FftBackend<T>.Open(resolvedFft);
        var frame = new T[resolvedFft];
        var real = new T[bins];
        var imag = new T[bins];
        var taperedPower = new T[tapers][];
        for (int taper = 0; taper < tapers; taper++)
        {
            Array.Clear(frame);
            for (int i = 0; i < windowSize; i++)
                frame[i] = windows[taper][i] * samples[offset + i];
            fft.Direct(frame, real, imag, context);
            var power = new T[bins];
            for (int bin = 0; bin < bins; bin++)
                power[bin] = (real[bin] * real[bin] + imag[bin] * imag[bin]) / fftNorm;
            taperedPower[taper] = power;
        }

        return AdaptiveCombine(taperedPower, lambdas, variance);
    }

    /// <summary>Yule–Walker autoregressive spectrum in <typeparamref name="T"/>.</summary>
    /// <remarks>
    /// Correlations and the Levinson recursion stay in <typeparamref name="T"/>.
    /// Precision is the type argument written by the caller.
    /// </remarks>
    public static T[] Pyulear<T>(ReadOnlySpan<T> samples, int order, int fftSize = 256, int samplingRate = 0, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        T[] demeaned = Demeaned(samples);
        var (coefficients, sigma2) = YuleWalker(demeaned, order, context);
        return ArSpectrum(coefficients, sigma2, fftSize, samplingRate, context);
    }

    /// <summary>Burg autoregressive spectrum in <typeparamref name="T"/>.</summary>
    /// <remarks>
    /// The reflection coefficients stay in <typeparamref name="T"/>.
    /// Precision is the type argument written by the caller.
    /// </remarks>
    public static T[] Pburg<T>(ReadOnlySpan<T> samples, int order, int fftSize = 256, int samplingRate = 0, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        T[] demeaned = Demeaned(samples);
        var (coefficients, sigma2) = Burg(demeaned, order, context);
        return ArSpectrum(coefficients, sigma2, fftSize, samplingRate, context);
    }

    /// <summary>Covariance-method autoregressive spectrum in <typeparamref name="T"/>.</summary>
    /// <remarks>
    /// The normal equations stay in <typeparamref name="T"/>.
    /// Precision is the type argument written by the caller.
    /// </remarks>
    public static T[] Pcov<T>(ReadOnlySpan<T> samples, int order, int fftSize = 256, int samplingRate = 0, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        T[] demeaned = Demeaned(samples);
        var (coefficients, sigma2) = Covariance(demeaned, order, context);
        return ArSpectrum(coefficients, sigma2, fftSize, samplingRate, context);
    }

    /// <summary>Welch cross spectrum in <typeparamref name="T"/>.</summary>
    /// <remarks>
    /// Products stay in <typeparamref name="T"/>.
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static Complex<T>[] Cpsd<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        int windowSize = 1024,
        int hopSize = 256,
        WindowType window = WindowType.Hann,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        CrossEstimate<T> estimate = CrossSpectrum<T>(x, y, windowSize, hopSize, window, fftSize, context);
        return ScaleLikeWelch(estimate.Cross, window, windowSize, samplingRate);
    }

    /// <summary>Magnitude-squared coherence in <typeparamref name="T"/>.</summary>
    /// <remarks>Calls the same <typeparamref name="T"/> cross spectrum as <see cref="Cpsd{T}"/>.</remarks>
    public static T[] Mscohere<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        int windowSize = 1024,
        int hopSize = 256,
        WindowType window = WindowType.Hann,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        _ = samplingRate;
        CrossEstimate<T> estimate = CrossSpectrum<T>(x, y, windowSize, hopSize, window, fftSize, context);
        var coherence = new T[estimate.PowerX.Length];
        for (int k = 0; k < coherence.Length; k++)
        {
            T pxx = estimate.PowerX[k];
            T pyy = estimate.PowerY[k];
            if (pxx <= T.Zero || pyy <= T.Zero)
                continue;

            T real = estimate.Cross[k].Real;
            T imag = estimate.Cross[k].Imaginary;
            coherence[k] = (real * real + imag * imag) / (pxx * pyy);
        }

        return coherence;
    }

    /// <summary>Non-parametric frequency response <c>Pxy / Pxx</c> in <typeparamref name="T"/>.</summary>
    /// <remarks>
    /// The quotient stays in <typeparamref name="T"/>.
    /// Precision is the type argument written by the caller.
    /// </remarks>
    public static Complex<T>[] TfEstimate<T>(
        ReadOnlySpan<T> input,
        ReadOnlySpan<T> output,
        int windowSize = 1024,
        int hopSize = 256,
        WindowType window = WindowType.Hann,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        _ = samplingRate;
        CrossEstimate<T> estimate = CrossSpectrum<T>(input, output, windowSize, hopSize, window, fftSize, context);
        var response = new Complex<T>[estimate.PowerX.Length];
        for (int k = 0; k < response.Length; k++)
        {
            T pxx = estimate.PowerX[k];
            if (pxx <= T.Zero)
                continue;
            response[k] = new Complex<T>(estimate.Cross[k].Real / pxx, estimate.Cross[k].Imaginary / pxx);
        }

        return response;
    }

    readonly struct CrossEstimate<T>(T[] powerX, T[] powerY, Complex<T>[] cross)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        public T[] PowerX { get; } = powerX;
        public T[] PowerY { get; } = powerY;
        public Complex<T>[] Cross { get; } = cross;
    }

    static CrossEstimate<T> CrossSpectrum<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, int windowSize, int hopSize, WindowType window, int fftSize, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (x.Length != y.Length)
            throw new ArgumentException("The two signals must have the same length.");
        if (windowSize <= 0 || hopSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(windowSize));

        int resolvedFft = ResolveFftSize(windowSize, fftSize);
        int frames = x.Length >= windowSize ? (x.Length - windowSize) / hopSize + 1 : 0;
        int bins = resolvedFft / 2 + 1;
        var pxx = new T[bins];
        var pyy = new T[bins];
        var real = new T[bins];
        var imag = new T[bins];
        if (frames > 0)
        {
            T[] windowSamples = WindowOf<T>(window, windowSize);
            var fft = FftBackend<T>.Open(resolvedFft);
            var frameX = new T[resolvedFft];
            var frameY = new T[resolvedFft];
            var reX = new T[bins];
            var imX = new T[bins];
            var reY = new T[bins];
            var imY = new T[bins];
            T inv = T.One / Num<T>(frames);
            bool frameParallel = ComputingContextExecution.UseParallelIndexed(context, frames, resolvedFft);
            if (!frameParallel)
            {
                for (int frame = 0; frame < frames; frame++)
                    AccumulateCrossFrame(x, y, frame * hopSize, window, windowSamples, windowSize, frameX, frameY, reX, imX, reY, imY, fft, pxx, pyy, real, imag, context);
            }
            else
            {
                var xData = x.ToArray();
                var yData = y.ToArray();
                var fftContext = SampleKernels.Nested(context, true);
                var partsPxx = new T[frames][];
                var partsPyy = new T[frames][];
                var partsReal = new T[frames][];
                var partsImag = new T[frames][];
                ComputingContextExecution.ForEach(context, 0, frames, frame =>
                {
                    var localFft = FftBackend<T>.Open(resolvedFft);
                    var localX = new T[resolvedFft];
                    var localY = new T[resolvedFft];
                    var localReX = new T[bins];
                    var localImX = new T[bins];
                    var localReY = new T[bins];
                    var localImY = new T[bins];
                    var accPxx = new T[bins];
                    var accPyy = new T[bins];
                    var accReal = new T[bins];
                    var accImag = new T[bins];
                    AccumulateCrossFrame(xData, yData, frame * hopSize, window, windowSamples, windowSize, localX, localY, localReX, localImX, localReY, localImY, localFft, accPxx, accPyy, accReal, accImag, fftContext);
                    partsPxx[frame] = accPxx;
                    partsPyy[frame] = accPyy;
                    partsReal[frame] = accReal;
                    partsImag[frame] = accImag;
                }, workPerItem: resolvedFft);
                for (int frame = 0; frame < frames; frame++)
                {
                    for (int bin = 0; bin < bins; bin++)
                    {
                        pxx[bin] += partsPxx[frame][bin];
                        pyy[bin] += partsPyy[frame][bin];
                        real[bin] += partsReal[frame][bin];
                        imag[bin] += partsImag[frame][bin];
                    }
                }
            }

            for (int bin = 0; bin < bins; bin++)
            {
                pxx[bin] *= inv;
                pyy[bin] *= inv;
                real[bin] *= inv;
                imag[bin] *= inv;
            }
        }

        var cross = new Complex<T>[bins];
        for (int bin = 0; bin < bins; bin++)
            cross[bin] = new Complex<T>(real[bin], imag[bin]);
        return new CrossEstimate<T>(pxx, pyy, cross);
    }

    static void AccumulateCrossFrame<T>(
        T[] x,
        T[] y,
        int offset,
        WindowType window,
        T[] windowSamples,
        int windowSize,
        T[] frameX,
        T[] frameY,
        T[] reX,
        T[] imX,
        T[] reY,
        T[] imY,
        RealFftSession<T> fft,
        T[] pxx,
        T[] pyy,
        T[] real,
        T[] imag,
        ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => AccumulateCrossFrame(x.AsSpan(), y.AsSpan(), offset, window, windowSamples, windowSize, frameX, frameY, reX, imX, reY, imY, fft, pxx, pyy, real, imag, context);

    static void AccumulateCrossFrame<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        int offset,
        WindowType window,
        T[] windowSamples,
        int windowSize,
        T[] frameX,
        T[] frameY,
        T[] reX,
        T[] imX,
        T[] reY,
        T[] imY,
        RealFftSession<T> fft,
        T[] pxx,
        T[] pyy,
        T[] real,
        T[] imag,
        ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Array.Clear(frameX);
        Array.Clear(frameY);
        for (int i = 0; i < windowSize; i++)
        {
            T weight = window == WindowType.Rectangular ? T.One : windowSamples[i];
            frameX[i] = weight * x[offset + i];
            frameY[i] = weight * y[offset + i];
        }

        fft.Direct(frameX, reX, imX, context);
        fft.Direct(frameY, reY, imY, context);
        for (int bin = 0; bin < pxx.Length; bin++)
        {
            pxx[bin] += reX[bin] * reX[bin] + imX[bin] * imX[bin];
            pyy[bin] += reY[bin] * reY[bin] + imY[bin] * imY[bin];
            real[bin] += reX[bin] * reY[bin] + imX[bin] * imY[bin];
            imag[bin] += reX[bin] * imY[bin] - imX[bin] * reY[bin];
        }
    }

    /// <summary>
    /// Welch periodogram in <typeparamref name="T"/>. Complete windows only.
    /// </summary>
    /// <remarks>
    /// <para>The method body uses only <typeparamref name="T"/>.</para>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from a double accumulation cast back to <c>float</c>. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static T[] Welch<T>(
        ReadOnlySpan<T> samples,
        int windowSize = 1024,
        int hopSize = 256,
        WindowType window = WindowType.Hann,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int resolvedFft = FftSize.AtLeast(fftSize, windowSize, minimum: 2);

        int frames = samples.Length >= windowSize ? (samples.Length - windowSize) / hopSize + 1 : 0;
        int bins = resolvedFft / 2 + 1;
        var periodogram = new T[bins];
        if (frames < 1)
            return periodogram;

        T[] windowSamples = WindowOf<T>(window, windowSize);
        bool frameParallel = ComputingContextExecution.UseParallelIndexed(context, frames, resolvedFft);
        var fftContext = frameParallel ? SampleKernels.Nested(context, true) : context;

        if (!frameParallel)
        {
            var fft = FftBackend<T>.Open(resolvedFft);
            var buffer = new T[resolvedFft];
            var real = new T[bins];
            var imag = new T[bins];
            int pos = 0;
            for (int frame = 0; frame < frames; pos += hopSize, frame++)
            {
                for (int k = 0; k < windowSize; k++)
                    buffer[k] = samples[pos + k];
                if (window != WindowType.Rectangular)
                {
                    for (int k = 0; k < windowSamples.Length; k++)
                        buffer[k] *= windowSamples[k];
                }

                fft.Direct(buffer, real, imag, fftContext);
                for (int bin = 0; bin < bins; bin++)
                    periodogram[bin] += real[bin] * real[bin] + imag[bin] * imag[bin];
            }
        }
        else
        {
            var data = samples.ToArray();
            var parts = new T[frames][];
            ComputingContextExecution.ForEach(context, 0, frames, frame =>
            {
                var fft = FftBackend<T>.Open(resolvedFft);
                var buffer = new T[resolvedFft];
                var real = new T[bins];
                var imag = new T[bins];
                int pos = frame * hopSize;
                for (int k = 0; k < windowSize; k++)
                    buffer[k] = data[pos + k];
                if (window != WindowType.Rectangular)
                {
                    for (int k = 0; k < windowSamples.Length; k++)
                        buffer[k] *= windowSamples[k];
                }

                fft.Direct(buffer, real, imag, fftContext);
                var acc = new T[bins];
                for (int bin = 0; bin < bins; bin++)
                    acc[bin] = real[bin] * real[bin] + imag[bin] * imag[bin];
                parts[frame] = acc;
            }, workPerItem: resolvedFft);

            for (int frame = 0; frame < frames; frame++)
            {
                T[] acc = parts[frame];
                for (int bin = 0; bin < bins; bin++)
                    periodogram[bin] += acc[bin];
            }
        }

        T inv = T.One / Num<T>(frames);
        for (int bin = 0; bin < bins; bin++)
            periodogram[bin] *= inv;

        T scale;
        if (samplingRate > 0)
        {
            T energy = T.Zero;
            for (int i = 0; i < windowSamples.Length; i++)
            {
                T weight = windowSamples[i];
                energy += weight * weight;
            }

            scale = Num<T>(2d) / (energy * Num<T>(samplingRate));
        }
        else
        {
            T sum = T.Zero;
            for (int i = 0; i < windowSamples.Length; i++)
                sum += windowSamples[i];
            scale = Num<T>(2d) / (sum * sum);
        }

        T half = scale * Num<T>(0.5);
        int last = periodogram.Length - 1;
        if (periodogram.Length > 0)
            periodogram[0] *= half;
        for (int bin = 1; bin < last; bin++)
            periodogram[bin] *= scale;
        if (last > 0)
            periodogram[last] *= half;
        return periodogram;
    }

    /// <summary>Lomb–Scargle periodogram in <typeparamref name="T"/>.</summary>
    /// <remarks>
    /// <para>The method body uses only <typeparamref name="T"/>.</para>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from a double accumulation cast back to <c>float</c>. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static T[] LombScargle<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        ReadOnlySpan<T> freqs,
        bool subtractMean = false,
        bool normalize = false,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        Guard.AgainstInequality(x.Length, y.Length, "X array size", "Y array size");

        T[] times = x.ToArray();
        T[] values = y.ToArray();
        if (subtractMean && values.Length > 0)
        {
            T mean = T.Zero;
            for (int i = 0; i < values.Length; i++)
                mean += values[i];
            mean /= Num<T>(values.Length);
            for (int i = 0; i < values.Length; i++)
                values[i] -= mean;
        }

        T[] frequencies = freqs.ToArray();
        var periodogram = new T[frequencies.Length];
        ComputingContextExecution.ForEach(context, 0, frequencies.Length, i =>
        {
            T xc = T.Zero;
            T xs = T.Zero;
            T cc = T.Zero;
            T ss = T.Zero;
            T cs = T.Zero;
            T freq = frequencies[i];
            T two = Num<T>(2d);
            for (int j = 0; j < times.Length; j++)
            {
                T cosine = T.Cos(freq * times[j]);
                T sine = T.Sin(freq * times[j]);
                xc += values[j] * cosine;
                xs += values[j] * sine;
                cc += cosine * cosine;
                ss += sine * sine;
                cs += cosine * sine;

                T tau = T.Atan2(two * cs, cc - ss) / (two * freq);
                T cTau = T.Cos(freq * tau);
                T sTau = T.Sin(freq * tau);
                T cTau2 = cTau * cTau;
                T sTau2 = sTau * sTau;
                T csTau = two * cTau * sTau;
                T projC = cTau * xc + sTau * xs;
                T projS = cTau * xs - sTau * xc;
                periodogram[i] = Num<T>(0.5) * ((projC * projC / (cTau2 * cc + csTau * cs + sTau2 * ss))
                    + (projS * projS / (cTau2 * ss - csTau * cs + sTau2 * cc)));
            }
        }, workPerItem: Math.Max(times.Length, 1));

        if (normalize)
        {
            T energy = T.Zero;
            for (int i = 0; i < values.Length; i++)
                energy += values[i] * values[i];
            T norm = Num<T>(2d) / energy;
            for (int i = 0; i < periodogram.Length; i++)
                periodogram[i] *= norm;
        }

        return periodogram;
    }

    static Complex<T>[] ScaleLikeWelch<T>(Complex<T>[] spectrum, WindowType window, int windowSize, int samplingRate)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T[] weights = WindowOf<T>(window, windowSize);
        T scale;
        if (samplingRate > 0)
        {
            T energy = T.Zero;
            for (int i = 0; i < weights.Length; i++)
            {
                T weight = weights[i];
                energy += weight * weight;
            }

            scale = Num<T>(2d) / (energy * Num<T>(samplingRate));
        }
        else
        {
            T sum = T.Zero;
            for (int i = 0; i < weights.Length; i++)
                sum += weights[i];
            scale = Num<T>(2d) / (sum * sum);
        }

        var scaled = new Complex<T>[spectrum.Length];
        if (scaled.Length == 0)
            return scaled;

        T half = scale * Num<T>(0.5);
        scaled[0] = new Complex<T>(spectrum[0].Real * half, spectrum[0].Imaginary * half);
        int last = scaled.Length - 1;
        for (int bin = 1; bin < last; bin++)
            scaled[bin] = new Complex<T>(spectrum[bin].Real * scale, spectrum[bin].Imaginary * scale);
        if (last > 0)
            scaled[last] = new Complex<T>(spectrum[last].Real * half, spectrum[last].Imaginary * half);
        return scaled;
    }

    static int ResolveFftSize(int windowSize, int fftSize)
        => FftSize.RoundUp(fftSize, windowSize);

    static void ApplyOnesidedDoubling<T>(T[] spectrum)
        where T : IFloatingPointIeee754<T>
    {
        T two = Num<T>(2d);
        for (int bin = 1; bin < spectrum.Length - 1; bin++)
            spectrum[bin] *= two;
    }

    static T[] Demeaned<T>(ReadOnlySpan<T> samples)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (samples.Length == 0)
            throw new ArgumentException("The signal is empty.");

        var copy = new T[samples.Length];
        T mean = T.Zero;
        for (int i = 0; i < copy.Length; i++)
        {
            copy[i] = samples[i];
            mean += copy[i];
        }

        mean /= Num<T>(copy.Length);
        for (int i = 0; i < copy.Length; i++)
            copy[i] -= mean;
        return copy;
    }

    static T[] ArSpectrum<T>(T[] coefficients, T sigma2, int fftSize, int samplingRate, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (fftSize < 2)
            throw new ArgumentOutOfRangeException(nameof(fftSize));

        int bins = fftSize / 2 + 1;
        var spectrum = new T[bins];
        T pi = T.Pi;
        T two = Num<T>(2d);
        T floor = Num<T>(1e-18);
        T rate = Num<T>(samplingRate);
        ComputingContextExecution.ForEach(context, 0, bins, bin =>
        {
            T omega = two * pi * Num<T>(bin) / Num<T>(fftSize);
            T real = T.Zero;
            T imag = T.Zero;
            for (int lag = 0; lag < coefficients.Length; lag++)
            {
                T angle = omega * Num<T>(lag);
                real += coefficients[lag] * T.Cos(angle);
                imag -= coefficients[lag] * T.Sin(angle);
            }

            T power = real * real + imag * imag;
            if (power < floor)
                power = floor;
            power = sigma2 / power;
            if (samplingRate > 0)
                power /= rate;
            spectrum[bin] = power;
        }, workPerItem: coefficients.Length);

        ApplyOnesidedDoubling(spectrum);
        return spectrum;
    }

    static (T[] Coefficients, T Sigma2) YuleWalker<T>(T[] samples, int order, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        RequireOrder(samples.Length, order);
        var correlation = new T[order + 1];
        T length = Num<T>(samples.Length);
        bool outer = ComputingContextExecution.UseParallelIndexed(context, order + 1, samples.Length);
        var inner = SampleKernels.Nested(context, outer);
        ComputingContextExecution.ForEach(context, 0, order + 1, lag =>
        {
            int count = samples.Length - lag;
            correlation[lag] = SampleKernels.Dot(samples, 0, samples, lag, count, inner) / length;
        }, workPerItem: samples.Length);

        var coefficients = new T[order + 1];
        coefficients[0] = T.One;
        T error = correlation[0];
        if (error <= T.Zero)
            return (coefficients, T.Zero);

        for (int i = 1; i <= order; i++)
        {
            T reflection = T.Zero;
            for (int j = 0; j < i; j++)
                reflection -= coefficients[j] * correlation[i - j];
            reflection /= error;

            var updated = new T[order + 1];
            updated[0] = T.One;
            for (int j = 1; j < i; j++)
                updated[j] = coefficients[j] + reflection * coefficients[i - j];
            updated[i] = reflection;
            Array.Copy(updated, coefficients, i + 1);
            error *= T.One - reflection * reflection;
        }

        return (coefficients, error > T.Zero ? error : T.Zero);
    }

    static (T[] Coefficients, T Sigma2) Burg<T>(T[] samples, int order, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        RequireOrder(samples.Length, order);
        int n = samples.Length;
        var forward = (T[])samples.Clone();
        var backward = (T[])samples.Clone();
        var coefficients = new T[order + 1];
        coefficients[0] = T.One;
        T power = SampleKernels.SumOfSquares(samples, 0, n, context) / Num<T>(n);
        T limit = Num<T>(0.999);
        T two = Num<T>(2d);

        for (int stage = 1; stage <= order; stage++)
        {
            int count = n - stage;
            T numerator = SampleKernels.Dot(forward, stage, backward, stage - 1, count, context);
            T denominator = SampleKernels.SumOfSquares(forward, stage, count, context)
                + SampleKernels.SumOfSquares(backward, stage - 1, count, context);

            T reflection = denominator == T.Zero ? T.Zero : -two * numerator / denominator;
            if (reflection > limit)
                reflection = limit;
            if (reflection < -limit)
                reflection = -limit;

            var updated = new T[order + 1];
            updated[0] = T.One;
            for (int j = 1; j < stage; j++)
                updated[j] = coefficients[j] + reflection * coefficients[stage - j];
            updated[stage] = reflection;

            for (int t = n - 1; t >= stage; t--)
            {
                T nextForward = forward[t] + reflection * backward[t - 1];
                T nextBackward = backward[t - 1] + reflection * forward[t];
                forward[t] = nextForward;
                backward[t] = nextBackward;
            }

            power *= T.One - reflection * reflection;
            Array.Copy(updated, coefficients, stage + 1);
        }

        return (coefficients, power > T.Zero ? power : T.Zero);
    }

    static (T[] Coefficients, T Sigma2) Covariance<T>(T[] samples, int order, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        RequireOrder(samples.Length, order);
        int n = samples.Length;
        var normal = new T[order, order];
        var rhs = new T[order];
        int count = n - order;
        bool outer = ComputingContextExecution.UseParallelIndexed(context, order, Math.Max(count, 1));
        var inner = SampleKernels.Nested(context, outer);
        ComputingContextExecution.ForEach(context, 1, order + 1, row =>
        {
            for (int col = 1; col <= order; col++)
                normal[row - 1, col - 1] = SampleKernels.Dot(samples, order - row, samples, order - col, count, inner);
            rhs[row - 1] = -SampleKernels.Dot(samples, order - row, samples, order, count, inner);
        }, workPerItem: (long)order * Math.Max(count, 1));

        T[] solved = Solve(normal, rhs);
        var coefficients = new T[order + 1];
        coefficients[0] = T.One;
        Array.Copy(solved, 0, coefficients, 1, order);

        T sse = T.Zero;
        for (int t = order; t < n; t++)
        {
            T error = samples[t];
            for (int lag = 1; lag <= order; lag++)
                error += coefficients[lag] * samples[t - lag];
            sse += error * error;
        }

        return (coefficients, count > 0 ? sse / Num<T>(count) : T.Zero);
    }

    static void RequireOrder(int length, int order)
    {
        if (order < 1 || order >= length / 2)
            throw new ArgumentOutOfRangeException(nameof(order), "The autoregressive order must be at least 1 and shorter than half the record.");
    }

    static (T[][] Tapers, T[] Lambdas) DiscreteProlateSpheroidal<T>(int length, double timeBandwidth, int tapers)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        T bandwidth = Num<T>(timeBandwidth) / Num<T>(length);
        var kernel = new T[length];
        kernel[0] = Num<T>(2d) * bandwidth;
        T pi = T.Pi;
        for (int lag = 1; lag < length; lag++)
            kernel[lag] = T.Sin(Num<T>(2d) * pi * bandwidth * Num<T>(lag)) / (pi * Num<T>(lag));

        var basis = new T[length, tapers];
        T scale = T.Sqrt(Num<T>(2d) / Num<T>(length + 1d));
        for (int taper = 0; taper < tapers; taper++)
        {
            for (int n = 0; n < length; n++)
                basis[n, taper] = scale * T.Sin(pi * Num<T>(taper + 1) * Num<T>(n + 1) / Num<T>(length + 1d));
        }

        OrthonormalizeColumns(basis);
        var image = new T[length, tapers];
        for (int iteration = 0; iteration < 20; iteration++)
        {
            for (int taper = 0; taper < tapers; taper++)
            {
                T[] column = Column(basis, taper);
                T[] product = ProlateMultiply(kernel, column);
                for (int n = 0; n < length; n++)
                    image[n, taper] = product[n];
            }

            var gram = new T[tapers, tapers];
            for (int i = 0; i < tapers; i++)
            {
                for (int j = 0; j < tapers; j++)
                {
                    T sum = T.Zero;
                    for (int n = 0; n < length; n++)
                        sum += basis[n, i] * image[n, j];
                    gram[i, j] = sum;
                }
            }

            var ritz = new T[tapers];
            var rotation = new T[tapers, tapers];
            JacobiEigen(gram, ritz, rotation);
            T[,] rotated = Multiply(image, rotation);
            for (int n = 0; n < length; n++)
                for (int taper = 0; taper < tapers; taper++)
                    basis[n, taper] = rotated[n, taper];
            OrthonormalizeColumns(basis);
        }

        var lambdas = new T[tapers];
        var windows = new T[tapers][];
        for (int taper = 0; taper < tapers; taper++)
        {
            T[] column = Column(basis, taper);
            T sum = T.Zero;
            for (int n = 0; n < length; n++)
                sum += column[n];
            if (sum < T.Zero)
            {
                for (int n = 0; n < length; n++)
                    column[n] = -column[n];
            }

            T[] concentrated = ProlateMultiply(kernel, column);
            T lambda = Dot(column, concentrated);
            if (lambda < T.Zero)
                lambda = T.Zero;
            if (lambda > T.One)
                lambda = T.One;
            lambdas[taper] = lambda;
            windows[taper] = column;
        }

        return (windows, lambdas);
    }

    static T[] ProlateMultiply<T>(T[] kernel, T[] vector)
        where T : IFloatingPointIeee754<T>
    {
        int n = vector.Length;
        var result = new T[n];
        for (int i = 0; i < n; i++)
        {
            T sum = kernel[0] * vector[i];
            for (int j = 0; j < n; j++)
            {
                if (i != j)
                    sum += kernel[Math.Abs(i - j)] * vector[j];
            }

            result[i] = sum;
        }

        return result;
    }

    static T[] Column<T>(T[,] matrix, int column)
    {
        int rows = matrix.GetLength(0);
        var values = new T[rows];
        for (int row = 0; row < rows; row++)
            values[row] = matrix[row, column];
        return values;
    }

    static void OrthonormalizeColumns<T>(T[,] matrix)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int rows = matrix.GetLength(0);
        int cols = matrix.GetLength(1);
        T floor = Tiny<T>();
        for (int col = 0; col < cols; col++)
        {
            for (int previous = 0; previous < col; previous++)
            {
                T dot = T.Zero;
                for (int row = 0; row < rows; row++)
                    dot += matrix[row, col] * matrix[row, previous];
                for (int row = 0; row < rows; row++)
                    matrix[row, col] -= dot * matrix[row, previous];
            }

            T norm = T.Zero;
            for (int row = 0; row < rows; row++)
                norm += matrix[row, col] * matrix[row, col];
            norm = T.Sqrt(norm);
            if (norm < floor)
            {
                for (int row = 0; row < rows; row++)
                    matrix[row, col] = T.Zero;
                matrix[col % rows, col] = T.One;
            }
            else
            {
                for (int row = 0; row < rows; row++)
                    matrix[row, col] /= norm;
            }
        }
    }

    static T[] AdaptiveCombine<T>(T[][] taperedPower, T[] lambdas, T variance)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int tapers = taperedPower.Length;
        int bins = taperedPower[0].Length;
        var spectrum = new T[bins];
        T count = Num<T>(tapers);
        for (int bin = 0; bin < bins; bin++)
        {
            T sum = T.Zero;
            for (int taper = 0; taper < tapers; taper++)
                sum += taperedPower[taper][bin];
            spectrum[bin] = sum / count;
        }

        T floor = Num<T>(1e-18);
        for (int iteration = 0; iteration < 6; iteration++)
        {
            for (int bin = 0; bin < bins; bin++)
            {
                T numerator = T.Zero;
                T denominator = T.Zero;
                for (int taper = 0; taper < tapers; taper++)
                {
                    T lambda = lambdas[taper];
                    T current = spectrum[bin] > floor ? spectrum[bin] : floor;
                    T weight = lambda * current / (lambda * current + (T.One - lambda) * variance);
                    numerator += weight * weight * taperedPower[taper][bin];
                    denominator += weight * weight;
                }

                if (denominator > T.Zero)
                    spectrum[bin] = numerator / denominator;
            }
        }

        return spectrum;
    }

    static T[] Solve<T>(T[,] matrix, T[] rightHandSide)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = rightHandSide.Length;
        var a = (T[,])matrix.Clone();
        var b = (T[])rightHandSide.Clone();
        T floor = Tiny<T>();
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            T max = T.Abs(a[k, k]);
            for (int i = k + 1; i < n; i++)
            {
                T value = T.Abs(a[i, k]);
                if (value > max)
                {
                    max = value;
                    pivot = i;
                }
            }

            if (max < floor)
                throw new InvalidOperationException("The linear system is singular.");

            if (pivot != k)
            {
                for (int j = k; j < n; j++)
                    (a[k, j], a[pivot, j]) = (a[pivot, j], a[k, j]);
                (b[k], b[pivot]) = (b[pivot], b[k]);
            }

            T diagonal = a[k, k];
            for (int i = k + 1; i < n; i++)
            {
                T factor = a[i, k] / diagonal;
                a[i, k] = T.Zero;
                for (int j = k + 1; j < n; j++)
                    a[i, j] -= factor * a[k, j];
                b[i] -= factor * b[k];
            }
        }

        var x = new T[n];
        for (int i = n - 1; i >= 0; i--)
        {
            T sum = b[i];
            for (int j = i + 1; j < n; j++)
                sum -= a[i, j] * x[j];
            x[i] = sum / a[i, i];
        }

        return x;
    }

    static void JacobiEigen<T>(T[,] symmetric, T[] eigenvalues, T[,] eigenvectors)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = eigenvalues.Length;
        var a = (T[,])symmetric.Clone();
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
                eigenvectors[i, j] = i == j ? T.One : T.Zero;
        }

        T offFloor = Tiny<T>() * Tiny<T>();
        T skip = Tiny<T>();
        T two = Num<T>(2d);
        for (int sweep = 0; sweep < 60; sweep++)
        {
            T off = T.Zero;
            for (int p = 0; p < n; p++)
                for (int q = p + 1; q < n; q++)
                    off += a[p, q] * a[p, q];
            if (off < offFloor)
                break;

            for (int p = 0; p < n; p++)
            {
                for (int q = p + 1; q < n; q++)
                {
                    T apq = a[p, q];
                    if (T.Abs(apq) <= skip * (T.Abs(a[p, p]) + T.Abs(a[q, q]) + T.One))
                        continue;

                    T tau = (a[q, q] - a[p, p]) / (two * apq);
                    T t = tau == T.Zero
                        ? T.One
                        : T.CopySign(T.One, tau) / (T.Abs(tau) + T.Sqrt(T.One + tau * tau));
                    T c = T.One / T.Sqrt(T.One + t * t);
                    T s = t * c;

                    T app = a[p, p];
                    T aqq = a[q, q];
                    a[p, p] = app - t * apq;
                    a[q, q] = aqq + t * apq;
                    a[p, q] = T.Zero;
                    a[q, p] = T.Zero;

                    for (int k = 0; k < n; k++)
                    {
                        if (k == p || k == q)
                            continue;
                        T aik = a[k, p];
                        T akq = a[k, q];
                        T newKp = c * aik - s * akq;
                        T newKq = s * aik + c * akq;
                        a[k, p] = newKp;
                        a[p, k] = newKp;
                        a[k, q] = newKq;
                        a[q, k] = newKq;
                    }

                    for (int k = 0; k < n; k++)
                    {
                        T vip = eigenvectors[k, p];
                        T viq = eigenvectors[k, q];
                        eigenvectors[k, p] = c * vip - s * viq;
                        eigenvectors[k, q] = s * vip + c * viq;
                    }
                }
            }
        }

        var order = new int[n];
        for (int i = 0; i < n; i++)
        {
            eigenvalues[i] = a[i, i];
            order[i] = i;
        }

        Array.Sort(eigenvalues, order, Comparer<T>.Create((x, y) => y.CompareTo(x)));
        var sorted = new T[n, n];
        for (int col = 0; col < n; col++)
        {
            int source = order[col];
            for (int row = 0; row < n; row++)
                sorted[row, col] = eigenvectors[row, source];
        }

        for (int col = 0; col < n; col++)
            for (int row = 0; row < n; row++)
                eigenvectors[row, col] = sorted[row, col];
    }

    static T[,] Multiply<T>(T[,] left, T[,] right)
        where T : IFloatingPointIeee754<T>
    {
        int rows = left.GetLength(0);
        int inner = left.GetLength(1);
        int cols = right.GetLength(1);
        var result = new T[rows, cols];
        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
            {
                T sum = T.Zero;
                for (int k = 0; k < inner; k++)
                    sum += left[i, k] * right[k, j];
                result[i, j] = sum;
            }
        }

        return result;
    }

    static T Dot<T>(T[] left, T[] right)
        where T : IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 0; i < left.Length; i++)
            sum += left[i] * right[i];
        return sum;
    }

    static T[] WindowOf<T>(WindowType window, int windowSize)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(double))
            return (T[])(object)WindowBuilder64.OfType(window, windowSize);
        if (typeof(T) == typeof(float))
            return (T[])(object)WindowBuilder.OfType(window, windowSize);
        return WindowBuilder64.OfType<T>(window, windowSize);
    }

    static T Num<T>(double value)
        where T : INumberBase<T>
        => T.CreateTruncating(value);

    static T Tiny<T>()
        where T : IFloatingPointIeee754<T>
        => T.Epsilon * Num<T>(64d);
}
