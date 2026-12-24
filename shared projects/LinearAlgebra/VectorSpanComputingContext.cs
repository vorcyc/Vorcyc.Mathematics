namespace Vorcyc.Mathematics.LinearAlgebra;

using System.Numerics;
using System.Runtime.CompilerServices;
using Vorcyc.Mathematics;

/// <summary>
/// <see cref="ComputingContext"/>-aware vector span operations.
/// </summary>
public static partial class VectorSpan
{
    /// <summary>Dot product with optional execution policy.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Dot<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (a.Length != b.Length)
        {
            throw new ArgumentException("Vector lengths must be the same.", nameof(b));
        }

        return ComputingContextExecution.ResolveKernelMode(context, a.Length, simdAvailable: true, key: DispatchKeys.VectorDot, precision: ComputingContextExecution.PrecisionOf<T>()) switch
        {
            CpuExecutionMode.Normal => Dot_Normal(a, b),
            CpuExecutionMode.Parallel => Dot_Parallel(a, b, context),
            _ => Dot_Simd(a, b)
        };
    }

    /// <summary>Element sum with optional execution policy.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Sum<T>(ReadOnlySpan<T> values, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        return ComputingContextExecution.ResolveKernelMode(context, values.Length, simdAvailable: true, key: DispatchKeys.VectorSum, precision: ComputingContextExecution.PrecisionOf<T>()) switch
        {
            CpuExecutionMode.Normal => Sum_Normal(values),
            CpuExecutionMode.Parallel => Sum_Parallel(values, context),
            _ => Sum_Simd(values)
        };
    }

    /// <summary>Euclidean norm with optional execution policy.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Norm<T>(ReadOnlySpan<T> vector, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
        => T.Sqrt(Dot(vector, vector, context));

    /// <summary>Writes <c>a + b</c> with optional execution policy.</summary>
    public static void Add<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, Span<T> result, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        ValidateSameLength(a, b, result);

        switch (ComputingContextExecution.ResolveKernelMode(context, a.Length, simdAvailable: true, key: DispatchKeys.VectorAdd, precision: ComputingContextExecution.PrecisionOf<T>()))
        {
            case CpuExecutionMode.Parallel:
                Add_Parallel(a, b, result, context);
                return;
            case CpuExecutionMode.Normal:
                Add_Normal(a, b, result);
                return;
            default:
                Add_Simd(a, b, result);
                return;
        }
    }

    /// <summary>Computes <c>y += alpha * x</c> with optional execution policy.</summary>
    public static void Axpy<T>(T alpha, ReadOnlySpan<T> x, Span<T> y, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length)
        {
            throw new ArgumentException("Vector lengths must be the same.", nameof(x));
        }

        switch (ComputingContextExecution.ResolveKernelMode(context, x.Length, simdAvailable: true, key: DispatchKeys.VectorAxpy, precision: ComputingContextExecution.PrecisionOf<T>()))
        {
            case CpuExecutionMode.Parallel:
                Axpy_Parallel(alpha, x, y, context);
                return;
            case CpuExecutionMode.Normal:
                Axpy_Normal(alpha, x, y);
                return;
            default:
                Axpy_Simd(alpha, x, y);
                return;
        }
    }

    /// <summary>Writes <c>a - b</c> with optional execution policy.</summary>
    public static void Subtract<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, Span<T> result, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        ValidateSameLength(a, b, result);

        switch (ComputingContextExecution.ResolveKernelMode(context, a.Length, simdAvailable: true, key: DispatchKeys.VectorSubtract, precision: ComputingContextExecution.PrecisionOf<T>()))
        {
            case CpuExecutionMode.Parallel:
                Subtract_Parallel(a, b, result, context);
                return;
            case CpuExecutionMode.Normal:
                Subtract_Normal(a, b, result);
                return;
            default:
                Subtract_Simd(a, b, result);
                return;
        }
    }

    /// <summary>Writes <c>vector * scalar</c> with optional execution policy.</summary>
    public static void Scale<T>(ReadOnlySpan<T> vector, T scalar, Span<T> result, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (result.Length != vector.Length)
        {
            throw new ArgumentException("Result vector length must match the input vector length.", nameof(result));
        }

        switch (ComputingContextExecution.ResolveKernelMode(context, vector.Length, simdAvailable: true, key: DispatchKeys.VectorScale, precision: ComputingContextExecution.PrecisionOf<T>()))
        {
            case CpuExecutionMode.Parallel:
                Scale_Parallel(vector, scalar, result, context);
                return;
            case CpuExecutionMode.Normal:
                Scale_Normal(vector, scalar, result);
                return;
            default:
                Scale_Simd(vector, scalar, result);
                return;
        }
    }

    /// <summary>Writes the normalized vector with optional execution policy.</summary>
    public static void Normalize<T>(ReadOnlySpan<T> vector, Span<T> result, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        T norm = Norm(vector, context);
        if (norm == T.Zero)
            throw new InvalidOperationException("Cannot normalize a zero vector.");
        Scale(vector, T.One / norm, result, context);
    }

    /// <summary>Writes <c>exp(x)</c> with optional execution policy.</summary>
    public static void Exp<T>(ReadOnlySpan<T> vector, Span<T> result, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (result.Length != vector.Length)
            throw new ArgumentException("Result vector length must match the input vector length.", nameof(result));

        bool simdAvailable = typeof(T) == typeof(float) || typeof(T) == typeof(double);
        switch (ComputingContextExecution.ResolveKernelMode(context, vector.Length, simdAvailable, key: DispatchKeys.VectorExp, precision: ComputingContextExecution.PrecisionOf<T>()))
        {
            case CpuExecutionMode.Parallel:
                Exp_Parallel(vector, result, context, simdAvailable);
                return;
            case CpuExecutionMode.Normal:
                Exp_Normal(vector, result);
                return;
            default:
                Exp_Simd(vector, result);
                return;
        }
    }

    private static void ValidateSameLength<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, Span<T> result)
    {
        if (a.Length != b.Length)
        {
            throw new ArgumentException("Vector lengths must be the same.", nameof(b));
        }

        if (result.Length != a.Length)
        {
            throw new ArgumentException("Result vector length must match the input vector length.", nameof(result));
        }
    }

    internal static T Dot_Normal<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b)
        where T : struct, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (var i = 0; i < a.Length; i++)
        {
            sum += a[i] * b[i];
        }

        return sum;
    }

    internal static T Sum_Normal<T>(ReadOnlySpan<T> values)
        where T : struct, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (var i = 0; i < values.Length; i++)
        {
            sum += values[i];
        }

        return sum;
    }

    internal static void Add_Normal<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, Span<T> result)
        where T : struct, IFloatingPointIeee754<T>
    {
        for (var i = 0; i < a.Length; i++)
        {
            result[i] = a[i] + b[i];
        }
    }

    internal static void Scale_Normal<T>(ReadOnlySpan<T> vector, T scalar, Span<T> result)
        where T : struct, IFloatingPointIeee754<T>
    {
        for (var i = 0; i < vector.Length; i++)
        {
            result[i] = vector[i] * scalar;
        }
    }

    internal static void Axpy_Normal<T>(T alpha, ReadOnlySpan<T> x, Span<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        for (var i = 0; i < x.Length; i++)
        {
            y[i] += alpha * x[i];
        }
    }

    internal static void Subtract_Normal<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, Span<T> result)
        where T : struct, IFloatingPointIeee754<T>
    {
        for (var i = 0; i < a.Length; i++)
        {
            result[i] = a[i] - b[i];
        }
    }

    private static void Axpy_Parallel<T>(T alpha, ReadOnlySpan<T> x, Span<T> y, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var xData = x.ToArray();
        var yData = y.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        int length = xData.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            int count = end - start;
            if (ChunkSimd(count, DispatchKeys.VectorAxpy))
                Axpy_Simd(alpha, xData.AsSpan(start, count), yData.AsSpan(start, count));
            else
                Axpy_Normal(alpha, xData.AsSpan(start, count), yData.AsSpan(start, count));
        });

        yData.AsSpan().CopyTo(y);
    }

    private static void Subtract_Parallel<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, Span<T> result, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var aData = a.ToArray();
        var bData = b.ToArray();
        var outData = GC.AllocateUninitializedArray<T>(result.Length);
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        int length = aData.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            int count = end - start;
            if (ChunkSimd(count, DispatchKeys.VectorSubtract))
                Subtract_Simd(aData.AsSpan(start, count), bData.AsSpan(start, count), outData.AsSpan(start, count));
            else
                Subtract_Normal(aData.AsSpan(start, count), bData.AsSpan(start, count), outData.AsSpan(start, count));
        });

        outData.AsSpan().CopyTo(result);
    }

    private static T Dot_Parallel<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
        => ReduceParallel(a.Length, context, (dataA, dataB, start, end) =>
        {
            int count = end - start;
            var left = dataA.AsSpan(start, count);
            var right = dataB.AsSpan(start, count);
            return ChunkSimd(count, DispatchKeys.VectorDot) ? Dot_Simd(left, right) : Dot_Normal(left, right);
        }, a.ToArray(), b.ToArray());

    private static T Sum_Parallel<T>(ReadOnlySpan<T> values, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var data = values.ToArray();
        return ReduceParallel(values.Length, context, (array, _, start, end) =>
        {
            int count = end - start;
            var slice = array.AsSpan(start, count);
            return ChunkSimd(count, DispatchKeys.VectorSum) ? Sum_Simd(slice) : Sum_Normal(slice);
        }, data, Array.Empty<T>());
    }

    private static void Add_Parallel<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, Span<T> result, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var aData = a.ToArray();
        var bData = b.ToArray();
        var outData = GC.AllocateUninitializedArray<T>(result.Length);
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        int length = aData.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            int count = end - start;
            if (ChunkSimd(count, DispatchKeys.VectorAdd))
                Add_Simd(aData.AsSpan(start, count), bData.AsSpan(start, count), outData.AsSpan(start, count));
            else
                Add_Normal(aData.AsSpan(start, count), bData.AsSpan(start, count), outData.AsSpan(start, count));
        });

        outData.AsSpan(0, result.Length).CopyTo(result);
    }

    private static void Scale_Parallel<T>(ReadOnlySpan<T> vector, T scalar, Span<T> result, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var data = vector.ToArray();
        var outData = GC.AllocateUninitializedArray<T>(result.Length);
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            int count = end - start;
            if (ChunkSimd(count, DispatchKeys.VectorScale))
                Scale_Simd(data.AsSpan(start, count), scalar, outData.AsSpan(start, count));
            else
                Scale_Normal(data.AsSpan(start, count), scalar, outData.AsSpan(start, count));
        });

        outData.AsSpan(0, result.Length).CopyTo(result);
    }

    private static void Exp_Normal<T>(ReadOnlySpan<T> vector, Span<T> result)
        where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = 0; i < vector.Length; i++)
            result[i] = T.Exp(vector[i]);
    }

    private static void Exp_Parallel<T>(ReadOnlySpan<T> vector, Span<T> result, ComputingContext? context, bool simdAvailable)
        where T : struct, IFloatingPointIeee754<T>
    {
        var data = vector.ToArray();
        var outData = GC.AllocateUninitializedArray<T>(result.Length);
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;
        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
                return;
            int count = Math.Min(start + chunk, length) - start;
            if (simdAvailable && ChunkSimd(count, DispatchKeys.VectorExp))
                Exp_Simd(data.AsSpan(start, count), outData.AsSpan(start, count));
            else
                Exp_Normal(data.AsSpan(start, count), outData.AsSpan(start, count));
        });
        outData.AsSpan(0, result.Length).CopyTo(result);
    }

    private static T ReduceParallel<T>(
        int length,
        ComputingContext? context,
        Func<T[], T[], int, int, T> accumulate,
        T[] primary,
        T[] secondary)
        where T : struct, IFloatingPointIeee754<T>
    {
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new T[workers];
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            partials[worker] = accumulate(primary, secondary, start, end);
        });

        T sum = T.Zero;
        for (var i = 0; i < partials.Length; i++)
        {
            sum += partials[i];
        }

        return sum;
    }

    private static bool ChunkSimd(int length, string key)
        => ComputingContextExecution.SimdFits(length, key, DispatchCut.Reduction);
}
