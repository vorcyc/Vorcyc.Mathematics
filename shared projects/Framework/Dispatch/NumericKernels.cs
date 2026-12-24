using System.Numerics;
using System.Runtime.CompilerServices;

namespace Vorcyc.Mathematics.Dispatch;

/// <summary>
/// Dot products, sum of squares, and multiply-add that follow <see cref="ComputingContext"/>.
/// <see cref="float"/> and <see cref="double"/> use <see cref="Vector{T}"/> when the resolved mode is not
/// <see cref="CpuExecutionMode.Normal"/>. Other types stay on a scalar loop; a parallel reduction is still split by index.
/// </summary>
public static class SampleKernels
{
    /// <summary>
    /// Context for a kernel nested under a loop that is already parallel.
    /// The inner call stays on serial SIMD so it does not start another <see cref="Parallel.For"/>.
    /// </summary>
    public static ComputingContext Nested(ComputingContext? context, bool outerParallel)
    {
        if (!outerParallel)
            return context ?? ComputingContext.Resolve(null);

        var resolved = context ?? ComputingContext.Resolve(null);
        if (resolved.Preference == DispatchPreference.Scalar)
            return ComputingContext.Scalar;
        return ComputingContext.PreferSimd;
    }

    /// <summary>Dot product of two equal-length vectors.</summary>
    public static T Dot<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (left.Length != right.Length)
            throw new ArgumentException("Dot-product vectors must have the same length.");
        if (left.Length == 0)
            return T.Zero;

        if (ComputingContextExecution.UseParallel(context, left.Length, ComputingContextExecution.ParallelReductionThreshold, DispatchKeys.VectorDot, ComputingContextExecution.PrecisionOf<T>()))
        {
            var a = new T[left.Length];
            var b = new T[right.Length];
            left.CopyTo(a);
            right.CopyTo(b);
            return Dot(a, 0, b, 0, a.Length, Nested(context, true));
        }

