using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals.Generators;

/// <summary>
/// Linear ramp: y[n] = slope * n + intercept.
/// </summary>
public sealed class RampGeneratorFp32 : ISampleGeneratorFp32
{
    private int _n;

    /// <summary>
    /// Slope.
    /// </summary>
    public float Slope { get; set; }

    /// <summary>
    /// Intercept.
    /// </summary>
    public float Intercept { get; set; }

    /// <inheritdoc />
    public float NextSample()
    {
        var sample = Slope * _n + Intercept;
        _n++;
        return sample;
    }

    /// <inheritdoc />
    public void Reset() => _n = 0;

    internal bool TryWriteBlock(float[] dst, ComputingContext? context)
    {
        if (!ComputingContextExecution.UseParallelIndexed(context, dst.Length, 2))
            return false;
        float slope = Slope, intercept = Intercept;
        ComputingContextExecution.ForEach(context, 0, dst.Length, i => dst[i] = slope * i + intercept, 2);
        _n = dst.Length;
        return true;
    }
}
