using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals.Generators;

/// <summary>
/// Scaled sinc signal generator.
/// </summary>
public sealed class SincGeneratorFp32 : IAmplitudeOscillatorFp32
{
    private int _n;

    /// <inheritdoc />
    public float SamplingRate { get; set; } = 44100f;

    /// <inheritdoc />
    public float Frequency { get; set; } = 100f;

    /// <inheritdoc />
    public float Min { get; set; } = -1f;

    /// <inheritdoc />
    public float Max { get; set; } = 1f;

    /// <inheritdoc />
    public float Phase { get; set; }

    /// <inheritdoc />
    public float NextSample()
    {
        var sample = Min + (Max - Min) * VMath.Sinc(_n * Frequency / SamplingRate);
        _n++;
        return sample;
    }

    /// <inheritdoc />
    public void Reset() => _n = 0;

    internal bool TryWriteBlock(float[] dst, ComputingContext? context)
    {
        if (!ComputingContextExecution.UseParallelIndexed(context, dst.Length, 8))
            return false;
        float min = Min, max = Max, freq = Frequency, rate = SamplingRate;
        ComputingContextExecution.ForEach(context, 0, dst.Length, i =>
            dst[i] = min + (max - min) * VMath.Sinc(i * freq / rate), 8);
        _n = dst.Length;
        return true;
    }
}
