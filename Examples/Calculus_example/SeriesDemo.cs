using Vorcyc.Mathematics.Calculus;
using Vorcyc.Mathematics.Calculus.Series;

namespace Calculus_example;

/// <summary>
/// exp 的 6 阶泰勒展开。傅里叶用周期为 2 的 sin(πt)，t = 0.5 处精确值是 1，用来看截断误差。
/// </summary>
internal static class SeriesDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 级数展开 (Taylor / Fourier) ---");

        var taylor = new TaylorSeries<double>(x => Math.Exp(x), center: 0.0, defaultH: 1e-8);
        double x = 0.5;
        double taylorApprox = taylor.Calculate(x, order: 6);
        Console.WriteLine($"exp({x}), Taylor 阶 6: {taylorApprox:F8}  (精确 {Math.Exp(x):F8})");

        SingleVariableFunction<double> sine = t => Math.Sin(Math.PI * t);
        var sineSeries = new FourierSeries<double>(sine, period: 2.0, defaultH: 1e-6);
        double at = 0.5;
        double order1 = sineSeries.Calculate(at, order: 1, segments: 800);
        double order8 = sineSeries.Calculate(at, order: 8, segments: 800);
        double exact = sine(at);
        Console.WriteLine($"sin(πt), 周期 2, t=0.5, 精确 {exact:F6}");
        Console.WriteLine($"  Fourier 阶 1 误差: {Math.Abs(order1 - exact):E3}");
        Console.WriteLine($"  Fourier 阶 8 误差: {Math.Abs(order8 - exact):E3}");
        return 0;
    }
}
