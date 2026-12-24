using Vorcyc.Mathematics.Calculus;

namespace Calculus_example;

/// <summary>
/// 多项式用细梯形、Romberg 和 Gauss 对照 1/3。
/// 振荡项取 sin(6x)、梯形只留 4 段，是为了让 8 点 Gauss–Legendre 的误差明显更小；频率再高，这条低阶 Gauss 会比粗梯形更差。
/// </summary>
internal static class IntegrationDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 数值积分 (Integration) ---");

        var integrator = new Integration<double>(1e-8);
        SingleVariableFunction<double> f = x => x * x;

        double trap = integrator.Integrate(0, 1, 200, f);
        double romberg = integrator.Integrate(0, 1, 8, f, method: Integration<double>.Method.Romberg);
        double gauss = integrator.Integrate(0, 1, 8, f, method: Integration<double>.Method.GaussLegendre);

        Console.WriteLine($"∫₀¹ x² dx");
        Console.WriteLine($"  梯形法 (200 段): {trap:F8}  (精确 1/3)");
        Console.WriteLine($"  Romberg:         {romberg:F8}");
        Console.WriteLine($"  Gauss-Legendre:  {gauss:F8}");

        SingleVariableFunction<double> wave = x => Math.Sin(6 * x);
        double exactWave = (1 - Math.Cos(6)) / 6;
        double trapWave = integrator.Integrate(0, 1, 4, wave, method: Integration<double>.Method.Trapezoidal);
        double gaussWave = integrator.Integrate(0, 1, 8, wave, method: Integration<double>.Method.GaussLegendre);
        Console.WriteLine($"∫₀¹ sin(6x) dx = {exactWave:F8}");
        Console.WriteLine($"  梯形法 (4 段) 误差: {Math.Abs(trapWave - exactWave):E3}");
        Console.WriteLine($"  Gauss-Legendre (8) 误差: {Math.Abs(gaussWave - exactWave):E3}");
        return 0;
    }
}
