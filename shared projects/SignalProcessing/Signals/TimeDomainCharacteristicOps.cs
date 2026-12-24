using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Statistics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>
/// Time-domain characteristic calculations with optional <see cref="ComputingContext"/>.
/// </summary>
public static class TimeDomainCharacteristicOps
{
    /// <summary>Amplitude (max − min). A null context follows <see cref="ComputingScope"/>.</summary>
    public static float GetAmplitude(ReadOnlySpan<float> samples)
        => GetAmplitude(samples, null);

    /// <summary>Amplitude (max − min) with an execution policy.</summary>
    public static float GetAmplitude(ReadOnlySpan<float> samples, ComputingContext? context)
    {
        return ComputingContextExecution.ResolveKernelMode(context, samples.Length, simdAvailable: true, key: DispatchKeys.TimeAmplitude) switch
        {
            CpuExecutionMode.Normal => ITimeDomainCharacteristicsFp32.GetAmplitude_Normal(Materialize(samples)),
            CpuExecutionMode.Parallel => GetAmplitude_Parallel(samples, context),
            _ => ITimeDomainCharacteristicsFp32.GetAmplitude_Simd(Materialize(samples))
        };
    }

    /// <summary>Total power (sum of squares). A null context follows <see cref="ComputingScope"/>.</summary>
    public static float GetTotalPower(ReadOnlySpan<float> samples)
        => GetTotalPower(samples, null);

    /// <summary>Total power (sum of squares) with an execution policy.</summary>
    public static float GetTotalPower(ReadOnlySpan<float> samples, ComputingContext? context)
    {
        return ComputingContextExecution.ResolveKernelMode(context, samples.Length, simdAvailable: true, key: DispatchKeys.TimePower) switch
        {
            CpuExecutionMode.Normal => ITimeDomainCharacteristicsFp32.GetTotalPower_Normal(samples),
            CpuExecutionMode.Parallel => SumOfSquares_Parallel(samples, context),
            _ => ITimeDomainCharacteristicsFp32.GetTotalPower_Simd(samples)
        };
    }

    /// <summary>Average power. A null context follows <see cref="ComputingScope"/>.</summary>
    public static float GetAveragePower(ReadOnlySpan<float> samples)
        => GetAveragePower(samples, null);

    /// <summary>Average power with an execution policy.</summary>
    public static float GetAveragePower(ReadOnlySpan<float> samples, ComputingContext? context)
        => GetTotalPower(samples, context) / samples.Length;

    /// <summary>Total energy. A null context follows <see cref="ComputingScope"/>.</summary>
    public static float GetTotalEnergy(ReadOnlySpan<float> samples)
        => GetTotalEnergy(samples, null);

    /// <summary>Total energy with an execution policy.</summary>
    public static float GetTotalEnergy(ReadOnlySpan<float> samples, ComputingContext? context)
        => GetTotalPower(samples, context);

    /// <summary>Average energy. A null context follows <see cref="ComputingScope"/>.</summary>
    public static float GetAverageEnergy(ReadOnlySpan<float> samples)
        => GetAverageEnergy(samples, null);

    /// <summary>Average energy with an execution policy.</summary>
    public static float GetAverageEnergy(ReadOnlySpan<float> samples, ComputingContext? context)
        => GetAveragePower(samples, context);

    /// <summary>RMS. A null context follows <see cref="ComputingScope"/>.</summary>
    public static float GetRms(ReadOnlySpan<float> samples)
        => GetRms(samples, null);

    /// <summary>RMS with an execution policy.</summary>
    public static float GetRms(ReadOnlySpan<float> samples, ComputingContext? context)
        => MathF.Sqrt(GetAverageEnergy(samples, context));

    /// <summary>Zero-crossing rate. A null context follows <see cref="ComputingScope"/>.</summary>
    public static float GetZeroCrossingRate(ReadOnlySpan<float> samples)
        => GetZeroCrossingRate(samples, null);

