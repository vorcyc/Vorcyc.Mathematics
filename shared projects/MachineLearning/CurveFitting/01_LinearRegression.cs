/*
 *  LINQ 的精度更高！之所以这样是因为 LINQ 都以 Double来执行，最后再强制转成如 float。
 *  所以如果你直接选择泛型，就意味着精度不保；如果想都确保精度，那么需要都统一使用 double 类型，然后再强制转换成目标类型。
 */
using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.MachineLearning.CurveFitting;

internal static class LinearRegession
{
    #region Normal
    /// <summary>
    /// 线性回归：拟合直线 y = ax + b。
    /// </summary>
    /// <typeparam name="T">浮点类型，支持 IEEE 754 运算，例如 double 或 float。</typeparam>
    /// <param name="xData">自变量数据。</param>
    /// <param name="yData">因变量数据。</param>
    /// <returns>拟合结果，包括预测函数和参数。</returns>
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitResult<T> Fit_Normal<T>(
        Span<T> xData, Span<T> yData, CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = xData.Length;
        T xMean = Mean_Normal(xData);
        T yMean = Mean_Normal(yData);
        T numerator = T.Zero, denominator = T.Zero;
        for (int i = 0; i < n; i++)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            T dx = xData[i] - xMean;
            numerator += dx * (yData[i] - yMean);
            denominator += dx * dx;
        }
        T a = numerator / denominator;
        T b = yMean - a * xMean;
        Func<T, T> predict = x => a * x + b;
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
    #endregion
    #region SIMD
    /*
     * 对于这个方法， 针对 float 和 double 的并无特殊 SIMD 优化的空间。
     * 所以直接使用泛型的即可
     * 
     */
    /// <summary>
    /// 线性回归：使用SIMD优化拟合直线 y = ax + b。
    /// </summary>
    /// <typeparam name="T">浮点类型，支持 IEEE 754 运算，例如 double 或 float。</typeparam>
    /// <param name="xData">自变量数据。</param>
    /// <param name="yData">因变量数据。</param>
    /// <returns>拟合结果，包括预测函数和参数。</returns>
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FitResult<T> Fit_Simd<T>(
        Span<T> xData, Span<T> yData, CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = xData.Length;
        if (n < 2) throw new ArgumentException("At least two data points are required.");
        T nT = T.CreateChecked(n);
        T xMean = VectorSpan.Sum_Simd(xData) / nT;
        T yMean = VectorSpan.Sum_Simd(yData) / nT;
        AccumulateCenteredProducts(xData, yData, xMean, yMean, out T numerator, out T denominator, cancellationToken);
        if (denominator == T.Zero)
            throw new InvalidOperationException("Cannot fit a line: all x values are identical.");
        T a = numerator / denominator;
        T b = yMean - a * xMean;
        T mse = AccumulateSquaredError(xData, yData, a, b, cancellationToken) / nT;
        Func<T, T> predict = x => a * x + b;
        return new FitResult<T>(predict, new[] { a, b }, mse);
    }

    /// <summary>
    /// 线性回归的并行路径：按点分段，每段调用 SIMD 累加，再合并充分统计量。
    /// 低于共享并行阈值时走 <see cref="Fit_Simd{T}"/>。
    /// </summary>
    internal static FitResult<T> Fit_Parallel<T>(
        Span<T> xData, Span<T> yData, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = xData.Length;
        if (!ComputingContextExecution.UseParallel(context, n, 0))
            return Fit_Simd(xData, yData, cancellationToken);
        if (n < 2) throw new ArgumentException("At least two data points are required.");

        T[] x = xData.ToArray();
        T[] y = yData.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        T[] xParts = new T[workers];
        T[] yParts = new T[workers];
        CurveFittingExecution.ForSlices(n, context, (worker, start, end) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            int len = end - start;
            xParts[worker] = VectorSpan.Sum_Simd(x.AsSpan(start, len));
            yParts[worker] = VectorSpan.Sum_Simd(y.AsSpan(start, len));
        });
        T xSum = T.Zero, ySum = T.Zero;
        for (int w = 0; w < workers; w++)
        {
            xSum += xParts[w];
            ySum += yParts[w];
        }
        T nT = T.CreateChecked(n);
        T xMean = xSum / nT;
        T yMean = ySum / nT;

