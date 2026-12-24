using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Windowing;

/// <summary>
/// Double-precision window coefficients. Generation uses <see cref="Vector{T}"/> when the length is long enough.
/// </summary>
public static class WindowBuilder64
{
    /// <summary>Generates window coefficients of the given type and length.</summary>
    public static double[] OfType(WindowType type, int length, params object[] parameters)
    {
        return type switch
        {
            WindowType.Triangular => Triangular(length),
            WindowType.Hamming => Hamming(length),
            WindowType.HammingPeriodic => HammingPeriodic(length),
            WindowType.Blackman => Blackman(length),
            WindowType.BlackmanPeriodic => BlackmanPeriodic(length),
            WindowType.Hann => Hann(length),
            WindowType.HannPeriodic => HannPeriodic(length),
            WindowType.Gaussian => Gaussian(length),
            WindowType.Kaiser => parameters.Length > 0 ? Kaiser(length, (double)parameters[0]) : Kaiser(length),
            WindowType.Kbd => parameters.Length > 0 ? Kbd(length, (double)parameters[0]) : Kbd(length),
            WindowType.BartlettHann => BartlettHann(length),
            WindowType.Lanczos => Lanczos(length),
            WindowType.PowerOfSine => parameters.Length > 0 ? PowerOfSine(length, (double)parameters[0]) : PowerOfSine(length),
            WindowType.Flattop => Flattop(length),
            WindowType.Liftering => parameters.Length > 0 ? Liftering(length, (int)parameters[0]) : Liftering(length),
            WindowType.BlackmanHarris => Blackman_Harris(length),
            WindowType.Tukey => Tukey(length, parameters.Length > 0 ? Convert.ToDouble(parameters[0]) : 0.5),
            WindowType.Nuttall => Nuttall(length),
            _ => Rectangular(length)
        };
    }

    /// <summary>Converts a double window to <typeparamref name="T"/>.</summary>
    public static T[] OfType<T>(WindowType type, int length, params object[] parameters)
        where T : struct, IFloatingPointIeee754<T>
    {
        double[] source = OfType(type, length, parameters);
        var result = new T[source.Length];
        for (int i = 0; i < source.Length; i++)
            result[i] = T.CreateTruncating(source[i]);
        return result;
    }

    public static double[] Rectangular(int length)
    {
        var window = new double[length];
        Array.Fill(window, 1.0);
        return window;
    }

    public static double[] Triangular(int length)
    {
        var window = new double[length];
        double n = length - 1;
        for (int i = 0; i < length; i++)
            window[i] = 1.0 - 2.0 * Math.Abs(i - n / 2.0) / length;
        return window;
    }

    public static double[] Hamming(int length)
    {
        if (length == 1) return [1.0];
        return CosineWindow(length, length - 1, 0.54, -0.46, 0, 0, 0);
    }

    public static double[] HammingPeriodic(int length)
        => CosineWindow(length, length, 0.54, -0.46, 0, 0, 0);

    public static double[] Blackman(int length)
    {
        if (length == 1) return [1.0];
        return CosineWindow(length, length - 1, 0.42, -0.5, 0.08, 0, 0);
    }

    public static double[] BlackmanPeriodic(int length)
        => CosineWindow(length, length, 0.42, -0.5, 0.08, 0, 0);

    public static double[] Hann(int length)
    {
        if (length == 1) return [1.0];
        return CosineWindow(length, length - 1, 0.5, -0.5, 0, 0, 0);
    }

    public static double[] HannPeriodic(int length)
        => CosineWindow(length, length, 0.5, -0.5, 0, 0, 0);

    public static double[] Gaussian(int length)
    {
        if (length == 1) return [1.0];
        var window = new double[length];
        double n = (length - 1) / 2.0;
        for (int i = 0; i < length; i++)
        {
            double x = (i - n) / (0.4 * n);
            window[i] = Math.Exp(-0.5 * x * x);
        }
        return window;
    }

    public static double[] Kaiser(int length, double alpha = 12.0)
    {
        if (length == 1) return [1.0];
        var window = new double[length];
        double n = 2.0 / (length - 1);
        double denom = VMath.I0(alpha);
        for (int i = 0; i < length; i++)
        {
            double x = i * n - 1.0;
            window[i] = VMath.I0(alpha * Math.Sqrt(1.0 - x * x)) / denom;
        }
        return window;
    }

    public static double[] Kbd(int length, double alpha = 4.0)
    {
        var kbd = new double[length];
        double n = 4.0 / length;
        double sum = 0.0;
        for (int i = 0; i <= length / 2; i++)
        {
            sum += VMath.I0(Math.PI * alpha * Math.Sqrt(1.0 - (i * n - 1.0) * (i * n - 1.0)));
            kbd[i] = sum;
        }

        for (int i = 0; i < length / 2; i++)
        {
            kbd[i] = Math.Sqrt(kbd[i] / sum);
            kbd[length - 1 - i] = kbd[i];
        }

        return kbd;
    }

