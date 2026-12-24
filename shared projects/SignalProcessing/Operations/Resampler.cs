using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>
/// Represents signal resampler (sampling rate converter).
/// </summary>
public class Resampler
{
    /// <summary>
    /// Gets or sets the FIR length used when this resampler designs its own lowpass. The default is 101.
    /// </summary>
    public int MinResamplingFilterOrder { get; set; } = 101;

    /// <summary>
    /// Inserts factor - 1 zeros after each sample, scales the kept samples by factor, and lowpass-filters the expanded signal. factor 1 returns a clone. A null filter designs a windowed lowpass of cutoff 0.5 / factor. A supplied filter is applied. This overload passes a null context.
    /// </summary>
    /// <param name="signal">Signal to expand.</param>
    /// <param name="factor">Integer expansion factor. 1 returns a clone.</param>
    /// <param name="filter">Lowpass to apply after expansion. Null designs one.</param>
    /// <returns>The expanded signal. Its sampling rate is the input rate times factor.</returns>
    public SignalFp32 Interpolate(SignalFp32 signal, int factor, FirFilterFp32? filter = null)
        => Interpolate(signal, factor, filter, null);

    /// <summary>
    /// Inserts factor - 1 zeros after each sample, scales the kept samples by factor, and lowpass-filters the expanded signal. factor 1 returns a clone. A null filter designs a windowed lowpass of cutoff 0.5 / factor. A supplied filter is applied.
    /// </summary>
    /// <param name="signal">Signal to expand.</param>
    /// <param name="factor">Integer expansion factor. 1 returns a clone.</param>
    /// <param name="filter">Lowpass to apply after expansion. Null designs one.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The expanded signal. Its sampling rate is the input rate times factor.</returns>
    public SignalFp32 Interpolate(SignalFp32 signal, int factor, FirFilterFp32? filter, ComputingContext? context = null)
    {
        if (factor == 1)
        {
            return signal.Clone();
        }

        var output = new float[signal.Length * factor];
        ComputingContextExecution.ForEach(context, 0, signal.Length, i =>
        {
            output[i * factor] = factor * signal[i];
        }, factor);

        var lpFilter = filter;
        if (filter is null)
        {
            var filterSize = factor > MinResamplingFilterOrder / 2 ? 2 * factor + 1 : MinResamplingFilterOrder;
            lpFilter = new FirFilterFp32(DesignFilter.FirWinLp(filterSize, 0.5f / factor));
        }

        return ApplyFir(lpFilter!, SignalFp32.FromCopy(output, signal.SamplingRate * factor), context);
    }

    /// <summary>
    /// Keeps every factor-th sample and divides the sampling rate by factor. factor 1 returns a clone. When filter is null, a windowed lowpass at 0.5 / factor is applied first. A non-null filter is not applied. This overload passes a null context.
    /// </summary>
    /// <param name="signal">Signal to downsample.</param>
    /// <param name="factor">Integer downsample factor. 1 returns a clone.</param>
    /// <param name="filter">Ignored unless it is null, which designs and applies a lowpass.</param>
    /// <returns>The decimated signal.</returns>
    public SignalFp32 Decimate(SignalFp32 signal, int factor, FirFilterFp32? filter = null)
        => Decimate(signal, factor, filter, null);

    /// <summary>
    /// Keeps every factor-th sample and divides the sampling rate by factor. factor 1 returns a clone. When filter is null, a windowed lowpass at 0.5 / factor is applied first. A non-null filter is not applied.
    /// </summary>
    /// <param name="signal">Signal to downsample.</param>
    /// <param name="factor">Integer downsample factor. 1 returns a clone.</param>
    /// <param name="filter">Ignored unless it is null, which designs and applies a lowpass.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The decimated signal.</returns>
    public SignalFp32 Decimate(SignalFp32 signal, int factor, FirFilterFp32? filter, ComputingContext? context = null)
    {
        if (factor == 1)
        {
            return signal.Clone();
        }

        var filterSize = factor > MinResamplingFilterOrder / 2 ? 2 * factor + 1 : MinResamplingFilterOrder;

        if (filter is null)
        {
            var lpFilter = new FirFilterFp32(DesignFilter.FirWinLp(filterSize, 0.5f / factor));
            signal = ApplyFir(lpFilter, signal, context);
        }

        var output = new float[signal.Length / factor];
        int length = output.Length;
        ComputingContextExecution.ForEach(context, 0, length, i =>
        {
            output[i] = signal[i * factor];
        });

        return SignalFp32.FromCopy(output, signal.SamplingRate / factor);
    }

