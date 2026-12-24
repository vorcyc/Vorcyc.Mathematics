using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
namespace Vorcyc.Mathematics.MachineLearning.CurveFitting;
internal static class LogarithmicRegression
{
    /// <summary>
    /// 对数回归：拟合 y = a + b * ln(x)。
    /// </summary>
    /// <typeparam name="T">数据类型，必须实现 IFloatingPointIeee754 接口。</typeparam>
    /// <param name="xData">自变量数据数组。</param>
    /// <param name="yData">因变量数据数组。</param>
    /// <returns>返回拟合结果，包括预测函数、拟合参数和均方误差。</returns>
    /// <exception cref="ArgumentException">当 xData 和 yData 的长度不同时抛出。</exception>
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FitResult<T> Fit_Normal<T>(
        Span<T> xData, Span<T> yData, CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (xData.Length != yData.Length)
            throw new ArgumentException("The length of xData and yData must be the same.");
        int n = xData.Length;
        T tn = T.CreateChecked(n);
        T sumX = T.Zero;
        T sumY = T.Zero;
        T sumLnX = T.Zero;
        T sumLnX2 = T.Zero;
        T sumYLnX = T.Zero;
        for (int i = 0; i < n; i++)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            if (xData[i] <= T.Zero)
                throw new ArgumentException("xData must be positive for logarithm transformation.");
            T lnX = T.Log(xData[i]);
            sumX += xData[i];
            sumY += yData[i];
            sumLnX += lnX;
            sumLnX2 += lnX * lnX;
            sumYLnX += yData[i] * lnX;
        }
        T b = (tn * sumYLnX - sumY * sumLnX) / (tn * sumLnX2 - sumLnX * sumLnX);
        T a = (sumY - b * sumLnX) / tn;
        Func<T, T> predict = x => a + b * T.Log(x);
        T mse = T.Zero;
        for (int i = 0; i < n; i++)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            T error = yData[i] - predict(xData[i]);
            mse += error * error;
        }
        mse /= tn;
        return new FitResult<T>(predict, new T[] { a, b }, mse);
    }
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitResult<T> Fit_Simd<T>(
        Span<T> xData, Span<T> yData, CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            var xDataFloat = MemoryMarshal.Cast<T, float>(xData);
            var yDataFloat = MemoryMarshal.Cast<T, float>(yData);
            return Fit_Simd_Single(xDataFloat, yDataFloat, cancellationToken).ToGeneric<T>();
        }
        else if (typeof(T) == typeof(double))
        {
            var xDataDouble = MemoryMarshal.Cast<T, double>(xData);
            var yDataDouble = MemoryMarshal.Cast<T, double>(yData);
            return Fit_Simd_Double(xDataDouble, yDataDouble, cancellationToken).ToGeneric<T>();
        }
        else
        {
            throw new NotSupportedException("Only float and double types are supported.");
        }
    }

    /// <summary>
    /// 对数回归的并行路径：分段调用 SIMD 累加，再合并充分统计量。
    /// 低于共享并行阈值时走 <see cref="Fit_Simd{T}"/>。非 float/double 没有 SIMD 内核，退回 <see cref="Fit_Normal{T}"/>。
    /// </summary>
    internal static FitResult<T> Fit_Parallel<T>(
        Span<T> xData, Span<T> yData, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (!ComputingContextExecution.UseParallel(context, xData.Length, 0))
        {
            if (typeof(T) == typeof(float) || typeof(T) == typeof(double))
                return Fit_Simd(xData, yData, cancellationToken);
            return Fit_Normal(xData, yData, cancellationToken);
        }
        if (typeof(T) == typeof(float))
        {
            return Fit_Parallel_Single(
                MemoryMarshal.Cast<T, float>(xData).ToArray(),
                MemoryMarshal.Cast<T, float>(yData).ToArray(),
                context, cancellationToken).ToGeneric<T>();
        }
        if (typeof(T) == typeof(double))
        {
            return Fit_Parallel_Double(
                MemoryMarshal.Cast<T, double>(xData).ToArray(),
                MemoryMarshal.Cast<T, double>(yData).ToArray(),
                context, cancellationToken).ToGeneric<T>();
        }
        return Fit_Normal(xData, yData, cancellationToken);
    }

    /// <summary>
    /// 对数回归：拟合 y = a + b * ln(x)，使用 SIMD 优化。
    /// </summary>
    /// <typeparam name="T">数据类型，必须实现 IFloatingPointIeee754 接口。</typeparam>
    /// <param name="xData">自变量数据数组。</param>
    /// <param name="yData">因变量数据数组。</param>
    /// <returns>返回拟合结果，包括预测函数、拟合参数和均方误差。</returns>
    /// <exception cref="ArgumentException">当 xData 和 yData 的长度不同时抛出。</exception>
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitResultFp32 Fit_Simd_Single(
        Span<float> xData, Span<float> yData, CancellationToken cancellationToken = default)
    {
        int n = xData.Length;
        float tn = n;
        AccumulateLogSingle(xData, yData, out float sumX, out float sumY, out float sumLnX, out float sumLnX2, out float sumYLnX, cancellationToken);
        // 计算系数 a 和 b
        var b = (tn * sumYLnX - sumY * sumLnX) / (tn * sumLnX2 - sumLnX * sumLnX);
        var a = (sumY - b * sumLnX) / tn;
        // 定义预测函数
        Func<float, float> predict = x => a + b * float.Log(x);
        float mse = CurveFittingExecution.SumSquaredErrorSimd(xData, yData, predict, cancellationToken) / tn;
        // 返回拟合结果
        return new FitResultFp32(predict, [a, b], mse);
    }
    /// <summary>
    /// 对数回归：拟合 y = a + b * ln(x)，使用 SIMD 优化。
    /// </summary>
    /// <typeparam name="T">数据类型，必须实现 IFloatingPointIeee754 接口。</typeparam>
    /// <param name="xData">自变量数据数组。</param>
    /// <param name="yData">因变量数据数组。</param>
    /// <returns>返回拟合结果，包括预测函数、拟合参数和均方误差。</returns>
    /// <exception cref="ArgumentException">当 xData 和 yData 的长度不同时抛出。</exception>
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitResultFp64 Fit_Simd_Double(
        Span<double> xData, Span<double> yData, CancellationToken cancellationToken = default)
    {
        int n = xData.Length;
        double tn = n;
        AccumulateLogDouble(xData, yData, out double sumX, out double sumY, out double sumLnX, out double sumLnX2, out double sumYLnX, cancellationToken);
        // 计算系数 a 和 b
        var b = (tn * sumYLnX - sumY * sumLnX) / (tn * sumLnX2 - sumLnX * sumLnX);
        var a = (sumY - b * sumLnX) / tn;
        // 定义预测函数
        Func<double, double> predict = x => a + b * double.Log(x);
        double mse = CurveFittingExecution.SumSquaredErrorSimd(xData, yData, predict, cancellationToken) / tn;
        // 返回拟合结果
        return new FitResultFp64(predict, [a, b], mse);
    }

    private static FitResultFp32 Fit_Parallel_Single(
        float[] xData, float[] yData, ComputingContext? context, CancellationToken cancellationToken)
    {
        int n = xData.Length;
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var sumX = new float[workers];
        var sumY = new float[workers];
        var sumLnX = new float[workers];
        var sumLnX2 = new float[workers];
        var sumYLnX = new float[workers];
        CurveFittingExecution.ForSlices(n, context, (worker, start, end) =>
        {
            int len = end - start;
            AccumulateLogSingle(
                xData.AsSpan(start, len), yData.AsSpan(start, len),
                out sumX[worker], out sumY[worker], out sumLnX[worker], out sumLnX2[worker], out sumYLnX[worker],
                cancellationToken);
        });
        float sx = 0f, sy = 0f, sl = 0f, sl2 = 0f, syl = 0f;
        for (int w = 0; w < workers; w++)
        {
            sx += sumX[w];
            sy += sumY[w];
            sl += sumLnX[w];
            sl2 += sumLnX2[w];
            syl += sumYLnX[w];
        }
        float tn = n;
        float b = (tn * syl - sy * sl) / (tn * sl2 - sl * sl);
        float a = (sy - b * sl) / tn;
        Func<float, float> predict = x => a + b * float.Log(x);
        var sseParts = new float[workers];
        CurveFittingExecution.ForSlices(n, context, (worker, start, end) =>
        {
            int len = end - start;
            sseParts[worker] = CurveFittingExecution.SumSquaredErrorSimd(
                xData.AsSpan(start, len), yData.AsSpan(start, len), predict, cancellationToken);
        });
        float sse = 0f;
        for (int w = 0; w < workers; w++)
            sse += sseParts[w];
        return new FitResultFp32(predict, [a, b], sse / tn);
    }

    private static FitResultFp64 Fit_Parallel_Double(
        double[] xData, double[] yData, ComputingContext? context, CancellationToken cancellationToken)
    {
        int n = xData.Length;
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var sumX = new double[workers];
        var sumY = new double[workers];
        var sumLnX = new double[workers];
        var sumLnX2 = new double[workers];
        var sumYLnX = new double[workers];
        CurveFittingExecution.ForSlices(n, context, (worker, start, end) =>
        {
            int len = end - start;
            AccumulateLogDouble(
                xData.AsSpan(start, len), yData.AsSpan(start, len),
                out sumX[worker], out sumY[worker], out sumLnX[worker], out sumLnX2[worker], out sumYLnX[worker],
                cancellationToken);
        });
        double sx = 0, sy = 0, sl = 0, sl2 = 0, syl = 0;
        for (int w = 0; w < workers; w++)
        {
            sx += sumX[w];
            sy += sumY[w];
            sl += sumLnX[w];
            sl2 += sumLnX2[w];
            syl += sumYLnX[w];
        }
        double tn = n;
        double b = (tn * syl - sy * sl) / (tn * sl2 - sl * sl);
        double a = (sy - b * sl) / tn;
        Func<double, double> predict = x => a + b * double.Log(x);
        var sseParts = new double[workers];
        CurveFittingExecution.ForSlices(n, context, (worker, start, end) =>
        {
            int len = end - start;
            sseParts[worker] = CurveFittingExecution.SumSquaredErrorSimd(
                xData.AsSpan(start, len), yData.AsSpan(start, len), predict, cancellationToken);
        });
        double sse = 0;
        for (int w = 0; w < workers; w++)
            sse += sseParts[w];
        return new FitResultFp64(predict, [a, b], sse / tn);
    }

    private static void AccumulateLogSingle(
        ReadOnlySpan<float> xData, ReadOnlySpan<float> yData,
        out float sumX, out float sumY, out float sumLnX, out float sumLnX2, out float sumYLnX,
        CancellationToken cancellationToken)
    {
        int n = xData.Length;
        int vectorSize = Vector<float>.Count;
        sumX = 0f;
        sumY = 0f;
        sumLnX = 0f;
        sumLnX2 = 0f;
        sumYLnX = 0f;
        int i = 0;
        for (; i <= n - vectorSize; i += vectorSize)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            var xVec = new Vector<float>(xData.Slice(i, vectorSize));
            var yVec = new Vector<float>(yData.Slice(i, vectorSize));
            var lnXVec = Vector.Log(xVec);
            sumX += Vector.Sum(xVec);
            sumY += Vector.Sum(yVec);
            sumLnX += Vector.Sum(lnXVec);
            sumLnX2 += Vector.Sum(lnXVec * lnXVec);
            sumYLnX += Vector.Sum(yVec * lnXVec);
        }
        for (; i < n; i++)
        {
            if (xData[i] <= 0f)
                throw new ArgumentException("xData must be positive for logarithm transformation.");
            var lnX = MathF.Log(xData[i]);
            sumX += xData[i];
            sumY += yData[i];
            sumLnX += lnX;
            sumLnX2 += lnX * lnX;
            sumYLnX += yData[i] * lnX;
        }
    }

    private static void AccumulateLogDouble(
        ReadOnlySpan<double> xData, ReadOnlySpan<double> yData,
        out double sumX, out double sumY, out double sumLnX, out double sumLnX2, out double sumYLnX,
        CancellationToken cancellationToken)
    {
        int n = xData.Length;
        int vectorSize = Vector<double>.Count;
        sumX = 0.0;
        sumY = 0.0;
        sumLnX = 0.0;
        sumLnX2 = 0.0;
        sumYLnX = 0.0;
        int i = 0;
        for (; i <= n - vectorSize; i += vectorSize)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            var xVec = new Vector<double>(xData.Slice(i, vectorSize));
            var yVec = new Vector<double>(yData.Slice(i, vectorSize));
            var lnXVec = Vector.Log(xVec);
            sumX += Vector.Sum(xVec);
            sumY += Vector.Sum(yVec);
            sumLnX += Vector.Sum(lnXVec);
            sumLnX2 += Vector.Sum(lnXVec * lnXVec);
            sumYLnX += Vector.Sum(yVec * lnXVec);
        }
        for (; i < n; i++)
        {
            if (xData[i] <= 0.0)
                throw new ArgumentException("xData must be positive for logarithm transformation.");
            var lnX = double.Log(xData[i]);
            sumX += xData[i];
            sumY += yData[i];
            sumLnX += lnX;
            sumLnX2 += lnX * lnX;
            sumYLnX += yData[i] * lnX;
        }
    }

    internal static void TEST()
    {
        // 生成 1000 个测试数据点
        int dataSize = 1000;
        var xData = new double[dataSize];
        var yData = new double[dataSize];
        // 填充数据：y = 2 + 3 * ln(x + 1)
        for (int i = 0; i < dataSize; i++)
        {
            xData[i] = (i * 0.1) + 1.0;         // x 从 1.0 到 100.9，步长 0.1
            yData[i] = (2.0 + 3.0 * Math.Log(xData[i])); // y = 2 + 3 * ln(x)
        }
        // 调用 Logarithmic 方法，拟合对数函数
        var result = Fit_Normal<double>(xData, yData);
        // 输出结果
        Console.WriteLine("拟合参数 (Coefficients):");
        for (int i = 0; i < result.Parameters.Length; i++)
        {
            Console.WriteLine($"a{i}: {result.Parameters[i]:F4}");
        }
        Console.WriteLine($"均方误差 (MSE): {result.MeanSquaredError:F4}");
        // 验证前 5 个和后 5 个预测值
        Console.WriteLine("\n预测值（前 5 个和后 5 个）：");
        for (int i = 0; i < 5; i++)
        {
            var predicted = result.Predict(xData[i]);
            Console.WriteLine($"x: {xData[i]:F1}, y实际: {yData[i]:F1}, y预测: {predicted:F4}");
        }
        for (int i = dataSize - 5; i < dataSize; i++)
        {
            var predicted = result.Predict(xData[i]);
            Console.WriteLine($"x: {xData[i]:F1}, y实际: {yData[i]:F1}, y预测: {predicted:F4}");
        }
    }
    internal static void CompareFitMethods()
    {
        // 生成 1000 个测试数据点
        int dataSize = 1000;
        var xData = new double[dataSize];
        var yData = new double[dataSize];
        // 填充数据：y = 2 + 3 * ln(x + 1)
        for (int i = 0; i < dataSize; i++)
        {
            xData[i] = (i * 0.1) + 1.0;         // x 从 1.0 到 100.9，步长 0.1
            yData[i] = (2.0 + 3.0 * Math.Log(xData[i])); // y = 2 + 3 * ln(x)
        }
        // 测量 Fit_Normal 的执行时间
        var stopwatch = Stopwatch.StartNew();
        var resultNormal = Fit_Normal<double>(xData, yData);
        stopwatch.Stop();
        var normalTime = stopwatch.ElapsedMilliseconds;
        // 测量 Fit_Simd 的执行时间
        stopwatch.Restart();
        var resultSIMD = Fit_Simd<double>(xData, yData);
        stopwatch.Stop();
        var simdTime = stopwatch.ElapsedMilliseconds;
        // 输出结果
        Console.WriteLine("Fit_Normal 拟合参数 (Coefficients):");
        for (int i = 0; i < resultNormal.Parameters.Length; i++)
        {
            Console.WriteLine($"a{i}: {resultNormal.Parameters[i]:F4}");
        }
        Console.WriteLine($"Fit_Normal 均方误差 (MSE): {resultNormal.MeanSquaredError:F4}");
        Console.WriteLine($"Fit_Normal 执行时间: {normalTime} ms");
        Console.WriteLine("\nFit_Simd 拟合参数 (Coefficients):");
        for (int i = 0; i < resultSIMD.Parameters.Length; i++)
        {
            Console.WriteLine($"a{i}: {resultSIMD.Parameters[i]:F4}");
        }
        Console.WriteLine($"Fit_Simd 均方误差 (MSE): {resultSIMD.MeanSquaredError:F4}");
        Console.WriteLine($"Fit_Simd 执行时间: {simdTime} ms");
        // 输出前 5 个和后 5 个实际值和拟合值
        Console.WriteLine("\nFit_Normal 预测值（前 5 个和后 5 个）：");
        for (int i = 0; i < 5; i++)
        {
            var predicted = resultNormal.Predict(xData[i]);
            Console.WriteLine($"x: {xData[i]:F1}, y实际: {yData[i]:F1}, y预测: {predicted:F4}");
        }
        for (int i = dataSize - 5; i < dataSize; i++)
        {
            var predicted = resultNormal.Predict(xData[i]);
            Console.WriteLine($"x: {xData[i]:F1}, y实际: {yData[i]:F1}, y预测: {predicted:F4}");
        }
        Console.WriteLine("\nFit_Simd 预测值（前 5 个和后 5 个）：");
        for (int i = 0; i < 5; i++)
        {
            var predicted = resultSIMD.Predict(xData[i]);
            Console.WriteLine($"x: {xData[i]:F1}, y实际: {yData[i]:F1}, y预测: {predicted:F4}");
        }
        for (int i = dataSize - 5; i < dataSize; i++)
        {
            var predicted = resultSIMD.Predict(xData[i]);
            Console.WriteLine($"x: {xData[i]:F1}, y实际: {yData[i]:F1}, y预测: {predicted:F4}");
        }
    }
}
