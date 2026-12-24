using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace Vorcyc.Mathematics.SignalProcessing.Windowing;

/// <summary>
/// Provides extension methods for applying windows to signals and arrays of samples.
/// </summary>
public static class WindowBuilderExtensions
{
    /// <summary>
    /// Applies window to array of <paramref name="samples"/>. A null context follows <see cref="ComputingScope"/>.
    /// </summary>
    public static void ApplyWindow(this float[] samples, float[] windowSamples)
        => ApplyWindow(samples, windowSamples, null);

    /// <summary>
    /// Applies window to array of <paramref name="samples"/> with an execution policy.
    /// </summary>
    public static void ApplyWindow(this float[] samples, float[] windowSamples, ComputingContext? context)
    {
        switch (ComputingContextExecution.ResolveKernelMode(context, windowSamples.Length, simdAvailable: true, key: DispatchKeys.Window))
        {
            case CpuExecutionMode.Normal:
                ApplyWindow_Normal(samples, windowSamples);
                break;
            case CpuExecutionMode.Parallel:
                ApplyWindow_Parallel(samples, windowSamples, context);
                break;
            default:
                ApplyWindow_Simd(samples, windowSamples);
                break;
        }
    }

    /// <summary>
    /// Applies window to array of <paramref name="samples"/>. A null context follows <see cref="ComputingScope"/>.
    /// </summary>
    public static void ApplyWindow(this double[] samples, double[] windowSamples)
        => ApplyWindow(samples, windowSamples, null);

    /// <summary>
    /// Applies window to array of <paramref name="samples"/> with an execution policy.
    /// </summary>
    public static void ApplyWindow(this double[] samples, double[] windowSamples, ComputingContext? context)
    {
        switch (ComputingContextExecution.ResolveKernelMode(context, windowSamples.Length, simdAvailable: true, key: DispatchKeys.Window))
        {
            case CpuExecutionMode.Normal:
                ApplyWindow_Normal(samples, windowSamples);
                break;
            case CpuExecutionMode.Parallel:
                ApplyWindow_Parallel(samples, windowSamples, context);
                break;
            default:
                ApplyWindow_Simd(samples, windowSamples);
                break;
        }
    }

    /// <summary>
    /// Applies window to <paramref name="signal"/>.
    /// </summary>
    public static void ApplyWindow(this SignalFp32 signal, float[] windowSamples)
    {
        signal.Samples.ApplyWindow(windowSamples);
        signal.NotifySamplesModified();
    }

    /// <summary>
    /// Applies window with optional <paramref name="parameters"/> to array of <paramref name="samples"/>.
    /// </summary>
    public static void ApplyWindow(this float[] samples, WindowType window, params object[] parameters)
    {
        var windowSamples = WindowBuilder.OfType(window, samples.Length, parameters);
        samples.ApplyWindow(windowSamples);
    }

    /// <summary>
    /// Applies window with optional <paramref name="parameters"/> to array of <paramref name="samples"/>.
    /// </summary>
    public static void ApplyWindow(this double[] samples, WindowType window, params object[] parameters)
    {
        var windowSamples = WindowBuilder64.OfType(window, samples.Length, parameters);
        samples.ApplyWindow(windowSamples);
    }

    /// <summary>
    /// Applies window with optional <paramref name="parameters"/> to <paramref name="signal"/>.
    /// </summary>
    public static void ApplyWindow(this SignalFp32 signal, WindowType window, params object[] parameters)
    {
        var windowSamples = WindowBuilder.OfType(window, signal.Length, parameters);
        signal.ApplyWindow(windowSamples);
    }

    /// <summary>
    /// Applies a double window in-place to a span of samples. A null context follows <see cref="ComputingScope"/>.
    /// </summary>
    public static void ApplyWindow(this Span<double> samples, double[] windowSamples)
        => ApplyWindow(samples, windowSamples, null);

    /// <summary>Applies a double window in-place with an execution policy.</summary>
    public static void ApplyWindow(this Span<double> samples, double[] windowSamples, ComputingContext? context)
    {
        switch (ComputingContextExecution.ResolveKernelMode(context, windowSamples.Length, simdAvailable: true, key: DispatchKeys.Window, precision: "double"))
        {
            case CpuExecutionMode.Normal:
                ApplyWindow_Normal(samples, windowSamples);
                break;
            case CpuExecutionMode.Parallel:
                ApplyWindow_Parallel(samples, windowSamples, context);
                break;
            default:
                ApplyWindow_Simd(samples, windowSamples);
                break;
        }
    }