    /// <summary>
    /// Returns a signal at newSamplingRate. Rates within 1e-6 return a clone. Each output sample is a Hann-windowed sinc of half-width order. When the new rate is lower and filter is null, a lowpass of MinResamplingFilterOrder taps at half the rate ratio is applied first. A non-null filter is not applied. This overload passes a null context.
    /// </summary>
    /// <param name="signal">Signal to resample.</param>
    /// <param name="newSamplingRate">Destination sampling rate in hertz.</param>
    /// <param name="filter">Not applied. Null still designs a lowpass when the rate decreases.</param>
    /// <param name="order">Half-width of the sinc kernel. The default is 15.</param>
    /// <returns>The resampled signal.</returns>
    public SignalFp32 Resample(SignalFp32 signal, float newSamplingRate, FirFilterFp32? filter = null, int order = 15)
        => Resample(signal, newSamplingRate, filter, order, null);

    /// <summary>
    /// Returns a signal at newSamplingRate. Rates within 1e-6 return a clone. Each output sample is a Hann-windowed sinc of half-width order. When the new rate is lower and filter is null, a lowpass of MinResamplingFilterOrder taps at half the rate ratio is applied first. A non-null filter is not applied.
    /// </summary>
    /// <param name="signal">Signal to resample.</param>
    /// <param name="newSamplingRate">Destination sampling rate in hertz.</param>
    /// <param name="filter">Not applied. Null still designs a lowpass when the rate decreases.</param>
    /// <param name="order">Half-width of the sinc kernel. The default is 15.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The resampled signal.</returns>
    public SignalFp32 Resample(SignalFp32 signal, float newSamplingRate, FirFilterFp32? filter, int order, ComputingContext? context = null)
    {
        if (MathF.Abs(signal.SamplingRate - newSamplingRate) < 1e-6f)
        {
            return signal.Clone();
        }

        var g = newSamplingRate / signal.SamplingRate;
        SignalFp32 sourceSignal = signal;
        if (g < 1 && filter is null)
        {
            filter = new FirFilterFp32(DesignFilter.FirWinLp(MinResamplingFilterOrder, g / 2));
            sourceSignal = ApplyFir(filter, signal, context);
        }

        ReadOnlySpan<float> input = sourceSignal.Samples;
        var output = new float[(int)(input.Length * g)];

        var step = 1 / g;
        int inputLength = input.Length;
        float[] source = input.ToArray();
        ComputingContextExecution.ForEach(context, 0, output.Length, n =>
        {
            var x = n * step;
            float sum = 0f;
            for (var i = -order; i < order; i++)
            {
                var j = (int)Math.Floor(x) - i;
                if (j < 0 || j >= inputLength)
                {
                    continue;
                }

                var t = x - j;
                var w = 0.5f * (1.0f + MathF.Cos(t / order * ConstantsFp32.Pi));
                var sinc = VMath.Sinc(t);
                sum += w * sinc * source[j];
            }

            output[n] = sum;
        }, order * 2);

        return SignalFp32.FromCopy(output, newSamplingRate);
    }

    /// <summary>
    /// If up equals down, returns a clone. If both are greater than 20, calls Resample at the rate times up / down. Otherwise inserts zeros scaled by up, applies filter or a designed lowpass, and keeps every down-th sample. This overload passes a null context.
    /// </summary>
    /// <param name="signal">Signal to resample.</param>
    /// <param name="up">Upsample factor.</param>
    /// <param name="down">Downsample factor.</param>
    /// <param name="filter">Lowpass used on the direct path. Null designs one. The path that delegates to Resample does not apply it.</param>
    /// <returns>The resampled signal. Its rate is the input rate times up / down.</returns>
    public SignalFp32 ResampleUpDown(SignalFp32 signal, int up, int down, FirFilterFp32? filter = null)
        => ResampleUpDown(signal, up, down, filter, null);

    /// <summary>
    /// If up equals down, returns a clone. If both are greater than 20, calls Resample at the rate times up / down. Otherwise inserts zeros scaled by up, applies filter or a designed lowpass, and keeps every down-th sample.
    /// </summary>
    /// <param name="signal">Signal to resample.</param>
    /// <param name="up">Upsample factor.</param>
    /// <param name="down">Downsample factor.</param>
    /// <param name="filter">Lowpass used on the direct path. Null designs one. The path that delegates to Resample does not apply it.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The resampled signal. Its rate is the input rate times up / down.</returns>
    public SignalFp32 ResampleUpDown(SignalFp32 signal, int up, int down, FirFilterFp32? filter, ComputingContext? context = null)
    {
        if (up == down)
        {
            return signal.Clone();
        }

        var newSamplingRate = signal.SamplingRate * up / down;

        if (up > 20 && down > 20)
        {
            return Resample(signal, newSamplingRate, filter, 15, context);
        }

        var output = new float[signal.Length * up];
        ComputingContextExecution.ForEach(context, 0, signal.Length, i =>
        {
            output[i * up] = up * signal[i];
        }, up);

        var lpFilter = filter;
        if (filter is null)
        {
            var factor = Math.Max(up, down);
            var filterSize = factor > MinResamplingFilterOrder / 2 ? 8 * factor + 1 : MinResamplingFilterOrder;
            lpFilter = new FirFilterFp32(DesignFilter.FirWinLp(filterSize, 0.5f / factor));
        }

        var upsampled = ApplyFir(lpFilter!, SignalFp32.FromCopy(output, signal.SamplingRate * up), context);

        output = new float[upsampled.Length / down];
        int downLength = output.Length;
        ComputingContextExecution.ForEach(context, 0, downLength, i =>
        {
            output[i] = upsampled[i * down];
        });

        return SignalFp32.FromCopy(output, newSamplingRate);
    }

