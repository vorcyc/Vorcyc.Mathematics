namespace Vorcyc.Mathematics.SignalProcessing.Windowing;

using System.Runtime.InteropServices;
using Vorcyc.Mathematics;
using static System.MathF;
public static partial class WindowApplier
{

    #region Rectangular

    //tex:$$ w(n) = 1 $$

    /// <summary>
    /// Applies a rectangular window (no-op).
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Rectangular(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;
        // No-op
    }

    #endregion


    #region Triangular

    //tex:$$ w(n) = 1 - \left| \frac{n - (N-1)/2}{(N-1)/2} \right| $$


    /// <summary>
    /// Applies a triangular window.
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Triangular(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float half = (n - 1) * 0.5f;
        for (int i = 0; i < n; i++)
        {
            float w = 1f - Abs((i - half) / half);
            values[i] *= w;
        }
    }
    #endregion


    #region Hamming

    //tex:$$ w(n) = 0.54 - 0.46 \cos\left( \frac{2\pi n}{N-1} \right) $$

    /// <summary>
    /// Applies a symmetric Hamming window (denominator N-1).
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Hamming(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = ConstantsFp32.Two_Pi / (n - 1);
        for (int i = 0; i < n; i++)
        {
            float w = 0.54f - 0.46f * Cos(factor * i);
            values[i] *= w;
        }
    }

    /// <summary>
    /// Applies a periodic Hamming window (denominator N).
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Hamming_Periodic(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = ConstantsFp32.Two_Pi / n;
        for (int i = 0; i < n; i++)
        {
            float w = 0.54f - 0.46f * Cos(factor * i);
            values[i] *= w;
        }
    }
    #endregion


    #region Blackman

    //tex:$$ w(n) = 0.42 - 0.5 \cos\left( \frac{2\pi n}{N-1} \right) + 0.08 \cos\left( \frac{4\pi n}{N-1} \right) $$


    /// <summary>
    /// Applies a symmetric Blackman window (denominator N-1).
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param> 
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Blackman(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = ConstantsFp32.Two_Pi / (n - 1);
        for (int i = 0; i < n; i++)
        {
            float w =
                 0.42f -
                 (0.5f * Cos(factor * i)) +
                 (0.08f * Cos(2 * factor * i));

            values[i] *= w;
        }
    }

    /// <summary>
    /// Applies a periodic Blackman window (denominator N).
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param> 
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Blackman_Periodic(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = ConstantsFp32.Two_Pi / n;
        for (int i = 0; i < n; i++)
        {
            float w =
                 0.42f -
                 (0.5f * Cos(factor * i)) +
                 (0.08f * Cos(2 * factor * i));

            values[i] *= w;
        }
    }
    #endregion


    #region Hann


    //tex:$$ w(n) = 0.5 \left( 1 - \cos\left( \frac{2\pi n}{N-1} \right) \right) $$


    /// <summary>
    /// Applies a symmetric Hann window (denominator N-1).
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Hann(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = ConstantsFp32.Two_Pi / (n - 1);
        for (int i = 0; i < n; i++)
        {
            float w = 0.5f * (1f - Cos(factor * i));
            values[i] *= w;
        }
    }

    /// <summary>
    /// Applies a periodic Hann window (denominator N).
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Hann_Periodic(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = ConstantsFp32.Two_Pi / n;
        for (int i = 0; i < n; i++)
        {
            float w = 0.5f * (1f - Cos(factor * i));
            values[i] *= w;
        }
    }
    #endregion


    #region Gaussian


    //tex:$$ w(n) = \exp\left( -0.5 \left( \frac{n - (N-1)/2}{\sigma (N-1)/2} \right)^2 \right) $$

    /// <summary>
    /// Applies a Gaussian window with fixed σ = 0.4.
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Gaussian(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float half = (n - 1) * .5f;
        for (int i = 0; i < n; i++)
        {
            float w = Exp(-0.5f * Pow((i - half) / (0.4f * half), 2.0f));
            values[i] *= w;
        }
    }
    #endregion


    #region Kaiser


    //tex:$$ w(n) = \frac{I_0\left( \alpha \sqrt{1 - \left( \frac{2n}{N-1} - 1 \right)^2} \right)}{I_0(\alpha)} $$


