using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.MachineLearning.CurveFitting;

namespace ML_module_test;

/// <summary>
/// 曲线拟合的标量、SIMD、并行核在同一组数据上的预测应落在容差内。
/// </summary>
public static class CurveFitting_Dispatch_test
{
    static readonly int[] Light = [64, 4096, 65536];
    static readonly int[] Heavy = [64, 256, 512];

    public static void Go()
    {
        Console.WriteLine($"CurveFitting_Dispatch_test processors={Environment.ProcessorCount}");
        foreach (int n in Light)
        {
            Linear(n);
            Polynomial(n);
            Exponential(n);
            Logarithmic(n);
            Power(n);
        }

        foreach (int n in Heavy)
        {
            Sinusoidal(n);
            Lowess(n);
            MovingAverage(n);
            GaussianProcess(n);
        }

        Console.WriteLine("CurveFitting_Dispatch_test OK");
    }

    static void Linear(int n)
    {
        // x stays inside [0, 1]. Float least squares on 1..n at n=65536 loses the intercept.
        Unit(n, out float[] xf, out float[] yf, i => 2d * i + 1d);
        Unit(n, out double[] xd, out double[] yd, i => 2d * i + 1d);
        Compare($"linear float n={n}", xf, yf, (x, y) => CurveFitter<float>.Linear(x, y), 1e-3, 1e-4);
        Compare($"linear double n={n}", xd, yd, (x, y) => CurveFitter<double>.Linear(x, y), 1e-8, 1e-9);
    }

    static void Polynomial(int n)
    {
        Unit(n, out float[] xf, out float[] yf, i => 1d + 2d * i + 0.5d * i * i);
        Unit(n, out double[] xd, out double[] yd, i => 1d + 2d * i + 0.5d * i * i);
        Compare($"polynomial float n={n}", xf, yf, (x, y) => CurveFitter<float>.Polynomial(x, y, 2), 1e-3, 1e-3);
        Compare($"polynomial double n={n}", xd, yd, (x, y) => CurveFitter<double>.Polynomial(x, y, 2), 1e-6, 1e-8);
    }

    static void Exponential(int n)
    {
        Unit(n, out float[] xf, out float[] yf, i => Math.Exp(0.5d * i));
        Unit(n, out double[] xd, out double[] yd, i => Math.Exp(0.5d * i));
        Compare($"exponential float n={n}", xf, yf, (x, y) => CurveFitter<float>.Exponential(x, y), 1e-3, 1e-3);
        Compare($"exponential double n={n}", xd, yd, (x, y) => CurveFitter<double>.Exponential(x, y), 1e-6, 1e-8);
    }

    static void Logarithmic(int n)
    {
        Positive(n, out float[] xf, out float[] yf, x => Math.Log(x));
        Positive(n, out double[] xd, out double[] yd, x => Math.Log(x));
        Compare($"logarithmic float n={n}", xf, yf, (x, y) => CurveFitter<float>.Logarithmic(x, y), 1e-3, 1e-3);
        Compare($"logarithmic double n={n}", xd, yd, (x, y) => CurveFitter<double>.Logarithmic(x, y), 1e-6, 1e-8);
    }

    static void Power(int n)
    {
        Positive(n, out float[] xf, out float[] yf, x => Math.Sqrt(x));
        Positive(n, out double[] xd, out double[] yd, x => Math.Sqrt(x));
        Compare($"power float n={n}", xf, yf, (x, y) => CurveFitter<float>.Power(x, y), 1e-3, 1e-3);
        Compare($"power double n={n}", xd, yd, (x, y) => CurveFitter<double>.Power(x, y), 1e-6, 1e-8);
    }

    static void Sinusoidal(int n)
    {
        Wave(n, out float[] xf, out float[] yf);
        Wave(n, out double[] xd, out double[] yd);
        Compare($"sinusoidal float n={n}", xf, yf, (x, y) => CurveFitter<float>.Sinusoidal(x, y, maxIterations: 12), 1e-2, 1e-2);
        Compare($"sinusoidal double n={n}", xd, yd, (x, y) => CurveFitter<double>.Sinusoidal(x, y, maxIterations: 12), 1e-4, 1e-4);
    }

