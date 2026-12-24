using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Statistics;

namespace Core_example;

/// <summary>
/// 同一段样本的求和走默认、SIMD 和并行。
/// 完全线性的一对相关系数是 1；带噪声的一对手算值是 0.9908。
/// </summary>
internal static class StatisticsDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 统计归约 (Span + ComputingContext) ---");

        Span<float> values = stackalloc float[256];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = MathF.Sin(i * 0.07f) + 0.5f;
        }

        float sumDefault = values.Sum();
        float sumSimd = values.Sum(ComputingContext.PreferSimd);
        float sumParallel = values.Sum(ComputingContext.PreferParallel);
        float avg = values.Average(ComputingContext.PreferSimd);
        float std = values.StandardDeviation(ComputingContext.PreferSimd);

        Console.WriteLine($"长度: {values.Length}");
        Console.WriteLine($"Sum: default={sumDefault:F4}, SIMD={sumSimd:F4}, Parallel={sumParallel:F4}");
        Console.WriteLine($"Average={avg:F4}, StdDev={std:F4}");

        float scopedSum;
        using (ComputingScope.Enter(ComputingContext.PreferSimd))
        {
            scopedSum = values.Sum();
        }

        Console.WriteLine($"PreferSimd 作用域内的 Sum: {scopedSum:F4}");

        double[] x = [1, 2, 3, 4];
        double[] y = [2, 4, 6, 8];
        double[] noisy = [1.1, 1.9, 3.2, 3.8];
        double exact = Correlation.PearsonCorrelation<double>(x, y);
        double loose = Correlation.PearsonCorrelation<double>(x, noisy);
        Console.WriteLine($"Pearson(1,2,3,4 | 2,4,6,8) = {exact:F4}  (期望 1)");
        Console.WriteLine($"Pearson(1,2,3,4 | 1.1,1.9,3.2,3.8) = {loose:F4}  (手算 0.9908)");
        return 0;
    }
}
