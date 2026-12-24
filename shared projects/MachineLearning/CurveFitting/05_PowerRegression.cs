using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Vorcyc.Mathematics.MachineLearning.CurveFitting;

internal static class PowerRegression
{

    #region Normal

    /// <summary>
    /// 幂回归：拟合 y = a * x^b。
    /// </summary>
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitResult<T> Fit_Normal<T>(
        Span<T> xData, Span<T> yData, CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {

        int n = xData.Length;
        T tn = T.CreateChecked(n);

        T sumLnX = T.Zero;
        T sumLnY = T.Zero;
        T sumLnXLnY = T.Zero;
        T sumLnX2 = T.Zero;

        for (int i = 0; i < n; i++)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            if (xData[i] <= T.Zero || yData[i] <= T.Zero)
                throw new ArgumentException("xData and yData must be positive for logarithm transformation.");

            T lnX = T.Log(xData[i]);
            T lnY = T.Log(yData[i]);
            sumLnX += lnX;
            sumLnY += lnY;
            sumLnXLnY += lnX * lnY;
            sumLnX2 += lnX * lnX;
        }

        // 计算系数 a 和 b
        T b = (tn * sumLnXLnY - sumLnX * sumLnY) / (tn * sumLnX2 - sumLnX * sumLnX);
        T lnA = (sumLnY - b * sumLnX) / tn;
        T a = T.Exp(lnA);

        // 定义预测函数
        Func<T, T> predict = x => a * T.Pow(x, b);

        // 计算均方误差
        T mse = T.Zero;
        for (int i = 0; i < n; i++)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            T error = yData[i] - predict(xData[i]);
            mse += error * error;
        }
        mse /= tn;

