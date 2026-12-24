using Vorcyc.Mathematics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Core_example;

/// <summary>
/// 32×32 乘法对照默认路径、显式并行和作用域。
/// 3×3 方程组的系数是对角占优的，精确解是 (1, 2, 3)，残差用来确认回代。
/// </summary>
internal static class MatrixDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 矩阵乘法 (MatrixFp32.Multiply + ComputingContext) ---");

        const int n = 32;
        var a = new MatrixFp32(n, n);
        var b = new MatrixFp32(n, n);
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                a[i, j] = (i + 1) * 0.01f + j * 0.1f;
                b[i, j] = (j + 1) * 0.02f - i * 0.05f;
            }
        }

        var baseline = a * b;
        var parallel = MatrixFp32.Multiply(a, b, ComputingContext.PreferParallel);

        float maxDiff = 0f;
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                maxDiff = MathF.Max(maxDiff, MathF.Abs(baseline[i, j] - parallel[i, j]));
            }
        }

        Console.WriteLine($"矩阵规模: {n}×{n}");
        Console.WriteLine($"operator* vs Parallel 最大差: {maxDiff:E3}");
        Console.WriteLine($"示例元素 [0,0]: {baseline[0, 0]:F4} / {parallel[0, 0]:F4}");

        using (ComputingScope.Enter(ComputingContext.PreferParallel))
        {
            var scoped = MatrixFp32.Multiply(a, b, context: null);
            Console.WriteLine($"ComputingScope Parallel [0,0]: {scoped[0, 0]:F4}");
        }

        Console.WriteLine();
        Console.WriteLine("--- 3×3 线性方程组 (GaussianEliminationSolve) ---");
        var coefficients = new Matrix<double>(new double[,]
        {
            { 2, 1, 1 },
            { 1, 3, 1 },
            { 1, 1, 2 },
        });
        double[] rightHandSide = [7, 10, 9];
        double[] solution = LinearEquationSolver.GaussianEliminationSolve(coefficients, rightHandSide);
        double[] residual = new double[3];
        for (int row = 0; row < 3; row++)
        {
            residual[row] = coefficients[row, 0] * solution[0]
                + coefficients[row, 1] * solution[1]
                + coefficients[row, 2] * solution[2]
                - rightHandSide[row];
        }

        double residualNorm = Math.Sqrt(residual[0] * residual[0] + residual[1] * residual[1] + residual[2] * residual[2]);
        Console.WriteLine($"解: ({solution[0]:F6}, {solution[1]:F6}, {solution[2]:F6})  (期望 1, 2, 3)");
        Console.WriteLine($"残差范数: {residualNorm:E3}");
        return 0;
    }
}
