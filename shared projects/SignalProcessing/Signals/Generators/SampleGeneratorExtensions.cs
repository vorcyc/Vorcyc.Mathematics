using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals.Generators;

/// <summary>
/// Offline fill helpers for <see cref="ISampleGeneratorFp32"/> instances.
/// </summary>
public static class SampleGeneratorExtensions
{
    /// <summary>
    /// Fills <paramref name="signal"/> by calling <see cref="ISampleGeneratorFp32.NextSample"/> for each sample.
    /// </summary>
    public static void Fill(this ISampleGeneratorFp32 generator, SignalFp32 signal)
        => Fill(generator, signal, null);

    /// <summary>
    /// Resets generator and writes one sample into each position of signal. Wave-table, sinc, pulse, ramp, and fade generators write a block when they can; other generators use one sample at a time.
    /// </summary>
    /// <param name="generator">Generator to read. It is reset first.</param>
    /// <param name="signal">Signal that receives the samples.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public static void Fill(this ISampleGeneratorFp32 generator, SignalFp32 signal, ComputingContext? context = null)
    {
        generator.Reset();
        int n = signal.Length;
        var dst = new float[n];
        bool written = generator switch
        {
            KarplusStrongGeneratorFp32 => false,
            WaveTableGeneratorFp32 table => table.TryWriteBlock(dst, context),
            SincGeneratorFp32 sinc => sinc.TryWriteBlock(dst, context),
            PulseWaveGeneratorFp32 pulse => pulse.TryWriteBlock(dst, context),
            RampGeneratorFp32 ramp => ramp.TryWriteBlock(dst, context),
            FadeInOutGeneratorFp32 fade => fade.TryWriteBlock(dst, context),
            _ => false
        };

        if (!written)
        {
            for (var i = 0; i < n; i++)
                dst[i] = generator.NextSample();
        }

        for (var i = 0; i < n; i++)
            signal[i] = dst[i];
    }

    /// <summary>
    /// Creates a new <see cref="SignalFp32"/> filled from <paramref name="generator"/>.
    /// </summary>
    public static SignalFp32 ToSignal(this ISampleGeneratorFp32 generator, int length, float samplingRate)
        => ToSignal(generator, length, samplingRate, null);

    /// <summary>
    /// Creates a signal of the requested length and sampling rate and fills it from generator.
    /// </summary>
    /// <param name="generator">Generator to read.</param>
    /// <param name="length">Number of samples.</param>
    /// <param name="samplingRate">Sampling rate in hertz.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The filled signal.</returns>
    public static SignalFp32 ToSignal(this ISampleGeneratorFp32 generator, int length, float samplingRate, ComputingContext? context = null)
    {
        var signal = new SignalFp32(length, samplingRate);
        generator.Fill(signal, context);
        return signal;
    }

    /// <summary>
    /// Sets LFO frequency when <paramref name="generator"/> supports <see cref="IAmplitudeOscillatorFp32"/>.
    /// </summary>
    public static void SetLfoFrequency(this ISampleGeneratorFp32 generator, float frequency)
    {
        if (generator is IAmplitudeOscillatorFp32 osc)
        {
            osc.Frequency = frequency;
        }
    }

    /// <summary>
    /// Sets LFO output range when <paramref name="generator"/> supports <see cref="IAmplitudeOscillatorFp32"/>.
    /// </summary>
    public static void SetLfoRange(this ISampleGeneratorFp32 generator, float min, float max)
    {
        if (generator is IAmplitudeOscillatorFp32 osc)
        {
            osc.Min = min;
            osc.Max = max;
        }
    }
}