        // 返回拟合结果
        return new FitResult<T>(predict, [a, b], mse);
    }


    #endregion


    #region SIMD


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
    /// 幂回归的并行路径：分段调用 SIMD 累加，再合并充分统计量。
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

    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitResultFp32 Fit_Simd_Single(
        Span<float> xData, Span<float> yData, CancellationToken cancellationToken = default)
    {
        int n = xData.Length;
        float tn = n;
        AccumulatePowerSingle(xData, yData, out float sumLnX, out float sumLnY, out float sumLnXLnY, out float sumLnX2, cancellationToken);

        // 计算系数 a 和 b
        var b = (tn * sumLnXLnY - sumLnX * sumLnY) / (tn * sumLnX2 - sumLnX * sumLnX);
        var lnA = (sumLnY - b * sumLnX) / tn;
        var a = MathF.Exp(lnA);

        // 定义预测函数
        Func<float, float> predict = x => a * MathF.Pow(x, b);

        float mse = CurveFittingExecution.SumSquaredErrorSimd(xData, yData, predict, cancellationToken) / tn;

        // 返回拟合结果
        return new FitResultFp32(predict, new float[] { a, b }, mse);
    }


    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitResultFp64 Fit_Simd_Double(
        Span<double> xData, Span<double> yData, CancellationToken cancellationToken = default)
    {
        int n = xData.Length;
        double tn = n;
        AccumulatePowerDouble(xData, yData, out double sumLnX, out double sumLnY, out double sumLnXLnY, out double sumLnX2, cancellationToken);

        // 计算系数 a 和 b
        var b = (tn * sumLnXLnY - sumLnX * sumLnY) / (tn * sumLnX2 - sumLnX * sumLnX);
        var lnA = (sumLnY - b * sumLnX) / tn;
        var a = Math.Exp(lnA);

        // 定义预测函数
        Func<double, double> predict = x => a * Math.Pow(x, b);

        double mse = CurveFittingExecution.SumSquaredErrorSimd(xData, yData, predict, cancellationToken) / tn;

        // 返回拟合结果
        return new FitResultFp64(predict, new double[] { a, b }, mse);
    }

    private static FitResultFp32 Fit_Parallel_Single(
        float[] xData, float[] yData, ComputingContext? context, CancellationToken cancellationToken)
    {
        int n = xData.Length;
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var sumLnX = new float[workers];
        var sumLnY = new float[workers];
        var sumLnXLnY = new float[workers];
        var sumLnX2 = new float[workers];
        CurveFittingExecution.ForSlices(n, context, (worker, start, end) =>
        {
            int len = end - start;
            AccumulatePowerSingle(
                xData.AsSpan(start, len), yData.AsSpan(start, len),
                out sumLnX[worker], out sumLnY[worker], out sumLnXLnY[worker], out sumLnX2[worker],
                cancellationToken);
        });
        float slx = 0f, sly = 0f, slxy = 0f, slx2 = 0f;
        for (int w = 0; w < workers; w++)
        {
            slx += sumLnX[w];
            sly += sumLnY[w];
            slxy += sumLnXLnY[w];
            slx2 += sumLnX2[w];
        }
        float tn = n;
        float b = (tn * slxy - slx * sly) / (tn * slx2 - slx * slx);
        float lnA = (sly - b * slx) / tn;
        float a = MathF.Exp(lnA);
        Func<float, float> predict = x => a * MathF.Pow(x, b);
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
        return new FitResultFp32(predict, new float[] { a, b }, sse / tn);
    }

    private static FitResultFp64 Fit_Parallel_Double(
        double[] xData, double[] yData, ComputingContext? context, CancellationToken cancellationToken)
    {
        int n = xData.Length;
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var sumLnX = new double[workers];
        var sumLnY = new double[workers];
        var sumLnXLnY = new double[workers];
        var sumLnX2 = new double[workers];
        CurveFittingExecution.ForSlices(n, context, (worker, start, end) =>
        {
            int len = end - start;
            AccumulatePowerDouble(
                xData.AsSpan(start, len), yData.AsSpan(start, len),
                out sumLnX[worker], out sumLnY[worker], out sumLnXLnY[worker], out sumLnX2[worker],
                cancellationToken);
        });
        double slx = 0, sly = 0, slxy = 0, slx2 = 0;
        for (int w = 0; w < workers; w++)
        {
            slx += sumLnX[w];
            sly += sumLnY[w];
            slxy += sumLnXLnY[w];
            slx2 += sumLnX2[w];
        }
        double tn = n;
        double b = (tn * slxy - slx * sly) / (tn * slx2 - slx * slx);
        double lnA = (sly - b * slx) / tn;
        double a = Math.Exp(lnA);
        Func<double, double> predict = x => a * Math.Pow(x, b);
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
        return new FitResultFp64(predict, new double[] { a, b }, sse / tn);
    }

    private static void AccumulatePowerSingle(
        ReadOnlySpan<float> xData, ReadOnlySpan<float> yData,
        out float sumLnX, out float sumLnY, out float sumLnXLnY, out float sumLnX2,
        CancellationToken cancellationToken)
    {
        int n = xData.Length;
        int vectorSize = Vector<float>.Count;
        sumLnX = 0f;
        sumLnY = 0f;
        sumLnXLnY = 0f;
        sumLnX2 = 0f;
        int i = 0;
        for (; i <= n - vectorSize; i += vectorSize)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            var xVec = new Vector<float>(xData.Slice(i, vectorSize));
            var yVec = new Vector<float>(yData.Slice(i, vectorSize));
            var lnXVec = Vector.Log(xVec);
            var lnYVec = Vector.Log(yVec);
            sumLnX += Vector.Sum(lnXVec);
            sumLnY += Vector.Sum(lnYVec);
            sumLnXLnY += Vector.Sum(lnXVec * lnYVec);
            sumLnX2 += Vector.Sum(lnXVec * lnXVec);
        }
        for (; i < n; i++)
        {
            if (xData[i] <= 0f || yData[i] <= 0f)
                throw new ArgumentException("xData and yData must be positive for logarithm transformation.");
            var lnX = MathF.Log(xData[i]);
            var lnY = MathF.Log(yData[i]);
            sumLnX += lnX;
            sumLnY += lnY;
            sumLnXLnY += lnX * lnY;
            sumLnX2 += lnX * lnX;
        }
    }

    private static void AccumulatePowerDouble(
        ReadOnlySpan<double> xData, ReadOnlySpan<double> yData,
        out double sumLnX, out double sumLnY, out double sumLnXLnY, out double sumLnX2,
        CancellationToken cancellationToken)
    {
        int n = xData.Length;
        int vectorSize = Vector<double>.Count;
        sumLnX = 0.0;
        sumLnY = 0.0;
        sumLnXLnY = 0.0;
        sumLnX2 = 0.0;
        int i = 0;
        for (; i <= n - vectorSize; i += vectorSize)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            var xVec = new Vector<double>(xData.Slice(i, vectorSize));
            var yVec = new Vector<double>(yData.Slice(i, vectorSize));
            var lnXVec = Vector.Log(xVec);
            var lnYVec = Vector.Log(yVec);
            sumLnX += Vector.Sum(lnXVec);
            sumLnY += Vector.Sum(lnYVec);
            sumLnXLnY += Vector.Sum(lnXVec * lnYVec);
            sumLnX2 += Vector.Sum(lnXVec * lnXVec);
        }
        for (; i < n; i++)
        {
            if (xData[i] <= 0.0 || yData[i] <= 0.0)
                throw new ArgumentException("xData and yData must be positive for logarithm transformation.");
            var lnX = Math.Log(xData[i]);
            var lnY = Math.Log(yData[i]);
            sumLnX += lnX;
            sumLnY += lnY;
            sumLnXLnY += lnX * lnY;
            sumLnX2 += lnX * lnX;
        }
    }

    #endregion

    internal static void TEST()
    {
        // 生成 1000 个测试数据点
        int dataSize = 1000;
        var xData = new double[dataSize];
        var yData = new double[dataSize];

        // 填充数据：y = 2 * x^3
        for (int i = 0; i < dataSize; i++)
        {
            xData[i] = (i * 0.1) + 1.0;         // x 从 1.0 到 100.9，步长 0.1
            yData[i] = 2.0 * Math.Pow(xData[i], 3.0); // y = 2 * x^3
        }

        // 调用 PowerRegression 方法，拟合幂函数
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

        // 填充数据：y = 2 * x^3
        for (int i = 0; i < dataSize; i++)
        {
            xData[i] = (i * 0.1) + 1.0;         // x 从 1.0 到 100.9，步长 0.1
            yData[i] = 2.0 * Math.Pow(xData[i], 3.0); // y = 2 * x^3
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