    /// <summary>
    /// Applies window in-place to a span of samples. A null context follows <see cref="ComputingScope"/>.
    /// </summary>
    public static void ApplyWindow(this Span<float> samples, float[] windowSamples)
        => ApplyWindow(samples, windowSamples, null);

    /// <summary>
    /// Applies window in-place to a span of samples with an execution policy.
    /// </summary>
    public static void ApplyWindow(this Span<float> samples, float[] windowSamples, ComputingContext? context)
    {
        switch (ComputingContextExecution.ResolveKernelMode(context, windowSamples.Length, simdAvailable: true, key: DispatchKeys.Window))
        {
            case CpuExecutionMode.Normal:
                ApplyWindow_Normal(samples, windowSamples);
                break;
            case CpuExecutionMode.Parallel:
                ApplyWindow_Parallel(samples, windowSamples, context);
                break;
            default:
                ApplyWindow_Simd(samples, windowSamples);
                break;
        }
    }

    internal static void ApplyWindow_Normal(Span<float> samples, ReadOnlySpan<float> windowSamples)
    {
        for (var k = 0; k < windowSamples.Length; k++)
            samples[k] *= windowSamples[k];
    }

    internal static void ApplyWindow_Normal(Span<double> samples, ReadOnlySpan<double> windowSamples)
    {
        for (var k = 0; k < windowSamples.Length; k++)
            samples[k] *= windowSamples[k];
    }

    internal static void ApplyWindow_Simd(Span<float> samples, ReadOnlySpan<float> windowSamples)
    {
        int n = windowSamples.Length;
        int width = Vector<float>.Count;
        int i = 0;
        for (; i + width <= n; i += width)
        {
            var product = new Vector<float>(samples.Slice(i, width)) * new Vector<float>(windowSamples.Slice(i, width));
            product.CopyTo(samples.Slice(i, width));
        }
        for (; i < n; i++)
            samples[i] *= windowSamples[i];
    }

    internal static void ApplyWindow_Simd(Span<double> samples, ReadOnlySpan<double> windowSamples)
    {
        int n = windowSamples.Length;
        int width = Vector<double>.Count;
        int i = 0;
        for (; i + width <= n; i += width)
        {
            var product = new Vector<double>(samples.Slice(i, width)) * new Vector<double>(windowSamples.Slice(i, width));
            product.CopyTo(samples.Slice(i, width));
        }
        for (; i < n; i++)
            samples[i] *= windowSamples[i];
    }

    private static void ApplyWindow_Parallel(float[] samples, float[] windowSamples, ComputingContext? context)
        => ApplyWindow_Parallel(samples.AsSpan(), windowSamples, context);

    private static void ApplyWindow_Parallel(double[] samples, double[] windowSamples, ComputingContext? context)
        => ApplyWindow_Parallel(samples.AsSpan(), windowSamples, context);

    private static void ApplyWindow_Parallel(Span<float> samples, ReadOnlySpan<float> windowSamples, ComputingContext? context)
    {
        int n = windowSamples.Length;
        float[] data = samples[..n].ToArray();
        float[] weights = windowSamples.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        int chunk = (n + workers - 1) / workers;
        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= n)
                return;
            int length = Math.Min(chunk, n - start);
            ApplyWindow_Simd(data.AsSpan(start, length), weights.AsSpan(start, length));
        });
        data.AsSpan().CopyTo(samples[..n]);
    }

    private static void ApplyWindow_Parallel(Span<double> samples, ReadOnlySpan<double> windowSamples, ComputingContext? context)
    {
        int n = windowSamples.Length;
        double[] data = samples[..n].ToArray();
        double[] weights = windowSamples.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        int chunk = (n + workers - 1) / workers;
        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= n)
                return;
            int length = Math.Min(chunk, n - start);
            ApplyWindow_Simd(data.AsSpan(start, length), weights.AsSpan(start, length));
        });
        data.AsSpan().CopyTo(samples[..n]);
    }
}
