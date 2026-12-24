using Vorcyc.Mathematics;

namespace Core_example;

/// <summary>
/// Constants&lt;double&gt; 与 ConstantsFp32 对照 Math / MathF。
/// Sinc 是归一化的 sin(πx)/(πx)，Sinc(0) 为 1。
/// </summary>
internal static class VMathDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 常数与 VMath ---");

        double pi = Constants<double>.Pi;
        double twoPi = Constants<double>.Two_Pi;
        double ln10 = Constants<double>.Ln10;
        Console.WriteLine($"Constants<double>.Pi     {pi:G17}  Math.PI          {Math.PI:G17}  |差| {Math.Abs(pi - Math.PI):E3}");
        Console.WriteLine($"Constants<double>.Two_Pi {twoPi:G17}  2*Math.PI        {2 * Math.PI:G17}  |差| {Math.Abs(twoPi - 2 * Math.PI):E3}");
        Console.WriteLine($"Constants<double>.Ln10   {ln10:G17}  Math.Log(10)     {Math.Log(10):G17}  |差| {Math.Abs(ln10 - Math.Log(10)):E3}");
        Console.WriteLine($"ConstantsFp32.Pi         {ConstantsFp32.Pi:G9}  MathF.PI         {MathF.PI:G9}");
        Console.WriteLine($"ConstantsFp32.Two_Pi     {ConstantsFp32.Two_Pi:G9}  2*MathF.PI       {2 * MathF.PI:G9}");
        Console.WriteLine($"ConstantsFp32.Ln10       {ConstantsFp32.Ln10:G9}  MathF.Log(10)    {MathF.Log(10f):G9}");

        double sinc0 = VMath.Sinc(0d);
        double sincHalf = VMath.Sinc(0.5d);
        double erfc0 = VMath.Erfc(0d);
        double degrees = VMath.RadiansToDegrees(Math.PI);
        double radians = VMath.DegreesToRadians(180d);
        Console.WriteLine($"Sinc(0) = {sinc0:F6}  (期望 1)");
        Console.WriteLine($"Sinc(0.5) = {sincHalf:F6}  (期望 {Math.Sin(Math.PI * 0.5) / (Math.PI * 0.5):F6})");
        Console.WriteLine($"Erfc(0) = {erfc0:F6}  (期望 1)");
        Console.WriteLine($"RadiansToDegrees(π) = {degrees:F6}  (期望 180)");
        Console.WriteLine($"DegreesToRadians(180) = {radians:F6}  (期望 π)");
        return 0;
    }
}