    /// <summary>Zero-crossing rate with an execution policy.</summary>
    public static float GetZeroCrossingRate(ReadOnlySpan<float> samples, ComputingContext? context)
    {
        bool simd = Vector.IsHardwareAccelerated;
        return ComputingContextExecution.ResolveKernelMode(context, samples.Length, simd, key: DispatchKeys.TimeZeroCrossing) switch
        {
            CpuExecutionMode.Normal => ITimeDomainCharacteristicsFp32.GetZeroCrossingRate_Normal(samples),
            CpuExecutionMode.Parallel => ITimeDomainCharacteristicsFp32.GetZeroCrossingRate_Parallel(samples, context),
            _ => ITimeDomainCharacteristicsFp32.GetZeroCrossingRate_Simd(samples)
        };
    }

    /// <summary>Normalized Shannon entropy. A null context follows <see cref="ComputingScope"/>.</summary>
    public static float GetEntropy(ReadOnlySpan<float> samples, int binCount = 32)
        => GetEntropy(samples, binCount, null);

    /// <summary>Normalized Shannon entropy with an execution policy.</summary>
    public static float GetEntropy(ReadOnlySpan<float> samples, ComputingContext? context)
        => GetEntropy(samples, 32, context);

    /// <summary>Normalized Shannon entropy with an execution policy.</summary>
    public static float GetEntropy(ReadOnlySpan<float> samples, int binCount, ComputingContext? context)
    {
        return ComputingContextExecution.ResolveKernelMode(context, samples.Length, simdAvailable: true, key: DispatchKeys.TimeEntropy) switch
        {
            CpuExecutionMode.Normal => ITimeDomainCharacteristicsFp32.GetEntropy_Normal(samples, binCount),
            CpuExecutionMode.Parallel => ITimeDomainCharacteristicsFp32.GetEntropy_Parallel(samples, binCount, context),
            _ => ITimeDomainCharacteristicsFp32.GetEntropy_Simd(samples, binCount)
        };
    }

    private static float GetAmplitude_Parallel(ReadOnlySpan<float> samples, ComputingContext? context)
    {
        var span = Materialize(samples);
        return span.CompareMax(context) - span.CompareMin(context);
    }