    /// <summary>
    /// Applies a Kaiser window with shape parameter alpha.
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    /// <param name="alpha">Shape parameter α.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Kaiser(Span<ComplexFp32> values, float alpha = 12f)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = 2.0f / (n - 1);
        float denom = VMath.I0(alpha);
        for (int i = 0; i < n; i++)
        {
            float x = i * factor - 1f;
            float w = VMath.I0(alpha * Sqrt(1 - x * x)) / denom;
            values[i] *= w;
        }
    }
    #endregion


    #region Kbd


    //tex:$$ w(n) = \sqrt{\frac{\sum_{k=0}^{n} I_0\left( \pi \alpha \sqrt{1 - \left( \frac{2k}{N} - 1 \right)^2} \right)}{\sum_{k=0}^{N/2} I_0\left( \pi \alpha \sqrt{1 - \left( \frac{2k}{N} - 1 \right)^2} \right)}} $$


    /// <summary>
    /// Applies a KBD (Kaiser–Bessel derived) window with shape parameter alpha.
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    /// <param name="alpha">Shape parameter α.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Kbd(Span<ComplexFp32> values, float alpha = 4f)
    {
        int n = values.Length;
        if (n <= 1) return;

        var window = new float[n / 2 + 1];

        float factor = 4.0f / n;
        float sum = 0f;

        for (int i = 0; i <= n / 2; i++)
        {
            float x = i * factor - 1f;
            sum += VMath.I0(ConstantsFp32.Pi * alpha * Sqrt(1 - x * x));
            window[i] = sum;
        }

        for (int i = 0; i < n / 2; i++)
        {
            var v = Sqrt(window[i] / sum);
            values[i] *= v;

            var backwardIndex = n - 1 - i;
            values[backwardIndex] *= v;
        }
    }
    #endregion


    #region Bartlett_Hann


    //tex:$$ w(n) = 0.62 - 0.48 \left| \frac{n}{N-1} - 0.5 \right| - 0.38 \cos\left( \frac{2\pi n}{N-1} \right) $$

    /// <summary>
    /// Applies a Bartlett–Hann window.
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Bartlett_Hann(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = 1.0f / (n - 1);
        for (int i = 0; i < n; i++)
        {
            var w = 0.62f - 0.48f * Abs(i * factor - 0.5f) - 0.38f * Cos(ConstantsFp32.Two_Pi * i * factor);
            values[i] *= w;
        }
    }
    #endregion


    #region Lanczos


    //tex:$$ w(n) = \text{sinc}\left( \frac{2n}{N-1} - 1 \right) $$

    /// <summary>
    /// Applies a Lanczos window.
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Lanczos(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = 2.0f / (n - 1);
        for (int i = 0; i < n; i++)
        {
            var w = VMath.Sinc(i * factor - 1);
            values[i] *= w;
        }
    }
    #endregion


    #region PowerOfSine


    //tex:$$ w(n) = \sin^\alpha\left( \frac{\pi n}{N} \right) $$


    /// <summary>
    /// Applies a power-of-sine window with exponent alpha.
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    /// <param name="alpha">Exponent α.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void PowerOfSine(Span<ComplexFp32> values, float alpha = 1.5f)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = ConstantsFp32.Pi / n;
        for (int i = 0; i < n; i++)
        {
            var w = Pow(Sin(i * factor), alpha);
            values[i] *= w;
        }
    }
    #endregion


    #region Flattop


    //tex:$$ w(n) = 0.216 - 0.417 \cos\left( \frac{2\pi n}{N-1} \right) + 0.278 \cos\left( \frac{4\pi n}{N-1} \right) - 0.084 \cos\left( \frac{6\pi n}{N-1} \right) + 0.007 \cos\left( \frac{8\pi n}{N-1} \right) $$


    /// <summary>
    /// Applies a flat-top window (five-term approximation, symmetric).
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Flattop(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = ConstantsFp32.Two_Pi / (n - 1);

        for (int i = 0; i < n; i++)
        {
            var w = 0.216f - 0.417f * Cos(i * factor) + 0.278f * Cos(2 * i * factor) - 0.084f * Cos(3 * i * factor) + 0.007f * Cos(4 * i * factor);
            values[i] *= w;
        }
    }
    #endregion


    #region Liftering


    //tex:$$ w(n) = 1 + \frac{L}{2} \sin\left( \frac{\pi n}{L} \right) $$

    /// <summary>
    /// Applies a cepstral liftering window with parameter L.
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    /// <param name="l">Lifter parameter L (must be &gt; 0).</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Liftering(Span<ComplexFp32> values, int l = 22)
    {
        int n = values.Length;
        if (n <= 1) return;
        if (l <= 0) return;

        for (int i = 0; i < n; i++)
        {
            var w = 1 + l * Sin(ConstantsFp32.Pi * i / l) / 2;
            values[i] *= w;
        }
    }
    #endregion


    #region Blackman_Harris


    //tex:$$ w(n) = 0.35875 - 0.48829 \cos\left( \frac{2\pi n}{N} \right) + 0.14128 \cos\left( \frac{4\pi n}{N} \right) - 0.01168 \cos\left( \frac{6\pi n}{N} \right) $$


    /// <summary>
    /// Applies a 4-term Blackman–Harris window (denominator N).
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Blackman_Harris(Span<ComplexFp32> values)
    {
        int n = values.Length;
        if (n <= 1) return;

        float factor = ConstantsFp32.Two_Pi / n;
        for (int i = 0; i < n; i++)
        {
            float arg = factor * i;
            float w =
                0.35875f -
                0.48829f * Cos(arg) +
                0.14128f * Cos(2 * arg) -
                0.01168f * Cos(3 * arg);

            values[i] *= w;
        }
    }
    #endregion


    #region Apply

    /// <summary>
    /// Applies the specified window function to the input data in-place.
    /// </summary>
    /// <param name="values">Input data to be windowed in-place.</param>
    /// <param name="windowType">Window function type.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Apply(Span<ComplexFp32> values, WindowType windowType)
    {
        switch (ComputingContextExecution.ResolveKernelMode(null, values.Length, simdAvailable: true))
        {
            case CpuExecutionMode.Normal:
                Apply_Normal(values, windowType);
                break;
            case CpuExecutionMode.Parallel:
                Apply_Parallel(values, windowType);
                break;
            default:
                ApplyComplex32(MemoryMarshal.Cast<ComplexFp32, Vorcyc.Mathematics.Numerics.Complex<float>>(values), windowType);
                break;
        }
    }

    private static void Apply_Normal(Span<ComplexFp32> values, WindowType windowType)
    {
        switch (windowType)
        {
            case WindowType.Rectangular:
                Rectangular(values);
                break;
            case WindowType.Triangular:
                Triangular(values);
                break;
            case WindowType.Hamming:
                Hamming(values);
                break;
            case WindowType.HammingPeriodic:
                Hamming_Periodic(values);
                break;
            case WindowType.Blackman:
                Blackman(values);
                break;
            case WindowType.BlackmanPeriodic:
                Blackman_Periodic(values);
                break;
            case WindowType.Hann:
                Hann(values);
                break;
            case WindowType.HannPeriodic:
                Hann_Periodic(values);
                break;
            case WindowType.Gaussian:
                Gaussian(values);
                break;
            case WindowType.Kaiser:
                Kaiser(values);
                break;
            case WindowType.Kbd:
                Kbd(values);
                break;
            case WindowType.BartlettHann:
                Bartlett_Hann(values);
                break;
            case WindowType.Lanczos:
                Lanczos(values);
                break;
            case WindowType.PowerOfSine:
                PowerOfSine(values);
                break;
            case WindowType.Flattop:
                Flattop(values);
                break;
            case WindowType.Liftering:
                Liftering(values);
                break;
            case WindowType.BlackmanHarris:
                Blackman_Harris(values);
                break;
            case WindowType.Tukey:
            case WindowType.Nuttall:
            {
                var window = WindowBuilder.OfType(windowType, values.Length);
                for (int i = 0; i < values.Length; i++)
                    values[i] *= window[i];
                break;
            }
            default:
                break;
        }
    }

    /// <summary>
    /// Parallel segments. Complex windows have no SIMD kernel, so trigonometry stays scalar.
    /// </summary>
    private static void Apply_Parallel(Span<ComplexFp32> values, WindowType windowType)
    {
        int n = values.Length;
        if (n <= 1)
        {
            Apply_Normal(values, windowType);
            return;
        }

        var weights = new ComplexFp32[n];
        Array.Fill(weights, new ComplexFp32(1f, 0f));
        Apply_Normal(weights, windowType);

        var data = values.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(null);
        int chunk = (n + workers - 1) / workers;
        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= n)
                return;
            int end = Math.Min(start + chunk, n);
            for (int i = start; i < end; i++)
                data[i] *= weights[i];
        });
        data.AsSpan().CopyTo(values);
    }

    #endregion

}