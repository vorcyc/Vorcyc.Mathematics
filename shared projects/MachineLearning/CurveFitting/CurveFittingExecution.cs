using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.MachineLearning.CurveFitting;

/// <summary>
/// Curve-fitting dispatch. <see cref="ComputingContext.PreferSimd"/> stays serial.
/// <see cref="ComputingContext.PreferParallel"/> ignores the size line when a parallel kernel exists.
/// <see cref="ComputingContext.Auto"/> compares <c>count * workPerItem</c> with that entry's cut.
/// Below the SIMD line, or without hardware SIMD, the scalar kernel runs.
/// Call <see cref="ComputingContextExecution.ForEach"/> with the caller context.
/// </summary>
internal enum CurveFitDispatchKind
{
    Normal,
    Simd,
    Parallel
}

internal static class CurveFittingExecution
{
    /// <summary>
    /// Total work used for both Auto mode resolution and the parallel gate
    /// (<c>count * workPerItem</c>, clamped to <see cref="int.MaxValue"/>).
    /// </summary>
    public static int TotalWorkSize(int count, long workPerItem)
    {
        if (count <= 0 || workPerItem <= 0)
            return 0;
        long total = (long)count * workPerItem;
        return total > int.MaxValue ? int.MaxValue : (int)total;
    }

    /// <summary>
    /// Resolves Normal / Simd / Parallel (VectorSpan order: Parallel gate first).
    /// </summary>
    public static CurveFitDispatchKind ResolveDispatch<T>(
        ComputingContext? context, int count, long workPerItem = 1, string? key = null)
        where T : unmanaged
    {
        int problemSize = TotalWorkSize(count, workPerItem);
        var mode = ComputingContextExecution.Select(
            context,
            problemSize,
            CanUseSimdHardware<T>(),
            hasParallel: count >= 2,
            key ?? DispatchKeys.Reduction,
            new DispatchCut(DispatchCut.Reduction.SimdMin, ComputingContextExecution.ParallelReductionThreshold));
        if (mode == CpuExecutionMode.Parallel)
            return CurveFitDispatchKind.Parallel;
        if (mode == CpuExecutionMode.Normal || !CanUseSimdHardware<T>())
            return CurveFitDispatchKind.Normal;

        return CurveFitDispatchKind.Simd;
    }

    public static bool CanUseSimdHardware<T>()
        where T : unmanaged
        => typeof(T) == typeof(float) || typeof(T) == typeof(double);