    private static float SumOfSquares_Parallel(ReadOnlySpan<float> samples, ComputingContext? context)
    {
        var data = samples.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new float[workers];
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
                return;

            int end = Math.Min(start + chunk, length);
            partials[worker] = ITimeDomainCharacteristicsFp32.GetTotalPower_Simd(data.AsSpan(start, end - start));
        });

        float sum = 0f;
        for (var i = 0; i < partials.Length; i++)
            sum += partials[i];

        return sum;
    }

    private static Span<float> Materialize(ReadOnlySpan<float> samples)
        => samples.ToArray().AsSpan();

    /// <summary>Amplitude of a double span.</summary>
    public static double GetAmplitude(ReadOnlySpan<double> samples, ComputingContext? context = null)
    {
        if (samples.Length == 0)
            return 0;
        return ComputingContextExecution.ResolveKernelMode(context, samples.Length, simdAvailable: true, key: DispatchKeys.TimeAmplitude, precision: "double") == CpuExecutionMode.Normal
            ? AmplitudeScalar(samples)
            : AmplitudeSimd(samples);
    }

    /// <summary>Total power of a double span.</summary>
    public static double GetTotalPower(ReadOnlySpan<double> samples, ComputingContext? context = null)
        => ComputingContextExecution.ResolveKernelMode(context, samples.Length, simdAvailable: true, key: DispatchKeys.TimePower, precision: "double") == CpuExecutionMode.Normal
            ? PowerScalar(samples)
            : PowerSimd(samples);

    /// <summary>Zero-crossing rate of a double span.</summary>
    public static double GetZeroCrossingRate(ReadOnlySpan<double> samples, ComputingContext? context = null)
    {
        if (samples.Length <= 1)
            return 0;
        int crossings = ComputingContextExecution.ResolveKernelMode(context, samples.Length, Vector.IsHardwareAccelerated, key: DispatchKeys.TimeZeroCrossing, precision: "double") == CpuExecutionMode.Normal
            ? ZeroCrossingsScalar(samples)
            : ZeroCrossingsSimd(samples);
        return crossings / (double)(samples.Length - 1);
    }

    /// <summary>Entropy of a double span.</summary>
    public static double GetEntropy(ReadOnlySpan<double> samples, int binCount = 32, ComputingContext? context = null)
        => EntropyDouble(samples, binCount);

    /// <summary>Amplitude of a generic span.</summary>
    public static T GetAmplitude<T>(ReadOnlySpan<T> samples)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
            return (T)(object)GetAmplitude(System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(samples), ComputingContext.Auto);
        if (typeof(T) == typeof(double))
            return (T)(object)GetAmplitude(System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(samples), ComputingContext.Auto);
        if (samples.Length == 0)
            return T.Zero;
        T min = samples[0], max = samples[0];
        for (int i = 1; i < samples.Length; i++)
        {
            if (samples[i] < min) min = samples[i];
            if (samples[i] > max) max = samples[i];
        }
        return max - min;
    }

    /// <summary>Total power of a generic span.</summary>
    public static T GetTotalPower<T>(ReadOnlySpan<T> samples)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
            return (T)(object)GetTotalPower(System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(samples), ComputingContext.Auto);
        if (typeof(T) == typeof(double))
            return (T)(object)GetTotalPower(System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(samples), ComputingContext.Auto);
        T sum = T.Zero;
        for (int i = 0; i < samples.Length; i++)
            sum += samples[i] * samples[i];
        return sum;
    }

    /// <summary>Zero-crossing rate of a generic span.</summary>
    public static T GetZeroCrossingRate<T>(ReadOnlySpan<T> samples)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
            return (T)(object)GetZeroCrossingRate(System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(samples), ComputingContext.Auto);
        if (typeof(T) == typeof(double))
            return (T)(object)GetZeroCrossingRate(System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(samples), ComputingContext.Auto);
        if (samples.Length <= 1)
            return T.Zero;
        int crossings = 0;
        for (int i = 1; i < samples.Length; i++)
        {
            if ((samples[i - 1] >= T.Zero) != (samples[i] >= T.Zero))
                crossings++;
        }
        return T.CreateTruncating(crossings) / T.CreateTruncating(samples.Length - 1);
    }

    /// <summary>Entropy of a generic span.</summary>
    public static T GetEntropy<T>(ReadOnlySpan<T> samples, int binCount = 32)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
            return (T)(object)GetEntropy(System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(samples), binCount, ComputingContext.Auto);
        if (typeof(T) == typeof(double))
            return (T)(object)GetEntropy(System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(samples), binCount, ComputingContext.Auto);
        return T.Zero;
    }

    static double AmplitudeScalar(ReadOnlySpan<double> samples)
    {
        double min = samples[0], max = samples[0];
        for (int i = 1; i < samples.Length; i++)
        {
            if (samples[i] < min) min = samples[i];
            if (samples[i] > max) max = samples[i];
        }
        return max - min;
    }

    static double AmplitudeSimd(ReadOnlySpan<double> samples)
    {
        int width = Vector<double>.Count;
        if (!Vector.IsHardwareAccelerated || samples.Length < width)
            return AmplitudeScalar(samples);
        var vmin = new Vector<double>(samples[0]);
        var vmax = vmin;
        int i = 0;
        for (; i + width <= samples.Length; i += width)
        {
            var v = new Vector<double>(samples.Slice(i, width));
            vmin = Vector.Min(vmin, v);
            vmax = Vector.Max(vmax, v);
        }
        double min = vmin[0], max = vmax[0];
        for (int k = 1; k < width; k++)
        {
            if (vmin[k] < min) min = vmin[k];
            if (vmax[k] > max) max = vmax[k];
        }
        for (; i < samples.Length; i++)
        {
            if (samples[i] < min) min = samples[i];
            if (samples[i] > max) max = samples[i];
        }
        return max - min;
    }

    static double PowerScalar(ReadOnlySpan<double> samples)
    {
        double sum = 0;
        for (int i = 0; i < samples.Length; i++)
            sum += samples[i] * samples[i];
        return sum;
    }

    static double PowerSimd(ReadOnlySpan<double> samples)
    {
        int width = Vector<double>.Count;
        if (!Vector.IsHardwareAccelerated || samples.Length < width)
            return PowerScalar(samples);
        var acc = Vector<double>.Zero;
        int i = 0;
        for (; i + width <= samples.Length; i += width)
        {
            var v = new Vector<double>(samples.Slice(i, width));
            acc += v * v;
        }
        double sum = Vector.Dot(acc, Vector<double>.One);
        for (; i < samples.Length; i++)
            sum += samples[i] * samples[i];
        return sum;
    }

    static int ZeroCrossingsScalar(ReadOnlySpan<double> samples)
    {
        int crossings = 0;
        for (int i = 1; i < samples.Length; i++)
        {
            if ((samples[i - 1] >= 0) != (samples[i] >= 0))
                crossings++;
        }
        return crossings;
    }

    static int ZeroCrossingsSimd(ReadOnlySpan<double> samples)
    {
        int width = Vector<double>.Count;
        if (!Vector.IsHardwareAccelerated || samples.Length < width + 1)
            return ZeroCrossingsScalar(samples);

        int crossings = 0;
        var zero = Vector<double>.Zero;
        int i = 1;
        for (; i + width <= samples.Length; i += width)
        {
            var prev = new Vector<double>(samples.Slice(i - 1, width));
            var next = new Vector<double>(samples.Slice(i, width));
            var prevNeg = Vector.LessThan(prev, zero);
            var nextNeg = Vector.LessThan(next, zero);
            var changed = Vector.Xor(prevNeg, nextNeg);
            for (int lane = 0; lane < width; lane++)
            {
                if (changed[lane] != 0)
                    crossings++;
            }
        }

        for (; i < samples.Length; i++)
        {
            if ((samples[i - 1] >= 0) != (samples[i] >= 0))
                crossings++;
        }

        return crossings;
    }

    static double EntropyDouble(ReadOnlySpan<double> samples, int binCount)
    {
        if (samples.Length == 0 || binCount <= 0)
            return 0;
        double min = samples[0], max = samples[0];
        for (int i = 1; i < samples.Length; i++)
        {
            if (samples[i] < min) min = samples[i];
            if (samples[i] > max) max = samples[i];
        }
        double span = max - min;
        if (span == 0)
            return 0;
        var bins = new int[binCount];
        for (int i = 0; i < samples.Length; i++)
        {
            int bin = (int)((samples[i] - min) / span * binCount);
            if (bin >= binCount) bin = binCount - 1;
            if (bin < 0) bin = 0;
            bins[bin]++;
        }
        double entropy = 0;
        for (int i = 0; i < binCount; i++)
        {
            if (bins[i] == 0)
                continue;
            double p = bins[i] / (double)samples.Length;
            entropy -= p * Math.Log2(p);
        }
        return entropy;
    }
}

