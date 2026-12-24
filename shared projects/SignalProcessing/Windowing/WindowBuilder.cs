namespace Vorcyc.Mathematics.SignalProcessing.Windowing;
/// <summary>
/// Generates window coefficients of various types.
/// </summary>
public static class WindowBuilder
{
    /// <summary>
    /// Generates window coefficients of given <paramref name="type"/> and <paramref name="length"/>.
    /// </summary>
    /// <param name="type">Window type.</param>
    /// <param name="length">Window length.</param>
    /// <param name="parameters">Additional optional parameters.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] OfType(WindowType type, int length, params object[] parameters)
    {
        switch (type)
        {
            case WindowType.Triangular:
                return Triangular(length);

            case WindowType.Hamming:
                return Hamming(length);

            case WindowType.HammingPeriodic:
                return HammingPeriodic(length);

            case WindowType.Blackman:
                return Blackman(length);

            case WindowType.BlackmanPeriodic:
                return BlackmanPeriodic(length);

            case WindowType.Hann:
                return Hann(length);

            case WindowType.HannPeriodic:
                return HannPeriodic(length);

            case WindowType.Gaussian:
                return Gaussian(length);

            case WindowType.Kaiser:
                return parameters.Length > 0 ? Kaiser(length, (double)parameters[0]) : Kaiser(length);

            case WindowType.Kbd:
                return parameters.Length > 0 ? Kbd(length, (double)parameters[0]) : Kbd(length);

            case WindowType.BartlettHann:
                return BartlettHann(length);

            case WindowType.Lanczos:
                return Lanczos(length);

            case WindowType.PowerOfSine:
                return parameters.Length > 0 ? PowerOfSine(length, (double)parameters[0]) : PowerOfSine(length);

            case WindowType.Flattop:
                return Flattop(length);

            case WindowType.Liftering:
                return parameters.Length > 0 ? Liftering(length, (int)parameters[0]) : Liftering(length);

            case WindowType.BlackmanHarris:
                return Blackman_Harris(length);

            case WindowType.Tukey:
                return Operations.SignalGap.Tukey(length, parameters.Length > 0 ? Convert.ToDouble(parameters[0]) : 0.5);

            case WindowType.Nuttall:
                return Operations.SignalGap.Nuttall(length);

            default:
                return Rectangular(length);
        }
    }

    /// <summary>
    /// Generates rectangular window of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Rectangular(int length)
    {
        return Enumerable.Repeat(1.0f, length).ToArray();
    }

    /// <summary>
    /// Generates triangular window of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Triangular(int length)
    {
        var n = length - 1;
        return Enumerable.Range(0, length)
                         .Select(i => 1.0 - 2 * Math.Abs(i - n / 2.0) / length)
                         .ToFloats();
    }

    /// <summary>
    /// Generates Hamming window of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Hamming(int length)
    {
        if (length == 1) return [1f];
        var n = 2 * Math.PI / (length - 1);
        return Enumerable.Range(0, length)
                         .Select(i => 0.54 - 0.46 * Math.Cos(i * n))
                         .ToFloats();
    }

    /// <summary>Periodic Hamming (denominator N), SciPy / MATLAB style for spectral analysis.</summary>
    public static float[] HammingPeriodic(int length)
    {
        var n = 2 * Math.PI / length;
        return Enumerable.Range(0, length)
                         .Select(i => 0.54 - 0.46 * Math.Cos(i * n))
                         .ToFloats();
    }

    /// <summary>
    /// Generates Blackman window of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Blackman(int length)
    {
        if (length == 1) return [1f];
        var n = 2 * Math.PI / (length - 1);
        return Enumerable.Range(0, length)
                         .Select(i => 0.42 - 0.5 * Math.Cos(i * n) + 0.08 * Math.Cos(2 * i * n))
                         .ToFloats();
    }

    /// <summary>Periodic Blackman (denominator N).</summary>
    public static float[] BlackmanPeriodic(int length)
    {
        var n = 2 * Math.PI / length;
        return Enumerable.Range(0, length)
                         .Select(i => 0.42 - 0.5 * Math.Cos(i * n) + 0.08 * Math.Cos(2 * i * n))
                         .ToFloats();
    }

    /// <summary>
    /// Generates Hann window of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Hann(int length)
    {
        if (length == 1) return [1f];
        var n = 2 * Math.PI / (length - 1);
        return Enumerable.Range(0, length)
                         .Select(i => 0.5 * (1 - Math.Cos(i * n)))
                         .ToFloats();
    }