    /// <summary>
    /// Block FFT when the kernel is long enough for overlap-save; otherwise the FIR delay line stays serial.
    /// </summary>
    static SignalFp32 ApplyFir(FirFilterFp32 filter, SignalFp32 signal, ComputingContext? context)
    {
        int kernelLength = filter.Kernel.Length;
        if (kernelLength >= filter.KernelSizeForBlockConvolution)
        {
            int fftSize = (4 * kernelLength).NextPowerOf2;
            var convolver = new OlsBlockConvolverFp32(filter.Kernel, fftSize, context);
            return convolver.ApplyTo(signal, FilteringMethod.Auto, context);
        }

        var filtered = filter.ProcessAllSamples(signal.Samples, context);
        return SignalFp32.FromCopy(filtered, signal.SamplingRate);
    }

    /// <summary>Interpolates a double signal.</summary>
    public Signal<double> Interpolate(Signal<double> signal, int factor, FirFilter<double>? filter = null, ComputingContext? context = null)
    {
        if (factor == 1)
            return signal.Clone();
        var output = new double[signal.Length * factor];
        ComputingContextExecution.ForEach(context, 0, signal.Length, i => output[i * factor] = factor * signal[i], factor);
        var lpFilter = filter ?? new FirFilter<double>(DesignFilter.FirWinLp(factor > MinResamplingFilterOrder / 2 ? 2 * factor + 1 : MinResamplingFilterOrder, 0.5 / factor));
        var filtered = lpFilter.ProcessAllSamples(output, context);
        return Signal<double>.FromCopy(filtered, signal.SamplingRate * factor);
    }

    /// <summary>Interpolates a <see cref="SignalFp64"/>.</summary>
    public SignalFp64 Interpolate(SignalFp64 signal, int factor, FirFilter<double>? filter = null, ComputingContext? context = null)
        => SignalFp64.FromGeneric(Interpolate(signal.ToGeneric(), factor, filter, context));

    /// <summary>Decimates a double signal.</summary>
    public Signal<double> Decimate(Signal<double> signal, int factor, FirFilter<double>? filter = null, ComputingContext? context = null)
    {
        if (factor == 1)
            return signal.Clone();
        Signal<double> source = signal;
        if (filter is null)
        {
            var designed = new FirFilter<double>(DesignFilter.FirWinLp(MinResamplingFilterOrder, 0.5 / factor));
            source = Signal<double>.FromCopy(designed.ProcessAllSamples(signal.Samples, context), signal.SamplingRate);
        }

        var output = new double[source.Length / factor];
        for (int i = 0; i < output.Length; i++)
            output[i] = source[i * factor];
        return Signal<double>.FromCopy(output, signal.SamplingRate / factor);
    }

    /// <summary>Decimates a <see cref="SignalFp64"/>.</summary>
    public SignalFp64 Decimate(SignalFp64 signal, int factor, FirFilter<double>? filter = null, ComputingContext? context = null)
        => SignalFp64.FromGeneric(Decimate(signal.ToGeneric(), factor, filter, context));

    /// <summary>Resamples a double signal.</summary>
    public Signal<double> Resample(Signal<double> signal, double newSamplingRate, FirFilter<double>? filter = null, int order = 15, ComputingContext? context = null)
        => signal.Resample(newSamplingRate, filter, order, context);

    /// <summary>Resamples a <see cref="SignalFp64"/>.</summary>
    public SignalFp64 Resample(SignalFp64 signal, double newSamplingRate, FirFilter<double>? filter = null, int order = 15, ComputingContext? context = null)
        => signal.Resample(newSamplingRate, filter, order, context);

    /// <summary>Rational resample of a double signal.</summary>
    public Signal<double> ResampleUpDown(Signal<double> signal, int up, int down, FirFilter<double>? filter = null, ComputingContext? context = null)
    {
        if (up == down)
            return signal.Clone();
        double newSamplingRate = signal.SamplingRate * up / down;
        if (up > 20 && down > 20)
            return Resample(signal, newSamplingRate, filter, 15, context);
        var expanded = Interpolate(signal, up, filter, context);
        return Decimate(expanded, down, filter: new FirFilter<double>([1.0]), context);
    }

    /// <summary>Rational resample of a <see cref="SignalFp64"/>.</summary>
    public SignalFp64 ResampleUpDown(SignalFp64 signal, int up, int down, FirFilter<double>? filter = null, ComputingContext? context = null)
        => SignalFp64.FromGeneric(ResampleUpDown(signal.ToGeneric(), up, down, filter, context));
}