    /// <summary>
    /// Splits <paramref name="length"/> across workers. The body runs the SIMD kernel on
    /// <c>[start, end)</c>. Already-nested parallel work runs those slices one after another.
    /// </summary>
    public static void ForSlices(int length, ComputingContext? context, Action<int, int, int> body)
    {
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        if (workers < 1)
            workers = 1;
        int chunk = length == 0 ? 0 : (length + workers - 1) / workers;
        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
                return;
            int end = Math.Min(start + chunk, length);
            body(worker, start, end);
        });
    }

    /// <summary>热循环取消步长（与 VSS 重构扫点相同：每 1024 项）。</summary>
    public const int CancelCheckStride = 1024;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ThrowIfCancelled(CancellationToken cancellationToken, int index = 0)
    {
        if ((index & (CancelCheckStride - 1)) == 0)
            cancellationToken.ThrowIfCancellationRequested();
    }

    // ── kernels (no parallel policy) ─────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T SumRange<T>(ReadOnlySpan<T> values, int start, int end, bool useSimd)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int count = end - start + 1;
        if (count <= 0)
            return T.Zero;

        ReadOnlySpan<T> slice = values.Slice(start, count);
        if (useSimd && CanUseSimdHardware<T>())
            return VectorSpan.Sum_Simd(slice);

        return VectorSpan.Sum_Normal(slice);
    }

    public static T MeanSquaredError<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, bool useSimd)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (a.Length != b.Length)
            throw new ArgumentException("Length mismatch.");
        int n = a.Length;
        if (n == 0)
            return T.Zero;

        Span<T> diff = n <= 256 ? stackalloc T[n] : new T[n];
        if (useSimd && CanUseSimdHardware<T>())
        {
            VectorSpan.Subtract_Simd(a, b, diff);
            return VectorSpan.Dot_Simd(diff, diff) / T.CreateChecked(n);
        }

        VectorSpan.Subtract_Normal(a, b, diff);
        return VectorSpan.Dot_Normal(diff, diff) / T.CreateChecked(n);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Dot<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, bool useSimd)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (useSimd && CanUseSimdHardware<T>())
            return VectorSpan.Dot_Simd(a, b);

        return VectorSpan.Dot_Normal(a, b);
    }

    /// <summary>
    /// Sum of squared residuals. The SIMD path evaluates <paramref name="predict"/> per point,
    /// then reduces the error vector with SIMD.
    /// </summary>
    public static T SumSquaredErrorSimd<T>(
        ReadOnlySpan<T> x, ReadOnlySpan<T> y, Func<T, T> predict, CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        int vectorSize = Vector<T>.Count;
        T sse = T.Zero;
        int i = 0;
        Span<T> predSpan = vectorSize <= 64 ? stackalloc T[vectorSize] : new T[vectorSize];
        for (; i <= n - vectorSize; i += vectorSize)
        {
            ThrowIfCancelled(cancellationToken, i);
            for (int j = 0; j < vectorSize; j++)
                predSpan[j] = predict(x[i + j]);
            var predVec = new Vector<T>(predSpan);
            var yVec = new Vector<T>(y.Slice(i, vectorSize));
            var errorVec = yVec - predVec;
            sse += Vector.Sum(Vector.Multiply(errorVec, errorVec));
        }
        for (; i < n; i++)
        {
            T error = y[i] - predict(x[i]);
            sse += error * error;
        }
        return sse;
    }

    public static void FillRbfKernelRow<T>(
        ReadOnlySpan<T> x, T xRef, T lengthScale, T signalVariance, Span<T> destination, bool useSimd)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        if (destination.Length < n)
            throw new ArgumentException("Destination too short.");

        if (useSimd && typeof(T) == typeof(float))
        {
            FillRbfKernelRowFloat(
                MemoryMarshal.Cast<T, float>(x),
                float.CreateTruncating(xRef),
                float.CreateTruncating(lengthScale),
                float.CreateTruncating(signalVariance),
                MemoryMarshal.Cast<T, float>(destination));
            return;
        }
        if (useSimd && typeof(T) == typeof(double))
        {
            FillRbfKernelRowDouble(
                MemoryMarshal.Cast<T, double>(x),
                double.CreateTruncating(xRef),
                double.CreateTruncating(lengthScale),
                double.CreateTruncating(signalVariance),
                MemoryMarshal.Cast<T, double>(destination));
            return;
        }

        T inv = T.One / (T.CreateChecked(2) * lengthScale * lengthScale);
        for (int j = 0; j < n; j++)
        {
            T d = x[j] - xRef;
            destination[j] = signalVariance * T.Exp(-(d * d) * inv);
        }
    }

    private static void FillRbfKernelRowFloat(
        ReadOnlySpan<float> x, float xRef, float lengthScale, float signalVariance, Span<float> destination)
    {
        int n = x.Length;
        int vs = Vector<float>.Count;
        var xRefV = new Vector<float>(xRef);
        float inv = 1f / (2f * lengthScale * lengthScale);
        var invV = new Vector<float>(inv);
        int j = 0;
        for (; j <= n - vs; j += vs)
        {
            var d = new Vector<float>(x.Slice(j, vs)) - xRefV;
            (d * d * invV).CopyTo(destination.Slice(j, vs));
        }
        for (; j < n; j++)
        {
            float d = x[j] - xRef;
            destination[j] = d * d * inv;
        }
        VectorSpan.Scale_Simd<float>(destination, -1f, destination);
        VectorSpan.Exp_Simd<float>(destination, destination);
        VectorSpan.Scale_Simd<float>(destination, signalVariance, destination);
    }

    private static void FillRbfKernelRowDouble(
        ReadOnlySpan<double> x, double xRef, double lengthScale, double signalVariance, Span<double> destination)
    {
        int n = x.Length;
        int vs = Vector<double>.Count;
        var xRefV = new Vector<double>(xRef);
        double inv = 1.0 / (2.0 * lengthScale * lengthScale);
        var invV = new Vector<double>(inv);
        int j = 0;
        for (; j <= n - vs; j += vs)
        {
            var d = new Vector<double>(x.Slice(j, vs)) - xRefV;
            (d * d * invV).CopyTo(destination.Slice(j, vs));
        }
        for (; j < n; j++)
        {
            double d = x[j] - xRef;
            destination[j] = d * d * inv;
        }
        VectorSpan.Scale_Simd<double>(destination, -1.0, destination);
        VectorSpan.Exp_Simd<double>(destination, destination);
        VectorSpan.Scale_Simd<double>(destination, signalVariance, destination);
    }

    public static void AccumWeightedLinearSums<T>(
        ReadOnlySpan<T> xData, ReadOnlySpan<T> yData, T xQuery, T bandwidth,
        out T wSum, out T wxSum, out T wySum, out T wxxSum, out T wxySum, bool useSimd,
        CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = xData.Length;
        wSum = wxSum = wySum = wxxSum = wxySum = T.Zero;

        if (useSimd && CanUseSimdHardware<T>() && n >= Vector<T>.Count * 2)
        {
            Span<T> w = n <= 256 ? stackalloc T[n] : new T[n];
            for (int i = 0; i < n; i++)
            {
                ThrowIfCancelled(cancellationToken, i);
                T u = T.Abs((xQuery - xData[i]) / bandwidth);
                if (u >= T.One)
                    w[i] = T.Zero;
                else
                {
                    T t = T.One - u * u * u;
                    w[i] = t * t * t;
                }
            }

            int vs = Vector<T>.Count;
            var vWSum = Vector<T>.Zero;
            var vWx = Vector<T>.Zero;
            var vWy = Vector<T>.Zero;
            var vWxx = Vector<T>.Zero;
            var vWxy = Vector<T>.Zero;
            int i0 = 0;
            for (; i0 <= n - vs; i0 += vs)
            {
                var wv = new Vector<T>(w.Slice(i0, vs));
                var xv = new Vector<T>(xData.Slice(i0, vs));
                var yv = new Vector<T>(yData.Slice(i0, vs));
                vWSum += wv;
                vWx += wv * xv;
                vWy += wv * yv;
                vWxx += wv * xv * xv;
                vWxy += wv * xv * yv;
            }
            wSum = Vector.Sum(vWSum);
            wxSum = Vector.Sum(vWx);
            wySum = Vector.Sum(vWy);
            wxxSum = Vector.Sum(vWxx);
            wxySum = Vector.Sum(vWxy);
            for (; i0 < n; i0++)
            {
                T wi = w[i0];
                T xi = xData[i0];
                T yi = yData[i0];
                wSum += wi;
                wxSum += wi * xi;
                wySum += wi * yi;
                wxxSum += wi * xi * xi;
                wxySum += wi * xi * yi;
            }
            return;
        }

        for (int i = 0; i < n; i++)
        {
            ThrowIfCancelled(cancellationToken, i);
            T u = T.Abs((xQuery - xData[i]) / bandwidth);
            T wi;
            if (u >= T.One)
                wi = T.Zero;
            else
            {
                T t = T.One - u * u * u;
                wi = t * t * t;
            }
            T xi = xData[i];
            T yi = yData[i];
            wSum += wi;
            wxSum += wi * xi;
            wySum += wi * yi;
            wxxSum += wi * xi * xi;
            wxySum += wi * xi * yi;
        }
    }
}
