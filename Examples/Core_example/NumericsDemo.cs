using Vorcyc.Mathematics.Numerics;

namespace Core_example;

/// <summary>
/// (3+4i)(1+2i) = −5+10i，模是 5。
/// 凸包用四个矩形角加一个内部点，内部点不应出现在包上，面积是 2。
/// </summary>
internal static class NumericsDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 复数与几何 ---");

        var left = new Complex<double>(3, 4);
        var right = new Complex<double>(1, 2);
        Complex<double> product = left * right;
        double magnitude = Complex<double>.Abs(left);
        Console.WriteLine($"(3+4i)(1+2i) = {product.Real:F1}{product.Imaginary:+0.0;-0.0}i  (期望 -5+10i)");
        Console.WriteLine($"|3+4i| = {magnitude:F6}  (期望 5)");

        double[] x = [0, 2, 2, 0, 1];
        double[] y = [0, 0, 1, 1, 0.5];
        int[] hull = Geometry.ConvexHull(x, y);
        var hullX = new double[hull.Length];
        var hullY = new double[hull.Length];
        for (int i = 0; i < hull.Length; i++)
        {
            hullX[i] = x[hull[i]];
            hullY[i] = y[hull[i]];
        }

        double area = Geometry.PolygonArea(hullX, hullY);
        Console.WriteLine($"五点（含矩形内部点）凸包顶点数: {hull.Length}  (期望 4)");
        Console.WriteLine($"凸包面积: {area:F4}  (已知矩形面积 2)");
        return 0;
    }
}
