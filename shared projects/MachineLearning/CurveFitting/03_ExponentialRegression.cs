using System.Numerics;
using System.Runtime.CompilerServices;
namespace Vorcyc.Mathematics.MachineLearning.CurveFitting;
internal static class ExponentialRegression
{
    /// <summary>
    /// 指数回归：拟合 y = a * exp(b * x)。
    /// </summary>
    /// <param name="xData">自变量数据。</param>
    /// <param name="yData">因变量数据。</param>
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitResult<T> Fit_Normal<T>(
        Span<T> xData, Span<T> yData, CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = xData.Length;
        T[] logYData = new T[n];
        for (int i = 0; i < n; i++)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            if (yData[i] <= T.Zero)
                throw new ArgumentException("yData must be positive for logarithm transformation.");
            logYData[i] = T.Log(yData[i]);
        }
        var linearResult = PolynomialRegression.Fit_Normal(xData, logYData, 1, cancellationToken);
        T logA = linearResult.Parameters[0];
        T b = linearResult.Parameters[1];
        T a = T.Exp(logA);
        Func<T, T> predict = x => a * T.Exp(b * x);
        T mse = T.Zero;
        for (int i = 0; i < n; i++)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            T error = yData[i] - predict(xData[i]);
            mse += error * error;
        }
        mse /= T.CreateChecked(n);
        return new FitResult<T>(predict, [a, b], mse);
    }
    /// <summary>
    /// 指数回归：拟合 y = a * exp(b * x)，使用 SIMD 优化。
    /// </summary>
    /// <param name="xData">自变量数据。</param>
    /// <param name="yData">因变量数据。</param>
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitResult<T> Fit_Simd<T>(
        Span<T> xData, Span<T> yData, CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
        => FitExponential(xData, yData, parallel: false, context: null, cancellationToken);

    /// <summary>
    /// 指数回归的并行路径：分段 SIMD 取对数，再对 ln(y) 做并行一次多项式拟合。
    /// 低于共享并行阈值时走 <see cref="Fit_Simd{T}"/>。
    /// </summary>
    internal static FitResult<T> Fit_Parallel<T>(
        Span<T> xData, Span<T> yData, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (!ComputingContextExecution.UseParallel(context, xData.Length, 0))
            return Fit_Simd(xData, yData, cancellationToken);
        return FitExponential(xData, yData, parallel: true, context, cancellationToken);
    }

    private static FitResult<T> FitExponential<T>(
        Span<T> xData, Span<T> yData, bool parallel, ComputingContext? context,
        CancellationToken cancellationToken)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = xData.Length;
        if (n < 2)
            throw new ArgumentException("At least two data points are required.");
        if (xData.Length != yData.Length)
            throw new ArgumentException("xData and yData must have the same length.");
        T[] yArr = yData.ToArray();
        T[] xArr = xData.ToArray();
        T[] logYData = new T[n];
        if (parallel)
        {
            CurveFittingExecution.ForSlices(n, context, (_, start, end) =>
            {
                int len = end - start;
                WriteLogY(yArr.AsSpan(start, len), logYData.AsSpan(start, len), cancellationToken);
            });
        }
        else
        {
            WriteLogY(yArr, logYData, cancellationToken);
        }
        var linearResult = parallel
            ? PolynomialRegression.Fit_Parallel(xArr, logYData, 1, context, cancellationToken)
            : PolynomialRegression.Fit_Simd(xArr, logYData, 1, cancellationToken);
        T logA = linearResult.Parameters[0];
        T b = linearResult.Parameters[1];
        T a = T.Exp(logA);
        Func<T, T> predict = x => a * T.Exp(b * x);
        T sse;
        if (parallel)
        {
            int workers = ComputingContextExecution.ParallelWorkerCount(context);
            T[] sseParts = new T[workers];
            CurveFittingExecution.ForSlices(n, context, (worker, start, end) =>
            {
                int len = end - start;
                sseParts[worker] = CurveFittingExecution.SumSquaredErrorSimd(
                    xArr.AsSpan(start, len), yArr.AsSpan(start, len), predict, cancellationToken);
            });
            sse = T.Zero;
            for (int w = 0; w < workers; w++)
                sse += sseParts[w];
        }
        else
        {
            sse = CurveFittingExecution.SumSquaredErrorSimd(xArr, yArr, predict, cancellationToken);
        }
        return new FitResult<T>(predict, new T[] { a, b }, sse / T.CreateChecked(n));
    }

    private static void WriteLogY<T>(ReadOnlySpan<T> yData, Span<T> logY, CancellationToken cancellationToken)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = yData.Length;
        int vectorSize = Vector<T>.Count;
        int i = 0;
        for (; i <= n - vectorSize; i += vectorSize)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            var yVec = new Vector<T>(yData.Slice(i, vectorSize));
            for (int j = 0; j < vectorSize; j++)
            {
                if (yVec[j] <= T.Zero)
                    throw new ArgumentException("yData must be positive for logarithm transformation.");
                logY[i + j] = T.Log(yVec[j]);
            }
        }
        for (; i < n; i++)
        {
            if (yData[i] <= T.Zero)
                throw new ArgumentException("yData must be positive for logarithm transformation.");
            logY[i] = T.Log(yData[i]);
        }
    }
    internal static void TEST()
    {
        // 生成 1000 个测试数据点
        int dataSize = 1000;
        var xData = new float[dataSize];
        var yData = new float[dataSize];
        // 填充数据：y = 2 * exp(0.005 * x)
        for (int i = 0; i < dataSize; i++)
        {
            xData[i] = (i * 0.1f);         // x 从 0 到 99.9，步长 0.1
            yData[i] = (2.0f * MathF.Exp(0.005f * i * 0.1f)); // y = 2 * exp(0.005 * x)
        }
        // 调用 Exponential 方法，拟合指数函数
        var result = Fit_Simd<float>(xData, yData);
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
}