        T[] numParts = new T[workers];
        T[] denParts = new T[workers];
        CurveFittingExecution.ForSlices(n, context, (worker, start, end) =>
        {
            int len = end - start;
            AccumulateCenteredProducts(
                x.AsSpan(start, len), y.AsSpan(start, len), xMean, yMean,
                out T num, out T den, cancellationToken);
            numParts[worker] = num;
            denParts[worker] = den;
        });
        T numerator = T.Zero, denominator = T.Zero;
        for (int w = 0; w < workers; w++)
        {
            numerator += numParts[w];
            denominator += denParts[w];
        }
        if (denominator == T.Zero)
            throw new InvalidOperationException("Cannot fit a line: all x values are identical.");
        T a = numerator / denominator;
        T b = yMean - a * xMean;

        T[] sseParts = new T[workers];
        CurveFittingExecution.ForSlices(n, context, (worker, start, end) =>
        {
            int len = end - start;
            sseParts[worker] = AccumulateSquaredError(x.AsSpan(start, len), y.AsSpan(start, len), a, b, cancellationToken);
        });
        T sse = T.Zero;
        for (int w = 0; w < workers; w++)
            sse += sseParts[w];
        Func<T, T> predict = x0 => a * x0 + b;
        return new FitResult<T>(predict, new[] { a, b }, sse / nT);
    }

    private static T Mean_Normal<T>(ReadOnlySpan<T> values)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 0; i < values.Length; i++)
            sum += values[i];
        return sum / T.CreateChecked(values.Length);
    }

    private static void AccumulateCenteredProducts<T>(
        ReadOnlySpan<T> xData, ReadOnlySpan<T> yData, T xMean, T yMean,
        out T numerator, out T denominator, CancellationToken cancellationToken)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = xData.Length;
        int vectorSize = Vector<T>.Count;
        numerator = T.Zero;
        denominator = T.Zero;
        var xMeanVec = new Vector<T>(xMean);
        var yMeanVec = new Vector<T>(yMean);
        int i = 0;
        for (; i <= n - vectorSize; i += vectorSize)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            var xVec = new Vector<T>(xData.Slice(i, vectorSize));
            var yVec = new Vector<T>(yData.Slice(i, vectorSize));
            var dxVec = xVec - xMeanVec;
            var dyVec = yVec - yMeanVec;
            numerator += Vector.Sum(Vector.Multiply(dxVec, dyVec));
            denominator += Vector.Sum(Vector.Multiply(dxVec, dxVec));
        }
        for (; i < n; i++)
        {
            T dx = xData[i] - xMean;
            T dy = yData[i] - yMean;
            numerator += dx * dy;
            denominator += dx * dx;
        }
    }

    private static T AccumulateSquaredError<T>(
        ReadOnlySpan<T> xData, ReadOnlySpan<T> yData, T a, T b, CancellationToken cancellationToken)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = xData.Length;
        int vectorSize = Vector<T>.Count;
        T mse = T.Zero;
        var aVec = new Vector<T>(a);
        var bVec = new Vector<T>(b);
        int i = 0;
        for (; i <= n - vectorSize; i += vectorSize)
        {
            CurveFittingExecution.ThrowIfCancelled(cancellationToken, i);
            var xVec = new Vector<T>(xData.Slice(i, vectorSize));
            var yVec = new Vector<T>(yData.Slice(i, vectorSize));
            var predVec = Vector.Multiply(aVec, xVec) + bVec;
            var errorVec = yVec - predVec;
            mse += Vector.Sum(Vector.Multiply(errorVec, errorVec));
        }
        Func<T, T> predict = x => a * x + b;
        for (; i < n; i++)
        {
            T error = yData[i] - predict(xData[i]);
            mse += error * error;
        }
        return mse;
    }

    ///// <summary>
    ///// 线性回归：拟合直线 y = ax + b，使用 SIMD 优化。
    ///// </summary>
    ///// <typeparam name="T">浮点类型，支持 IEEE 754 运算，例如 double 或 float。</typeparam>
    ///// <param name="xData">自变量数据。</param>
    ///// <param name="yData">因变量数据。</param>
    ///// <returns>拟合结果，包括预测函数和参数。</returns>
    //[method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    //internal static FitResult<T> Fit_Simd<T>(Span<T> xData, Span<T> yData)
    //    where T : unmanaged, IFloatingPointIeee754<T>
    //{
    //    if (typeof(T) == typeof(double))
    //    {
    //        return Fit_Simd_Double(MemoryMarshal.Cast<T, double>(xData), MemoryMarshal.Cast<T, double>(yData)).ToGeneric<T>();
    //    }
    //    else if (typeof(T) == typeof(float))
    //    {
    //        return Fit_Simd_Float(MemoryMarshal.Cast<T, float>(xData), MemoryMarshal.Cast<T, float>(yData)).ToGeneric<T>();
    //    }
    //    else
    //    {
    //        throw new NotSupportedException("Only double and float types are supported for SIMD operations.");
    //    }
    //}
    //private static FitResultFp64 Fit_Simd_Double(Span<double> xData, Span<double> yData)
    //{
    //    int n = xData.Length;
    //    if (n < 2) throw new ArgumentException("At least two data points are required.");
    //    // Step 1: 计算均值
    //    double xSum = 0.0, ySum = 0.0;
    //    int vectorSize = Vector<double>.Count;
    //    int i = 0;
    //    for (; i <= n - vectorSize; i += vectorSize)
    //    {
    //        var xVec = new Vector<double>(xData.Slice(i, vectorSize));
    //        var yVec = new Vector<double>(yData.Slice(i, vectorSize));
    //        xSum += Vector.Sum(xVec);
    //        ySum += Vector.Sum(yVec);
    //    }
    //    // 处理剩余元素
    //    for (; i < n; i++)
    //    {
    //        xSum += xData[i];
    //        ySum += yData[i];
    //    }
    //    double xMean = xSum / n;
    //    double yMean = ySum / n;
    //    // Step 2: 计算斜率 a 和截距 b
    //    double numerator = 0.0, denominator = 0.0;
    //    i = 0;
    //    // 创建均值的向量
    //    var xMeanVec = new Vector<double>(xMean);
    //    var yMeanVec = new Vector<double>(yMean);
    //    for (; i <= n - vectorSize; i += vectorSize)
    //    {
    //        var xVec = new Vector<double>(xData.Slice(i, vectorSize));
    //        var yVec = new Vector<double>(yData.Slice(i, vectorSize));
    //        var dxVec = xVec - xMeanVec; // x_i - xMean
    //        var dyVec = yVec - yMeanVec; // y_i - yMean
    //        numerator += Vector.Sum(Vector.Multiply(dxVec, dyVec));   // \(\sum (x_i - \bar{x})(y_i - \bar{y})\)
    //        denominator += Vector.Sum(Vector.Multiply(dxVec, dxVec)); // \(\sum (x_i - \bar{x})^2\)
    //    }
    //    // 处理剩余元素
    //    for (; i < n; i++)
    //    {
    //        double dx = xData[i] - xMean;
    //        double dy = yData[i] - yMean;
    //        numerator += dx * dy;
    //        denominator += dx * dx;
    //    }
    //    if (denominator == 0.0)
    //        throw new InvalidOperationException("Cannot fit a line: all x values are identical.");
    //    double a = numerator / denominator; // 斜率
    //    double b = yMean - a * xMean;       // 截距
    //    // Step 3: 预测函数
    //    Func<double, double> predict = x => a * x + b;
    //    // Step 4: 计算均方误差 (MSE)
    //    double mse = 0.0;
    //    i = 0;
    //    var aVec = new Vector<double>(a);
    //    var bVec = new Vector<double>(b);
    //    for (; i <= n - vectorSize; i += vectorSize)
    //    {
    //        var xVec = new Vector<double>(xData.Slice(i, vectorSize));
    //        var yVec = new Vector<double>(yData.Slice(i, vectorSize));
    //        var predVec = Vector.Multiply(aVec, xVec) + bVec; // ax + b
    //        var errorVec = yVec - predVec;
    //        mse += Vector.Sum(Vector.Multiply(errorVec, errorVec));
    //    }
    //    for (; i < n; i++)
    //    {
    //        double error = yData[i] - predict(xData[i]);
    //        mse += error * error;
    //    }
    //    mse /= n;
    //    return new FitResultFp64(predict, [a, b], mse);
    //}
    //private static FitResultFp32 Fit_Simd_Float(Span<float> xData, Span<float> yData)
    //{
    //    int n = xData.Length;
    //    if (n < 2) throw new ArgumentException("At least two data points are required.");
    //    // Step 1: 计算均值
    //    float xSum = 0.0f, ySum = 0.0f;
    //    int vectorSize = Vector<float>.Count;
    //    int i = 0;
    //    for (; i <= n - vectorSize; i += vectorSize)
    //    {
    //        var xVec = new Vector<float>(xData.Slice(i, vectorSize));
    //        var yVec = new Vector<float>(yData.Slice(i, vectorSize));
    //        xSum += Vector.Sum(xVec);
    //        ySum += Vector.Sum(yVec);
    //    }
    //    // 处理剩余元素
    //    for (; i < n; i++)
    //    {
    //        xSum += xData[i];
    //        ySum += yData[i];
    //    }
    //    float xMean = xSum / n;
    //    float yMean = ySum / n;
    //    // Step 2: 计算斜率 a 和截距 b
    //    float numerator = 0.0f, denominator = 0.0f;
    //    i = 0;
    //    // 创建均值的向量
    //    var xMeanVec = new Vector<float>(xMean);
    //    var yMeanVec = new Vector<float>(yMean);
    //    for (; i <= n - vectorSize; i += vectorSize)
    //    {
    //        var xVec = new Vector<float>(xData.Slice(i, vectorSize));
    //        var yVec = new Vector<float>(yData.Slice(i, vectorSize));
    //        var dxVec = xVec - xMeanVec; // x_i - xMean
    //        var dyVec = yVec - yMeanVec; // y_i - yMean
    //        numerator += Vector.Sum(Vector.Multiply(dxVec, dyVec));   // \(\sum (x_i - \bar{x})(y_i - \bar{y})\)
    //        denominator += Vector.Sum(Vector.Multiply(dxVec, dxVec)); // \(\sum (x_i - \bar{x})^2\)
    //    }
    //    // 处理剩余元素
    //    for (; i < n; i++)
    //    {
    //        float dx = xData[i] - xMean;
    //        float dy = yData[i] - yMean;
    //        numerator += dx * dy;
    //        denominator += dx * dx;
    //    }
    //    if (denominator == 0.0f)
    //        throw new InvalidOperationException("Cannot fit a line: all x values are identical.");
    //    float a = numerator / denominator; // 斜率
    //    float b = yMean - a * xMean;       // 截距
    //    // Step 3: 预测函数
    //    Func<float, float> predict = x => a * x + b;
    //    // Step 4: 计算均方误差 (MSE)
    //    float mse = 0.0f;
    //    i = 0;
    //    var aVec = new Vector<float>(a);
    //    var bVec = new Vector<float>(b);
    //    for (; i <= n - vectorSize; i += vectorSize)
    //    {
    //        var xVec = new Vector<float>(xData.Slice(i, vectorSize));
    //        var yVec = new Vector<float>(yData.Slice(i, vectorSize));
    //        var predVec = Vector.Multiply(aVec, xVec) + bVec; // ax + b
    //        var errorVec = yVec - predVec;
    //        mse += Vector.Sum(Vector.Multiply(errorVec, errorVec));
    //    }
    //    for (; i < n; i++)
    //    {
    //        float error = yData[i] - predict(xData[i]);
    //        mse += error * error;
    //    }
    //    mse /= n;
    //    return new FitResultFp32(predict, new[] { a, b }, mse);
    //}
    #endregion

    internal static void TEST_Half()
    {
        // 生成 20,000 个测试数据点
        int dataSize = 80;
        var xData = new Half[dataSize];
        var yData = new Half[dataSize];
        // 填充数据：y = 2 + 3x
        for (int i = 0; i < dataSize; i++)
        {
            xData[i] = (Half)(i * 0.1f);         // x 从 0 到 1999.9，步长 0.1
            yData[i] = (Half)2.0f + (Half)3.0f * xData[i]; // y = 2 + 3x
        }
        var result_normal = CurveFitter<Half>.Linear(xData, yData, ComputingContext.PreferSimd);
        Console.WriteLine($"y = {result_normal.Parameters[0]:F2}x + {result_normal.Parameters[1]:F2}, MSE = {result_normal.MeanSquaredError:F4}");
        Console.WriteLine($"Predict(6) = {result_normal.Predict((Half)6):F2}");
        var result_simd = CurveFitter<Half>.Linear(xData, yData, ComputingContext.PreferSimd);
        Console.WriteLine($"y = {result_simd.Parameters[0]:F2}x + {result_simd.Parameters[1]:F2}, MSE = {result_simd.MeanSquaredError:F4}");
        Console.WriteLine($"Predict(6) = {result_simd.Predict((Half)6):F2}");
        //var result_parallel = Fit<float>.Linear(xData, yData, ComputingContext.PreferParallel);
        //Console.WriteLine($"y = {result_parallel.Parameters[0]:F2}x + {result_parallel.Parameters[1]:F2}, MSE = {result_parallel.MeanSquaredError:F4}");
        //Console.WriteLine($"Predict(6) = {result_parallel.Predict(6):F2}");
    }
    internal static void TEST_Single()
    {
        // 生成 20,000 个测试数据点
        int dataSize = 2000000;
        var xData = new float[dataSize];
        var yData = new float[dataSize];
        // 填充数据：y = 2 + 3x
        for (int i = 0; i < dataSize; i++)
        {
            xData[i] = (i * 0.1f);         // x 从 0 到 1999.9，步长 0.1
            yData[i] = 2.0f + 3.0f * xData[i]; // y = 2 + 3x
        }
        //"我的标准".PrintLine(ConsoleColor.Red);
        //xData.AsSpan().Sum_Simple().PrintLine(ConsoleColor.Red);
        //"LINQ".PrintLine(ConsoleColor.Yellow);
        //xData.Sum().PrintLine(ConsoleColor.Yellow);
        //"我的泛型+SIMD".PrintLine(ConsoleColor.Cyan);
        //SpanHelper.Sum<float>(xData).PrintLine(ConsoleColor.Cyan);
        //"我的非泛型+SIMD".PrintLine(ConsoleColor.Green);
        //SpanHelper.Sum(xData).PrintLine(ConsoleColor.Green);

        // 使用 Fit_Normal 方法进行拟合
        var result_normal = LinearRegession.Fit_Normal<float>(xData, yData);
        Console.WriteLine("Fit_Normal:");
        Console.WriteLine($"y = {result_normal.Parameters[0]:F2}x + {result_normal.Parameters[1]:F2}, MSE = {result_normal.MeanSquaredError:F4}");
        Console.WriteLine($"Predict(6) = {result_normal.Predict(6):F2}");
        // 使用 Fit_Simd 方法进行拟合
        var result_simd = LinearRegession.Fit_Simd<float>(xData, yData);
        Console.WriteLine("Fit_Simd:");
        Console.WriteLine($"y = {result_simd.Parameters[0]:F2}x + {result_simd.Parameters[1]:F2}, MSE = {result_simd.MeanSquaredError:F4}");
        Console.WriteLine($"Predict(6) = {result_simd.Predict(6):F2}");
        // 使用 Fit_Single 方法进行拟合
        //var result_single = LinearRegession.Fit_Single(xData, yData);
        //Console.WriteLine("Fit_Single:");
        //Console.WriteLine($"y = {result_single.Parameters[0]:F2}x + {result_single.Parameters[1]:F2}, MSE = {result_single.MeanSquaredError:F4}");
        //Console.WriteLine($"Predict(6) = {result_single.Predict(6):F2}");
    }
    /*
     *  LINQ 的精度更高！之所以这样是因为 LINQ 都以 Double来执行，最后再强制转成如 float。
     *  所以如果你直接选择泛型，就意味着精度不保；如果想都确保精度，那么需要都统一使用 double 类型，然后再强制转换成目标类型。
     */
    internal static void TEST_Double()
    {
        // 生成 20,000 个测试数据点
        int dataSize = 2000000;
        var xData = new double[dataSize];
        var yData = new double[dataSize];
        // 填充数据：y = 2 + 3x
        for (int i = 0; i < dataSize; i++)
        {
            xData[i] = (i * 0.1f);         // x 从 0 到 1999.9，步长 0.1
            yData[i] = 2.0f + 3.0f * xData[i]; // y = 2 + 3x
        }
        //"我的标准".PrintLine(ConsoleColor.Red);
        //xData.AsSpan().Sum_Simple().PrintLine(ConsoleColor.Red);
        //"LINQ".PrintLine(ConsoleColor.Yellow);
        //xData.Sum().PrintLine(ConsoleColor.Yellow);
        //"我的泛型+SIMD".PrintLine(ConsoleColor.Cyan);
        //SpanHelper.Sum<double>(xData).PrintLine(ConsoleColor.Cyan);
        //"我的非泛型+SIMD".PrintLine(ConsoleColor.Green);
        //SpanHelper.Sum(xData).PrintLine(ConsoleColor.Green);
        // 使用 Fit_Normal 方法进行拟合
        var result_normal = LinearRegession.Fit_Normal<double>(xData, yData);
        Console.WriteLine("Fit_Normal:");
        Console.WriteLine($"y = {result_normal.Parameters[0]:F2}x + {result_normal.Parameters[1]:F2}, MSE = {result_normal.MeanSquaredError:F4}");
        Console.WriteLine($"Predict(6) = {result_normal.Predict(6):F2}");
        // 使用 Fit_Simd 方法进行拟合
        var result_simd = LinearRegession.Fit_Simd<double>(xData, yData);
        Console.WriteLine("Fit_Simd:");
        Console.WriteLine($"y = {result_simd.Parameters[0]:F2}x + {result_simd.Parameters[1]:F2}, MSE = {result_simd.MeanSquaredError:F4}");
        Console.WriteLine($"Predict(6) = {result_simd.Predict(6):F2}");
        //// 使用 Fit_Single 方法进行拟合
        //var result_single = LinearRegession.Fit_Single(xData, yData);
        //Console.WriteLine("Fit_Single:");
        //Console.WriteLine($"y = {result_single.Parameters[0]:F2}x + {result_single.Parameters[1]:F2}, MSE = {result_single.MeanSquaredError:F4}");
        //Console.WriteLine($"Predict(6) = {result_single.Predict(6):F2}");
    }
}