    public static double[] BartlettHann(int length)
    {
        if (length == 1) return [1.0];
        var window = new double[length];
        double n = 1.0 / (length - 1);
        for (int i = 0; i < length; i++)
            window[i] = 0.62 - 0.48 * Math.Abs(i * n - 0.5) - 0.38 * Math.Cos(2.0 * Math.PI * i * n);
        return window;
    }

    public static double[] Lanczos(int length)
    {
        if (length == 1) return [1.0];
        var window = new double[length];
        double n = 2.0 / (length - 1);
        for (int i = 0; i < length; i++)
            window[i] = VMath.Sinc(i * n - 1.0);
        return window;
    }

    public static double[] PowerOfSine(int length, double alpha = 1.5)
    {
        var window = new double[length];
        double n = Math.PI / length;
        for (int i = 0; i < length; i++)
            window[i] = Math.Pow(Math.Sin(i * n), alpha);
        return window;
    }

    public static double[] Flattop(int length)
    {
        if (length == 1) return [1.0];
        return CosineWindow(length, length - 1, 0.216, -0.417, 0.278, -0.084, 0.007);
    }

    public static double[] Liftering(int length, int l = 22)
    {
        if (l <= 0)
            return Rectangular(length);
        var window = new double[length];
        for (int i = 0; i < length; i++)
            window[i] = 1.0 + l * Math.Sin(Math.PI * i / l) / 2.0;
        return window;
    }

    public static double[] Blackman_Harris(int length)
    {
        var window = new double[length];
        double factor = 2.0 * Math.PI / length;
        for (int i = 0; i < length; i++)
        {
            double arg = factor * i;
            window[i] = 0.35875 - 0.48829 * Math.Cos(arg) + 0.14128 * Math.Cos(2.0 * arg) - 0.01168 * Math.Cos(3.0 * arg);
        }
        return window;
    }

    public static double[] Tukey(int length, double alpha = 0.5)
    {
        var window = new double[length];
        if (length == 1)
        {
            window[0] = 1.0;
            return window;
        }

        alpha = Math.Clamp(alpha, 0.0, 1.0);
        if (alpha == 0.0)
            return Rectangular(length);
        int edge = (int)Math.Floor(alpha * (length - 1) / 2.0);
        for (int i = 0; i < length; i++)
        {
            if (i < edge)
                window[i] = 0.5 * (1.0 + Math.Cos(Math.PI * (2.0 * i / (alpha * (length - 1)) - 1.0)));
            else if (i > length - 1 - edge)
                window[i] = 0.5 * (1.0 + Math.Cos(Math.PI * (2.0 * i / (alpha * (length - 1)) - 2.0 / alpha + 1.0)));
            else
                window[i] = 1.0;
        }
        return window;
    }

    public static double[] Nuttall(int length)
    {
        if (length == 1) return [1.0];
        return CosineWindow(length, length - 1, 0.355768, -0.487396, 0.144232, -0.012604, 0);
    }

    static double[] CosineWindow(int length, int denom, double a0, double a1, double a2, double a3, double a4)
    {
        var window = new double[length];
        double step = 2.0 * Math.PI / denom;
        int width = Vector<double>.Count;
        int i = 0;
        if (Vector.IsHardwareAccelerated && length >= width)
        {
            var index = new double[width];
            for (; i + width <= length; i += width)
            {
                for (int k = 0; k < width; k++)
                    index[k] = (i + k) * step;
                var arg = new Vector<double>(index);
                var value = new Vector<double>(a0)
                    + new Vector<double>(a1) * Cos(arg)
                    + new Vector<double>(a2) * Cos(arg * 2.0)
                    + new Vector<double>(a3) * Cos(arg * 3.0)
                    + new Vector<double>(a4) * Cos(arg * 4.0);
                value.CopyTo(window, i);
            }
        }

        for (; i < length; i++)
        {
            double arg = i * step;
            window[i] = a0 + a1 * Math.Cos(arg) + a2 * Math.Cos(2.0 * arg) + a3 * Math.Cos(3.0 * arg) + a4 * Math.Cos(4.0 * arg);
        }

        return window;
    }

    static Vector<double> Cos(Vector<double> values)
    {
        var result = new double[Vector<double>.Count];
        for (int i = 0; i < Vector<double>.Count; i++)
            result[i] = Math.Cos(values[i]);
        return new Vector<double>(result);
    }
}
