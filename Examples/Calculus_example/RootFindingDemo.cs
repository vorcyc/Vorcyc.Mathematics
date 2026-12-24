using Vorcyc.Mathematics.Calculus;
using Vorcyc.Mathematics.Calculus.NumericalMethods;

namespace Calculus_example;

/// <summary>
/// 第一例是 √2。第二例用立方根：牛顿法从 1 出发的步长是 −3x，幅度每次放大。
/// Brent 放在 [−1, 1] 上，两端函数值的绝对值相等，能求出 0。
/// </summary>
internal static class RootFindingDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 求根 (NewtonRaphson / Brent) ---");

        SingleVariableFunction<double> f = x => x * x - 2.0;

        var newton = new NewtonRaphson<double>(f, 1e-7);
        double rootNewton = newton.Solve(1.0);

        var brent = new Brent<double>(f);
        double rootBrent = brent.Solve(0.0, 2.0);

        Console.WriteLine($"f(x) = x² - 2");
        Console.WriteLine($"  Newton-Raphson (初值 1.0): {rootNewton:F8}  (期望 √2)");
        Console.WriteLine($"  Brent [0, 2]:              {rootBrent:F8}");
        Console.WriteLine($"  f(√2) ≈ {f(rootBrent):E2}");

        SingleVariableFunction<double> cubeRoot = x => Math.CopySign(Math.Pow(Math.Abs(x), 1.0 / 3.0), x);
        var diverging = new NewtonRaphson<double>(cubeRoot, 1e-6);
        Console.WriteLine("f(x) = cbrt(x)，牛顿法从 1 出发步长会放大");
        try
        {
            double missed = diverging.Solve(1.0, maxIterations: 12);
            Console.WriteLine($"  Newton 未抛出，停在 {missed:F6}, f={cubeRoot(missed):E2}");
        }
        catch (InvalidOperationException ex)
        {
            Console.WriteLine($"  Newton: {ex.Message}");
        }

        var rescued = new Brent<double>(cubeRoot);
        double rescuedRoot = rescued.Solve(-1, 1);
        Console.WriteLine($"  Brent [-1, 1]: {rescuedRoot:F8}, f={cubeRoot(rescuedRoot):E2}  (期望 0)");
        return 0;
    }
}