/// <summary>
/// <see cref="ComputingContext"/> helpers for single-threaded time-domain signals.
/// </summary>
public static class SingleThreadTimeDomainSignalComputingContextExtensions
{
    /// <summary>Gets RMS using an optional execution policy (bypasses cached property).</summary>
    public static float GetRms(this ISingleThreadTimeDomainSignalFp32 signal, ComputingContext? context = null)
        => TimeDomainCharacteristicOps.GetRms(signal.Samples, context);

    /// <summary>Gets amplitude using an optional execution policy.</summary>
    public static float GetAmplitude(this ISingleThreadTimeDomainSignalFp32 signal, ComputingContext? context = null)
        => TimeDomainCharacteristicOps.GetAmplitude(signal.Samples, context);

    /// <summary>Gets average power using an optional execution policy.</summary>
    public static float GetAveragePower(this ISingleThreadTimeDomainSignalFp32 signal, ComputingContext? context = null)
        => TimeDomainCharacteristicOps.GetAveragePower(signal.Samples, context);

    /// <summary>Gets total power using an optional execution policy.</summary>
    public static float GetTotalPower(this ISingleThreadTimeDomainSignalFp32 signal, ComputingContext? context = null)
        => TimeDomainCharacteristicOps.GetTotalPower(signal.Samples, context);
}
