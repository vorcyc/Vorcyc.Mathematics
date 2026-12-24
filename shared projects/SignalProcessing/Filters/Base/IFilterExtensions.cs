using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base;

/// <summary>
/// Provides extension methods for online filters.
/// </summary>
public static class IFilterExtensions
{
    /// <summary>
    /// Filters data frame-wise.
    /// </summary>
    public static void Process(this IOnlineFilterFp32 filter,
                               float[] input,
                               float[] output,
                               int count = 0,
                               int inputPos = 0,
                               int outputPos = 0)
    {
        if (count <= 0)
        {
            count = input.Length;
        }

        var endPos = inputPos + count;

        for (int n = inputPos, m = outputPos; n < endPos; n++, m++)
        {
            output[m] = filter.Process(input[n]);
        }
    }

    /// <summary>
    /// Filters entire <paramref name="signal"/> by processing each signal sample in a loop.
    /// </summary>
    public static SignalFp32 FilterOnline(this IOnlineFilterFp32 filter, SignalFp32 signal)
    {
        var output = new float[signal.Length];
        var samples = signal.Samples;

        for (var i = 0; i < samples.Length; i++)
        {
            output[i] = filter.Process(samples[i]);
        }

        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }

    /// <summary>
    /// In-place online filtering.
    /// </summary>
    public static void FilterOnline_Inplace(this IOnlineFilterFp32 filter, SignalFp32 signal)
    {
        var samples = signal.Samples;
        for (var i = 0; i < signal.Length; i++)
        {
            samples[i] = filter.Process(samples[i]);
        }

        signal.NotifySamplesModified();
    }

    /// <summary>
    /// Calculates extra gain for filtering so that frequency response is normalized onto [0..1] range.
    /// </summary>
    public static float EstimateGain(this IOnlineFilterFp32 filter, int fftSize = 512)
    {
        var unit = SignalFp32.Unit(fftSize);

        var unitSamples = unit.Samples;
        var response = new float[fftSize];
        for (var i = 0; i < fftSize; i++)
        {
            response[i] = filter.Process(unitSamples[i]);
        }

        var spectrum = new float[fftSize / 2 + 1];
        var fft = new RealFftFp32(fftSize);
        fft.MagnitudeSpectrum(response, spectrum);

        return 1 / spectrum.Max(s => Math.Abs(s));
    }

    /// <summary>
    /// Filters entire <paramref name="signal"/> with extra <paramref name="gain"/>.
    /// </summary>
    public static SignalFp32 ApplyTo(this IOnlineFilterFp32 filter, SignalFp32 signal, float gain)
    {
        var samples = signal.Samples;
        var output = new float[signal.Length];
        for (var i = 0; i < output.Length; i++)
        {
            output[i] = gain * filter.Process(samples[i]);
        }

        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }

    /// <summary>
    /// Processes one sample with extra <paramref name="gain"/>.
    /// </summary>
    public static float Process(this IOnlineFilterFp32 filter, float sample, float gain)
        => gain * filter.Process(sample);

    /// <summary>Filters a frame through a generic online filter.</summary>
    public static void Process<T>(this IOnlineFilter<T> filter,
                                  ReadOnlySpan<T> input,
                                  Span<T> output)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (output.Length < input.Length)
            throw new ArgumentException("Output is shorter than input.", nameof(output));
        for (int i = 0; i < input.Length; i++)
            output[i] = filter.Process(input[i]);
    }

    /// <summary>Filters an entire buffer and returns a new array.</summary>
    public static T[] FilterOnline<T>(this IOnlineFilter<T> filter, ReadOnlySpan<T> samples)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var output = new T[samples.Length];
        for (int i = 0; i < samples.Length; i++)
            output[i] = filter.Process(samples[i]);
        return output;
    }

#if DEBUG
    /// <summary>
    /// Offline filtering in time domain frame-by-frame (for tests).
    /// </summary>
    public static SignalFp32 ProcessChunks(this IOnlineFilterFp32 filter, SignalFp32 signal, int frameSize = 4096)
    {
        var input = new float[signal.Length];
        signal.Samples.CopyTo(input);
        var output = new float[signal.Length];

        var i = 0;
        for (; i + frameSize < signal.Length; i += frameSize)
        {
            filter.Process(input, output, frameSize, i, i);
        }

        filter.Process(input, output, signal.Length - i, i, i);

        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }
#endif
}
