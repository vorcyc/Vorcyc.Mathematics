using System.Numerics;

namespace Vorcyc.Mathematics.Dispatch;

/// <summary>
/// Shared dispatch for <see cref="ComputingContext"/>.
/// </summary>
public static class ComputingContextExecution
{
    /// <summary>Built-in parallel line for reduction-style <see cref="ForEach"/> loops.</summary>
    public const int ParallelReductionThreshold = 65_536;

    /// <summary>Built-in parallel line for matrix multiply, in floating-point operations.</summary>
    public const int ParallelMatrixMultiplyThreshold = 262_144;

    private static readonly AsyncLocal<int> Depth = new();

    /// <summary>True while this flow is already inside a library parallel region.</summary>
    internal static bool InParallelRegion => Depth.Value > 0;

    /// <summary>Marks a library parallel region so nested library kernels stay serial.</summary>
    internal static void EnterParallelRegion() => Depth.Value++;

    /// <summary>Leaves the region entered by <see cref="EnterParallelRegion"/>.</summary>
    internal static void ExitParallelRegion()
    {
        if (Depth.Value > 0)
            Depth.Value--;
    }

    /// <summary>Worker count for a parallel kernel. One when the cap or the machine cannot run a team.</summary>
    public static int ParallelWorkerCount(ComputingContext? context)
    {
        var resolved = ComputingContext.Resolve(context);
        int processors = Math.Max(1, Environment.ProcessorCount);
        int cap = resolved.Parallel.MaxDegreeOfParallelism ?? processors;
        return Math.Max(1, Math.Min(cap, processors));
    }

    /// <summary>
    /// True when this call should start a parallel kernel.
    /// <see cref="DispatchPreference.Scalar"/> and <see cref="DispatchPreference.PreferSimd"/> never do.
    /// <see cref="DispatchPreference.PreferParallel"/> ignores the size line.
    /// </summary>
    public static bool UseParallel(ComputingContext? context, int problemSize, int threshold = ParallelReductionThreshold)
        => UseParallel(context, problemSize, threshold, key: null);

    /// <summary>Indexed form of <see cref="UseParallel(ComputingContext?, int, int)"/>.</summary>
    public static bool UseParallelIndexed(
        ComputingContext? context,
        int count,
        long workPerItem,
        int minCount = 2,
        int threshold = ParallelReductionThreshold)
    {
        if (count < minCount)
            return false;

        long totalWork = workPerItem <= 0 ? count : workPerItem * count;
        int problemSize = totalWork > int.MaxValue ? int.MaxValue : (int)totalWork;
        return UseParallel(context, problemSize, threshold);
    }

    internal static bool UseParallel(ComputingContext? context, int problemSize, int threshold, string? key, string? precision = null)
    {
        if (InParallelRegion || problemSize < 2 || ParallelWorkerCount(context) <= 1)
            return false;

        switch (KernelForce.Active)
        {
            case KernelForce.Kind.Scalar:
            case KernelForce.Kind.Simd:
                return false;
            case KernelForce.Kind.Parallel:
                return true;
        }

        var preference = ComputingContext.Resolve(context).Preference;
        if (preference is DispatchPreference.Scalar or DispatchPreference.PreferSimd)
            return false;
        if (preference == DispatchPreference.PreferParallel)
            return true;

        int line = threshold;
        if (key is not null)
            line = DispatchCuts.Resolve(key, new DispatchCut(0, threshold), precision).ParallelMin;
        else if (threshold == ParallelMatrixMultiplyThreshold)
            line = DispatchCuts.Resolve(DispatchKeys.MatrixMultiply, DispatchCut.Matrix, precision).ParallelMin;
        else if (threshold == ParallelReductionThreshold)
            line = DispatchCuts.Resolve(DispatchKeys.Reduction, new DispatchCut(0, ParallelReductionThreshold), precision).ParallelMin;

        return problemSize >= line;
    }

    /// <summary>Precision suffix used when a kernel knows it is running float or double.</summary>
    internal static string? PrecisionOf<T>()
    {
        if (typeof(T) == typeof(float))
            return "float";
        if (typeof(T) == typeof(double))
            return "double";
        return null;
    }

    /// <summary>
    /// Chooses scalar, SIMD, or parallel using the reduction cut points.
    /// The <paramref name="parallelThreshold"/> argument supplies the built-in parallel line when no profile entry is loaded.
    /// </summary>
    internal static CpuExecutionMode ResolveKernelMode(
        ComputingContext? context,
        int problemSize,
        bool simdAvailable,
        int parallelThreshold = ParallelReductionThreshold,
        string? key = null,
        string? precision = null)
        => Select(
            context,
            problemSize,
            simdAvailable,
            hasParallel: true,
            key ?? DispatchKeys.Reduction,
            new DispatchCut(DispatchCut.Reduction.SimdMin, parallelThreshold),
            precision);