    static void Lowess(int n)
    {
        Wave(n, out float[] xf, out float[] yf);
        Wave(n, out double[] xd, out double[] yd);
        Compare($"lowess float n={n}", xf, yf, (x, y) => CurveFitter<float>.LocallyWeighted(x, y), 1e-2, 1e-2);
        Compare($"lowess double n={n}", xd, yd, (x, y) => CurveFitter<double>.LocallyWeighted(x, y), 1e-6, 1e-6);
    }

    static void MovingAverage(int n)
    {
        Positive(n, out float[] xf, out float[] yf, x => Math.Sin(x * 0.05));
        Positive(n, out double[] xd, out double[] yd, x => Math.Sin(x * 0.05));
        Compare($"moving average float n={n}", xf, yf, (x, y) => CurveFitter<float>.MovingAverage(x, y, 5), 1e-4, 1e-4);
        Compare($"moving average double n={n}", xd, yd, (x, y) => CurveFitter<double>.MovingAverage(x, y, 5), 1e-9, 1e-9);
    }

    static void GaussianProcess(int n)
    {
        Console.WriteLine($"gpr n={n}");
        Wave(n, out float[] xf, out float[] yf);
        Wave(n, out double[] xd, out double[] yd);
        Compare($"gpr float n={n}", xf, yf, (x, y) => CurveFitter<float>.GaussianProcess(x, y), 1e-2, 1e-2);
        Compare($"gpr double n={n}", xd, yd, (x, y) => CurveFitter<double>.GaussianProcess(x, y), 1e-6, 1e-6);
    }

    static void Compare<T>(string label, T[] x, T[] y, Func<T[], T[], FitResult<T>> fit, double absolute, double relative)
        where T : struct, IFloatingPointIeee754<T>
    {
        FitResult<T> scalar;
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            scalar = fit(x, y);
        Agree(label + " simd", x, y, scalar, fit, KernelForce.Kind.Simd, absolute, relative);
        Agree(label + " parallel", x, y, scalar, fit, KernelForce.Kind.Parallel, absolute, relative);
    }

    static void Agree<T>(
        string label, T[] x, T[] y, FitResult<T> scalar, Func<T[], T[], FitResult<T>> fit,
        KernelForce.Kind kind, double absolute, double relative)
        where T : struct, IFloatingPointIeee754<T>
    {
        FitResult<T> other;
        using (KernelForce.Enter(kind))
            other = fit(x, y);

        int n = x.Length;
        foreach (int index in new[] { 0, n / 4, n / 2, (3 * n) / 4, n - 1 })
        {
            double expected = double.CreateChecked(scalar.Predict(x[index]));
            double actual = double.CreateChecked(other.Predict(x[index]));
            if (double.IsNaN(expected) || double.IsNaN(actual) || double.IsInfinity(expected) || double.IsInfinity(actual))
                throw new Exception($"{label}: non-finite prediction at {index}");
            double tol = Math.Max(absolute, relative * Math.Max(1.0, Math.Abs(expected)));
            double delta = Math.Abs(actual - expected);
            if (delta > tol)
                throw new Exception($"{label}: {actual} vs {expected}, |Δ|={delta} (tol {tol}) at {index}");
        }
    }

    static void Unit<T>(int n, out T[] x, out T[] y, Func<double, double> value)
        where T : struct, IFloatingPointIeee754<T>
    {
        x = new T[n];
        y = new T[n];
        double scale = n == 1 ? 1d : n - 1d;
        for (int i = 0; i < n; i++)
        {
            double unit = i / scale;
            x[i] = T.CreateChecked(unit);
            y[i] = T.CreateChecked(value(unit));
        }
    }

    static void Positive<T>(int n, out T[] x, out T[] y, Func<double, double> value)
        where T : struct, IFloatingPointIeee754<T>
    {
        x = new T[n];
        y = new T[n];
        for (int i = 0; i < n; i++)
        {
            double sample = i + 1d;
            x[i] = T.CreateChecked(sample);
            y[i] = T.CreateChecked(value(sample));
        }
    }

    static void Wave<T>(int n, out T[] x, out T[] y)
        where T : struct, IFloatingPointIeee754<T>
    {
        x = new T[n];
        y = new T[n];
        for (int i = 0; i < n; i++)
        {
            double sample = i * (Math.PI * 2d) / 32d;
            x[i] = T.CreateChecked(sample);
            y[i] = T.CreateChecked(Math.Sin(sample));
        }
    }
}