        return DotSpan(left, right, context);
    }

    /// <summary>Dot product of two array slices. Safe to call from a <see cref="ComputingContextExecution.ForEach"/> body.</summary>
    public static T Dot<T>(T[] left, int leftOffset, T[] right, int rightOffset, int count, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (count <= 0)
            return T.Zero;
        if ((uint)leftOffset > (uint)left.Length || leftOffset + count > left.Length)
            throw new ArgumentOutOfRangeException(nameof(leftOffset));
        if ((uint)rightOffset > (uint)right.Length || rightOffset + count > right.Length)
            throw new ArgumentOutOfRangeException(nameof(rightOffset));

        if (ComputingContextExecution.UseParallel(context, count, ComputingContextExecution.ParallelReductionThreshold, DispatchKeys.VectorDot, ComputingContextExecution.PrecisionOf<T>()))
            return Dot_Parallel(left, leftOffset, right, rightOffset, count, context);

        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true, key: DispatchKeys.VectorDot, precision: ComputingContextExecution.PrecisionOf<T>());
        if (mode != CpuExecutionMode.Normal && typeof(T) == typeof(float))
            return Reinterpret<T, float>(DotFloat((float[])(object)left, leftOffset, (float[])(object)right, rightOffset, count));
        if (mode != CpuExecutionMode.Normal && typeof(T) == typeof(double))
            return Reinterpret<T, double>(DotDouble((double[])(object)left, leftOffset, (double[])(object)right, rightOffset, count));

        T sum = T.Zero;
        for (int i = 0; i < count; i++)
            sum += left[leftOffset + i] * right[rightOffset + i];
        return sum;
    }

    /// <summary>Sum of squares of an array slice.</summary>
    public static T SumOfSquares<T>(T[] values, int offset, int count, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => Dot(values, offset, values, offset, count, context);

    /// <summary><c>destination[i] += scale * source[i]</c> over equal lengths.</summary>
    public static void MultiplyAdd<T>(T[] destination, int destinationOffset, T[] source, int sourceOffset, int count, T scale, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (count <= 0)
            return;
        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true, key: DispatchKeys.VectorAxpy, precision: ComputingContextExecution.PrecisionOf<T>());
        if (ComputingContextExecution.UseParallel(context, count, ComputingContextExecution.ParallelReductionThreshold, DispatchKeys.VectorAxpy, ComputingContextExecution.PrecisionOf<T>()))
        {
            int workers = ComputingContextExecution.ParallelWorkerCount(context);
            int chunk = (count + workers - 1) / workers;
            ComputingContextExecution.RunWorkers(workers, worker =>
            {
                int start = worker * chunk;
                if (start >= count)
                    return;
                int length = Math.Min(chunk, count - start);
                MultiplyAdd(destination, destinationOffset + start, source, sourceOffset + start, length, scale, Nested(context, true));
            });
            return;
        }

        if (mode != CpuExecutionMode.Normal && typeof(T) == typeof(float))
        {
            MultiplyAddFloat((float[])(object)destination, destinationOffset, (float[])(object)source, sourceOffset, count, (float)(object)scale);
            return;
        }

        if (mode != CpuExecutionMode.Normal && typeof(T) == typeof(double))
        {
            MultiplyAddDouble((double[])(object)destination, destinationOffset, (double[])(object)source, sourceOffset, count, (double)(object)scale);
            return;
        }

        for (int i = 0; i < count; i++)
            destination[destinationOffset + i] += scale * source[sourceOffset + i];
    }

    static T DotSpan<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = left.Length;
        var mode = ComputingContextExecution.ResolveKernelMode(context, n, true, key: DispatchKeys.VectorDot, precision: ComputingContextExecution.PrecisionOf<T>());
        if (mode != CpuExecutionMode.Normal && typeof(T) == typeof(float))
        {
            float sum = DotFloat(Unsafe.As<ReadOnlySpan<T>, ReadOnlySpan<float>>(ref left), Unsafe.As<ReadOnlySpan<T>, ReadOnlySpan<float>>(ref right));
            return (T)(object)sum;
        }

        if (mode != CpuExecutionMode.Normal && typeof(T) == typeof(double))
        {
            double sum = DotDouble(Unsafe.As<ReadOnlySpan<T>, ReadOnlySpan<double>>(ref left), Unsafe.As<ReadOnlySpan<T>, ReadOnlySpan<double>>(ref right));
            return (T)(object)sum;
        }

        T total = T.Zero;
        for (int i = 0; i < n; i++)
            total += left[i] * right[i];
        return total;
    }

    static T Dot_Parallel<T>(T[] left, int leftOffset, T[] right, int rightOffset, int count, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new T[workers];
        int chunk = (count + workers - 1) / workers;
        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= count)
                return;
            int length = Math.Min(chunk, count - start);
            partials[worker] = Dot(left, leftOffset + start, right, rightOffset + start, length, Nested(context, true));
        });

        T sum = T.Zero;
        for (int i = 0; i < partials.Length; i++)
            sum += partials[i];
        return sum;
    }

    static float DotFloat(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        int width = Vector<float>.Count;
        int i = 0;
        var acc = Vector<float>.Zero;
        for (; i + width <= left.Length; i += width)
            acc += new Vector<float>(left.Slice(i, width)) * new Vector<float>(right.Slice(i, width));
        float sum = Vector.Dot(acc, Vector<float>.One);
        for (; i < left.Length; i++)
            sum += left[i] * right[i];
        return sum;
    }

    static double DotDouble(ReadOnlySpan<double> left, ReadOnlySpan<double> right)
    {
        int width = Vector<double>.Count;
        int i = 0;
        var acc = Vector<double>.Zero;
        for (; i + width <= left.Length; i += width)
            acc += new Vector<double>(left.Slice(i, width)) * new Vector<double>(right.Slice(i, width));
        double sum = Vector.Dot(acc, Vector<double>.One);
        for (; i < left.Length; i++)
            sum += left[i] * right[i];
        return sum;
    }

    static float DotFloat(float[] left, int leftOffset, float[] right, int rightOffset, int count)
    {
        int width = Vector<float>.Count;
        int i = 0;
        var acc = Vector<float>.Zero;
        for (; i + width <= count; i += width)
            acc += new Vector<float>(left, leftOffset + i) * new Vector<float>(right, rightOffset + i);
        float sum = Vector.Dot(acc, Vector<float>.One);
        for (; i < count; i++)
            sum += left[leftOffset + i] * right[rightOffset + i];
        return sum;
    }

    static double DotDouble(double[] left, int leftOffset, double[] right, int rightOffset, int count)
    {
        int width = Vector<double>.Count;
        int i = 0;
        var acc = Vector<double>.Zero;
        for (; i + width <= count; i += width)
            acc += new Vector<double>(left, leftOffset + i) * new Vector<double>(right, rightOffset + i);
        double sum = Vector.Dot(acc, Vector<double>.One);
        for (; i < count; i++)
            sum += left[leftOffset + i] * right[rightOffset + i];
        return sum;
    }

    static void MultiplyAddFloat(float[] destination, int destinationOffset, float[] source, int sourceOffset, int count, float scale)
    {
        int width = Vector<float>.Count;
        var scaleV = new Vector<float>(scale);
        int i = 0;
        for (; i + width <= count; i += width)
        {
            var next = new Vector<float>(destination, destinationOffset + i) + scaleV * new Vector<float>(source, sourceOffset + i);
            next.CopyTo(destination, destinationOffset + i);
        }

        for (; i < count; i++)
            destination[destinationOffset + i] += scale * source[sourceOffset + i];
    }

    static void MultiplyAddDouble(double[] destination, int destinationOffset, double[] source, int sourceOffset, int count, double scale)
    {
        int width = Vector<double>.Count;
        var scaleV = new Vector<double>(scale);
        int i = 0;
        for (; i + width <= count; i += width)
        {
            var next = new Vector<double>(destination, destinationOffset + i) + scaleV * new Vector<double>(source, sourceOffset + i);
            next.CopyTo(destination, destinationOffset + i);
        }

        for (; i < count; i++)
            destination[destinationOffset + i] += scale * source[sourceOffset + i];
    }

    static T Reinterpret<T, TConcrete>(TConcrete value)
        where T : struct
        where TConcrete : struct
        => (T)(object)value;

    /// <summary>
    /// One-sided complex product <c>(re1 + i im1) * (re2 + i im2) * scale</c>, written back into the first pair.
    /// Bins are independent. <see cref="float"/> and <see cref="double"/> use SIMD when the resolved mode is not Normal.
    /// </summary>
    public static void ComplexMultiply<T>(T[] re1, T[] im1, T[] re2, T[] im2, int count, T scale, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (count <= 0)
            return;

        if (ComputingContextExecution.UseParallel(context, count))
        {
            const int chunk = 256;
            int chunks = (count + chunk - 1) / chunk;
            var simd = Nested(context, true);
            ComputingContextExecution.ForEach(context, 0, chunks, c =>
            {
                int start = c * chunk;
                int n = Math.Min(chunk, count - start);
                ComplexMultiplyRange(re1, im1, re2, im2, start, n, scale, simd);
            }, workPerItem: chunk);
            return;
        }

        ComplexMultiplyRange(re1, im1, re2, im2, 0, count, scale, context);
    }

    static void ComplexMultiplyRange<T>(T[] re1, T[] im1, T[] re2, T[] im2, int offset, int count, T scale, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true, key: DispatchKeys.Reduction, precision: ComputingContextExecution.PrecisionOf<T>());
        if (mode != CpuExecutionMode.Normal && typeof(T) == typeof(float))
        {
            ComplexMultiplyFloat((float[])(object)re1, (float[])(object)im1, (float[])(object)re2, (float[])(object)im2, offset, count, (float)(object)scale);
            return;
        }

        if (mode != CpuExecutionMode.Normal && typeof(T) == typeof(double))
        {
            ComplexMultiplyDouble((double[])(object)re1, (double[])(object)im1, (double[])(object)re2, (double[])(object)im2, offset, count, (double)(object)scale);
            return;
        }

        for (int i = 0; i < count; i++)
        {
            int k = offset + i;
            T re = re1[k] * re2[k] - im1[k] * im2[k];
            T im = re1[k] * im2[k] + im1[k] * re2[k];
            re1[k] = re * scale;
            im1[k] = im * scale;
        }
    }

    static void ComplexMultiplyFloat(float[] re1, float[] im1, float[] re2, float[] im2, int offset, int count, float scale)
    {
        int width = Vector<float>.Count;
        var scaleV = new Vector<float>(scale);
        int i = 0;
        for (; i + width <= count; i += width)
        {
            int k = offset + i;
            var a = new Vector<float>(re1, k);
            var b = new Vector<float>(im1, k);
            var c = new Vector<float>(re2, k);
            var d = new Vector<float>(im2, k);
            ((a * c - b * d) * scaleV).CopyTo(re1, k);
            ((a * d + b * c) * scaleV).CopyTo(im1, k);
        }

        for (; i < count; i++)
        {
            int k = offset + i;
            float re = re1[k] * re2[k] - im1[k] * im2[k];
            float im = re1[k] * im2[k] + im1[k] * re2[k];
            re1[k] = re * scale;
            im1[k] = im * scale;
        }
    }

    static void ComplexMultiplyDouble(double[] re1, double[] im1, double[] re2, double[] im2, int offset, int count, double scale)
    {
        int width = Vector<double>.Count;
        var scaleV = new Vector<double>(scale);
        int i = 0;
        for (; i + width <= count; i += width)
        {
            int k = offset + i;
            var a = new Vector<double>(re1, k);
            var b = new Vector<double>(im1, k);
            var c = new Vector<double>(re2, k);
            var d = new Vector<double>(im2, k);
            ((a * c - b * d) * scaleV).CopyTo(re1, k);
            ((a * d + b * c) * scaleV).CopyTo(im1, k);
        }

        for (; i < count; i++)
        {
            int k = offset + i;
            double re = re1[k] * re2[k] - im1[k] * im2[k];
            double im = re1[k] * im2[k] + im1[k] * re2[k];
            re1[k] = re * scale;
            im1[k] = im * scale;
        }
    }
}
