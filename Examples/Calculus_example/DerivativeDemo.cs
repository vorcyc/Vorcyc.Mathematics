using Vorcyc.Mathematics.Calculus;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Calculus_example;

/// <summary>
/// sin 的一阶、二阶导数，标量场梯度，以及 (x²y, x+y) 在 (2, 3) 的雅可比。
/// 雅可比的解析值是 [[12, 4], [1, 1]]。
/// </summary>
internal static class DerivativeDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 数值微分 (Derivative) ---");

        SingleVariableFunction<double> f = x => Math.Sin(x);
        var deriv = new Derivative<double>(f, 1e-7);

        double x0 = Math.PI / 4;
        double d1 = deriv.Calculate(x0);
        double d2 = deriv.Calculate(x0, order: 2, method: Derivative<double>.Method.Central);

        Console.WriteLine($"f(x) = sin(x) 在 x = π/4");
        Console.WriteLine($"  f'(x)  ≈ {d1:F6}  (精确 {Math.Cos(x0):F6})");
        Console.WriteLine($"  f''(x) ≈ {d2:F6}  (精确 {-Math.Sin(x0):F6})");

        var grad = new Derivative<double>(vars => vars[0] * vars[0] + vars[1] * vars[1], 1e-6);
        var g = grad.Gradient([2.0, 3.0]);
        Console.WriteLine($"∇(x²+y²) 在 (2,3) = ({g[0]:F2}, {g[1]:F2})  (期望 4, 6)");

        VectorFieldFunction<double> field = (point, output) =>
        {
            output[0] = point[0] * point[0] * point[1];
            output[1] = point[0] + point[1];
        };
        var jacobian = new Jacobian<double>(field, outputDim: 2, defaultH: 1e-6);
        Span<double> point = [2, 3];
        Matrix<double> matrix = jacobian.Calculate(point);
        Console.WriteLine($"J(x²y, x+y) 在 (2,3):");
        Console.WriteLine($"  [{matrix[0, 0]:F3} {matrix[0, 1]:F3}]  (期望 12  4)");
        Console.WriteLine($"  [{matrix[1, 0]:F3} {matrix[1, 1]:F3}]  (期望  1  1)");
        return 0;
    }
}