    /// <summary>Periodic Hann (denominator N), SciPy welch default style.</summary>
    public static float[] HannPeriodic(int length)
    {
        var n = 2 * Math.PI / length;
        return Enumerable.Range(0, length)
                         .Select(i => 0.5 * (1 - Math.Cos(i * n)))
                         .ToFloats();
    }

    /// <summary>
    /// Generates Gaussian window of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Gaussian(int length)
    {
        if (length == 1) return [1f];
        var n = (length - 1) / 2.0; // real-valued center; integer division made even-length windows asymmetric
        return Enumerable.Range(0, length)
                         .Select(i => Math.Exp(-0.5 * Math.Pow((i - n) / (0.4 * n), 2)))
                         .ToFloats();
    }

    /// <summary>
    /// Generates Kaiser window of given <paramref name="length"/> and <paramref name="alpha"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <param name="alpha">Alpha parameter.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Kaiser(int length, double alpha = 12.0)
    {
        if (length == 1) return [1f];
        var n = 2.0 / (length - 1);
        return Enumerable.Range(0, length)
                         .Select(i => VMath.I0(alpha * Math.Sqrt(1 - (i * n - 1) * (i * n - 1))) / VMath.I0(alpha))
                         .ToFloats();
    }

    /// <summary>
    /// Generates Kaiser-Bessel Derived window of given <paramref name="length"/> and <paramref name="alpha"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <param name="alpha">Alpha parameter.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Kbd(int length, double alpha = 4.0)
    {
        var kbd = new float[length];

        var n = 4.0 / length;
        var sum = 0.0;

        for (int i = 0; i <= length / 2; i++)
        {
            sum += VMath.I0(Math.PI * alpha * Math.Sqrt(1 - (i * n - 1) * (i * n - 1)));
            kbd[i] = (float)sum;
        }

        for (int i = 0; i < length / 2; i++)
        {
            kbd[i] = (float)Math.Sqrt(kbd[i] / sum);
            kbd[length - 1 - i] = kbd[i];
        }

        return kbd;
    }

    /// <summary>
    /// Generates Bartlett-Hann window of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] BartlettHann(int length)
    {
        if (length == 1) return [1f];
        var n = 1.0 / (length - 1);
        return Enumerable.Range(0, length)
                         .Select(i => 0.62 - 0.48 * Math.Abs(i * n - 0.5) - 0.38 * Math.Cos(2 * Math.PI * i * n))
                         .ToFloats();
    }

    /// <summary>
    /// Generates Lanczos window of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Lanczos(int length)
    {
        if (length == 1) return [1f];
        var n = 2.0 / (length - 1);
        return Enumerable.Range(0, length)
                         .Select(i => VMath.Sinc(i * n - 1))
                         .ToFloats();
    }

    /// <summary>
    /// Generates Sin-beta window of given <paramref name="length"/> and <paramref name="alpha"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <param name="alpha">Alpha parameter.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] PowerOfSine(int length, double alpha = 1.5)
    {
        var n = Math.PI / length;
        return Enumerable.Range(0, length)
                         .Select(i => Math.Pow(Math.Sin(i * n), alpha))
                         .ToFloats();
    }

    /// <summary>
    /// Generates Flat-top window of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Flattop(int length)
    {
        if (length == 1) return [1f];
        var n = 2 * Math.PI / (length - 1);
        return Enumerable.Range(0, length)
                         .Select(i => 0.216 - 0.417 * Math.Cos(i * n) + 0.278 * Math.Cos(2 * i * n) - 0.084 * Math.Cos(3 * i * n) + 0.007 * Math.Cos(4 * i * n))
                         .ToFloats();
    }

    /// <summary>
    /// Generates coefficients for cepstrum liftering.
    /// </summary>
    /// <param name="length">Length of the window.</param>
    /// <param name="l">Denominator in liftering formula.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Liftering(int length, int l = 22)
    {
        if (l <= 0)
        {
            return Rectangular(length);
        }

        return Enumerable.Range(0, length)
                         .Select(i => 1 + l * Math.Sin(Math.PI * i / l) / 2)
                         .ToFloats();
    }

    /// <summary>
    /// Generates Blackman-Harris window of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Window length.</param>
    /// <returns>Array of window coefficients.</returns>
    public static float[] Blackman_Harris(int length)
    {
        float factor = ConstantsFp32.Two_Pi / length;

        return Enumerable.Range(0, length)
                         .Select(i =>
                             0.35875 -
                             0.48829 * Math.Cos(factor * i) +
                             0.14128 * Math.Cos(2 * factor * i) -
                             0.01168 * Math.Cos(3 * factor * i))
                         .ToFloats();
    }
}