    /// <summary>Chooses a kernel for one catalogued entry.</summary>
    internal static CpuExecutionMode Select(
        ComputingContext? context,
        int problemSize,
        bool simdAvailable,
        bool hasParallel,
        string key,
        DispatchCut builtin,
        string? precision = null)
    {
        if (problemSize < 0)
            problemSize = 0;

        switch (KernelForce.Active)
        {
            case KernelForce.Kind.Scalar:
                return CpuExecutionMode.Normal;
            case KernelForce.Kind.Simd:
                return simdAvailable && Vector.IsHardwareAccelerated
                    ? CpuExecutionMode.Simd
                    : CpuExecutionMode.Normal;
            case KernelForce.Kind.Parallel:
                return hasParallel && !InParallelRegion && problemSize >= 2 && ParallelWorkerCount(context) > 1
                    ? CpuExecutionMode.Parallel
                    : Serial(context, problemSize, simdAvailable, key, builtin, precision);
        }

        if (InParallelRegion)
            return Serial(context, problemSize, simdAvailable, key, builtin, precision);

        var preference = ComputingContext.Resolve(context).Preference;
        if (preference == DispatchPreference.Scalar)
            return CpuExecutionMode.Normal;
        if (preference == DispatchPreference.PreferSimd)
            return Serial(context, problemSize, simdAvailable, key, builtin, precision);

        var cut = DispatchCuts.Resolve(key, builtin, precision);
        bool parallel = hasParallel
            && problemSize >= 2
            && ParallelWorkerCount(context) > 1
            && (preference == DispatchPreference.PreferParallel || problemSize >= cut.ParallelMin);
        if (parallel)
            return CpuExecutionMode.Parallel;

        return Serial(context, problemSize, simdAvailable, key, builtin, precision);
    }

    internal static bool SimdFits(int length, string key, DispatchCut builtin, ComputingContext? context = null, string? precision = null)
    {
        if (KernelForce.Active == KernelForce.Kind.Scalar)
            return false;
        if (ComputingContext.Resolve(context).Preference == DispatchPreference.Scalar)
            return false;
        if (KernelForce.Active == KernelForce.Kind.Simd)
            return Vector.IsHardwareAccelerated;
        if (!Vector.IsHardwareAccelerated || length <= 0)
            return false;
        var cut = DispatchCuts.Resolve(key, builtin, precision);
        return length >= cut.SimdMin;
    }

    private static CpuExecutionMode Serial(
        ComputingContext? context,
        int problemSize,
        bool simdAvailable,
        string key,
        DispatchCut builtin,
        string? precision)
    {
        if (!simdAvailable || !SimdFits(problemSize, key, builtin, context, precision))
            return CpuExecutionMode.Normal;
        return CpuExecutionMode.Simd;
    }

    /// <summary>
    /// Executes <paramref name="body"/> over a half-open index range.
    /// The loop body is not vectorized here, so serial execution is the scalar path.
    /// </summary>
    public static void ForEach(
        ComputingContext? context,
        int fromInclusive,
        int toExclusive,
        Action<int> body,
        long workPerItem = 1,
        int minParallelCount = 2,
        int parallelThreshold = ParallelReductionThreshold,
        CancellationToken cancellationToken = default)
    {
        int count = toExclusive - fromInclusive;
        if (count <= 0)
            return;

        cancellationToken.ThrowIfCancellationRequested();
        int problemSize = count;
        if (workPerItem > 1)
        {
            long totalWork = workPerItem * count;
            problemSize = totalWork > int.MaxValue ? int.MaxValue : (int)totalWork;
        }

        bool parallel = count >= minParallelCount
            && UseParallel(context, problemSize, parallelThreshold, DispatchKeys.Foreach);
        if (!parallel)
        {
            for (int i = fromInclusive; i < toExclusive; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                body(i);
            }

            return;
        }

        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = ParallelWorkerCount(context),
            CancellationToken = cancellationToken
        };
        RunParallel(fromInclusive, toExclusive, options, body);
    }

    /// <summary>Runs one body per worker. Nested library regions run the bodies one after another.</summary>
    internal static void RunWorkers(int workers, Action<int> body)
    {
        if (workers <= 0)
            return;
        if (workers == 1 || InParallelRegion)
        {
            for (int worker = 0; worker < workers; worker++)
                body(worker);
            return;
        }

        RunParallel(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, body);
    }

    internal static void RunParallel(int fromInclusive, int toExclusive, ParallelOptions options, Action<int> body)
    {
        EnterParallelRegion();
        try
        {
            Parallel.For(fromInclusive, toExclusive, options, body);
        }
        finally
        {
            ExitParallelRegion();
        }
    }
}
