namespace Vorcyc.Mathematics.SignalProcessing.Windowing;

/* duan linli aka cyclone_dll
 * 19.11.5  , 25.1.8 基于Span<T> 重构
 * VORCYC CO,.LTD
 */

using System.Numerics;
using System.Runtime.InteropServices;
using Vorcyc.Mathematics;
/// <summary>
/// Provides methods to apply various window functions to data. All methods modify the input span in place.
/// </summary>
public static partial class WindowApplier
{

    #region Rectangular

    //tex:$$ w(n) = 1 $$

    /// <summary>
    /// Applies a rectangular window (no-op).
    /// </summary>
    /// <typeparam name="T">Numeric sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Rectangular<T>(Span<T> values) where T : INumber<T>
    {
        int n = values.Length;
        if (n <= 1) return;
        // no-op
    }

    #endregion

    #region Triangular

    //tex:$$ w(n) = 1 - \left| \frac{n - (N-1)/2}{(N-1)/2} \right| $$

    /// <summary>
    /// Applies a triangular window.
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Triangular<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Triangular_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Triangular_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T one = T.One;
        T half = T.CreateChecked(n - 1) / T.CreateChecked(2);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += one)
        {
            T w = one - T.Abs((index - half) / half);
            values[i] *= w;
        }
    }

    #endregion

    #region Hamming

    //tex:$$ w(n) = 0.54 - 0.46 \cos\left( \frac{2\pi n}{N-1} \right) $$

    /// <summary>
    /// Applies a symmetric Hamming window (denominator N-1).
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Hamming<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Hamming_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Hamming_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T c054 = T.CreateChecked(0.54);
        T c046 = T.CreateChecked(0.46);
        T factor = T.CreateChecked(Math.PI * 2) / T.CreateChecked(n - 1);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += T.One)
        {
            T w = c054 - c046 * T.Cos(factor * index);
            values[i] *= w;
        }
    }

    /// <summary>
    /// Applies a periodic Hamming window (denominator N).
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Hamming_Periodic<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Hamming_Periodic_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Hamming_Periodic_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T c054 = T.CreateChecked(0.54);
        T c046 = T.CreateChecked(0.46);
        T factor = T.CreateChecked(Math.PI * 2) / T.CreateChecked(n);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += T.One)
        {
            T w = c054 - c046 * T.Cos(factor * index);
            values[i] *= w;
        }
    }

    #endregion

    #region Blackman

    //tex:$$ w(n) = 0.42 - 0.5 \cos\left( \frac{2\pi n}{N-1} \right) + 0.08 \cos\left( \frac{4\pi n}{N-1} \right) $$

    /// <summary>
    /// Applies a symmetric Blackman window (denominator N-1).
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Blackman<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Blackman_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Blackman_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T c042 = T.CreateChecked(0.42);
        T c05 = T.CreateChecked(0.5);
        T c008 = T.CreateChecked(0.08);
        T two = T.CreateChecked(2);
        T factor = T.CreateChecked(Math.PI * 2) / T.CreateChecked(n - 1);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += T.One)
        {
            T w = c042 - c05 * T.Cos(factor * index) + c008 * T.Cos(two * factor * index);
            values[i] *= w;
        }
    }

    /// <summary>
    /// Applies a periodic Blackman window (denominator N).
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Blackman_Periodic<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Blackman_Periodic_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Blackman_Periodic_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T c042 = T.CreateChecked(0.42);
        T c05 = T.CreateChecked(0.5);
        T c008 = T.CreateChecked(0.08);
        T two = T.CreateChecked(2);
        T factor = T.CreateChecked(Math.PI * 2) / T.CreateChecked(n);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += T.One)
        {
            T w = c042 - c05 * T.Cos(factor * index) + c008 * T.Cos(two * factor * index);
            values[i] *= w;
        }
    }

    #endregion

    #region Hann

    //tex:$$ w(n) = 0.5 \left( 1 - \cos\left( \frac{2\pi n}{N-1} \right) \right) $$

    /// <summary>
    /// Applies a symmetric Hann window (denominator N-1).
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Hann<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Hann_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Hann_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T half = T.CreateChecked(0.5);
        T factor = T.CreateChecked(Math.PI * 2) / T.CreateChecked(n - 1);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += T.One)
        {
            T w = half * (T.One - T.Cos(factor * index));
            values[i] *= w;
        }
    }

    /// <summary>
    /// Applies a periodic Hann window (denominator N).
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Hann_Periodic<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Hann_Periodic_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Hann_Periodic_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T half = T.CreateChecked(0.5);
        T factor = T.CreateChecked(Math.PI * 2) / T.CreateChecked(n);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += T.One)
        {
            T w = half * (T.One - T.Cos(factor * index));
            values[i] *= w;
        }
    }

    #endregion

    #region Gaussian

    //tex:$$ w(n) = \exp\left( -0.5 \left( \frac{n - (N-1)/2}{\sigma (N-1)/2} \right)^2 \right) $$

    /// <summary>
    /// Applies a Gaussian window with fixed σ = 0.4.
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Gaussian<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Gaussian_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Gaussian_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T half = T.CreateChecked(n - 1) * T.CreateChecked(0.5);
        T sigma = T.CreateChecked(0.4) * half;
        T minusHalf = T.CreateChecked(-0.5);
        T two = T.CreateChecked(2);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += T.One)
        {
            T w = T.Exp(minusHalf * T.Pow((index - half) / sigma, two));
            values[i] *= w;
        }
    }

    #endregion

    #region Kaiser

    //tex:$$ w(n) = \frac{I_0\left( \alpha \sqrt{1 - \left( \frac{2n}{N-1} - 1 \right)^2} \right)}{I_0(\alpha)} $$

    /// <summary>
    /// Applies a Kaiser window with shape parameter alpha.
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    /// <param name="alpha">Shape parameter α.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Kaiser<T>(Span<T> values, T alpha = default) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Kaiser_SIMD(MemoryMarshal.Cast<T, float>(values), float.CreateTruncating(alpha));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Kaiser_SIMD(MemoryMarshal.Cast<T, double>(values), double.CreateTruncating(alpha));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T factor = T.CreateChecked(2) / T.CreateChecked(n - 1);
        T denom = VMath.I0(alpha);
        T one = T.One;
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += one)
        {
            T x = index * factor - one;
            T w = VMath.I0(alpha * T.Sqrt(one - x * x)) / denom;
            values[i] *= w;
        }
    }

    #endregion

    #region Kbd

    //tex:$$ w(n) = \sqrt{\frac{\sum_{k=0}^{n} I_0\left( \pi \alpha \sqrt{1 - \left( \frac{2k}{N} - 1 \right)^2} \right)}{\sum_{k=0}^{N/2} I_0\left( \pi \alpha \sqrt{1 - \left( \frac{2k}{N} - 1 \right)^2} \right)}} $$

    /// <summary>
    /// Applies a KBD (Kaiser–Bessel derived) window with shape parameter alpha.
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    /// <param name="alpha">Shape parameter α.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Kbd<T>(Span<T> values, T alpha = default) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Kbd_SIMD(MemoryMarshal.Cast<T, float>(values), float.CreateTruncating(alpha));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Kbd_SIMD(MemoryMarshal.Cast<T, double>(values), double.CreateTruncating(alpha));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        var window = new T[n / 2 + 1];

        T factor = T.CreateChecked(4) / T.CreateChecked(n);
        T pi = T.CreateChecked(ConstantsFp32.Pi);
        T one = T.One;
        T sum = T.Zero;
        T index = T.Zero;

        for (int i = 0; i <= n / 2; i++, index += one)
        {
            T x = index * factor - one;
            sum += VMath.I0(pi * alpha * T.Sqrt(one - x * x));
            window[i] = sum;
        }

        for (int i = 0; i < n / 2; i++)
        {
            var v = T.Sqrt(window[i] / sum);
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
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Bartlett_Hann<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Bartlett_Hann_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Bartlett_Hann_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T c062 = T.CreateChecked(0.62);
        T c048 = T.CreateChecked(0.48);
        T c038 = T.CreateChecked(0.38);
        T half = T.CreateChecked(0.5);
        T twoPi = T.CreateChecked(ConstantsFp32.Two_Pi);
        T factor = T.One / T.CreateChecked(n - 1);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += T.One)
        {
            var w = c062 - c048 * T.Abs(index * factor - half) - c038 * T.Cos(twoPi * index * factor);
            values[i] *= w;
        }
    }

    #endregion

    #region Lanczos

    //tex:$$ w(n) = \text{sinc}\left( \frac{2n}{N-1} - 1 \right) $$

    /// <summary>
    /// Applies a Lanczos window.
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Lanczos<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Lanczos_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Lanczos_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T factor = T.CreateChecked(2) / T.CreateChecked(n - 1);
        T one = T.One;
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += one)
        {
            var w = VMath.Sinc(index * factor - one);
            values[i] *= w;
        }
    }

    #endregion

    #region PowerOfSine

    //tex:$$ w(n) = \sin^\alpha\left( \frac{\pi n}{N} \right) $$

    /// <summary>
    /// Applies a power-of-sine window with exponent alpha.
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    /// <param name="alpha">Exponent α.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void PowerOfSine<T>(Span<T> values, T alpha = default) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            PowerOfSine_SIMD(MemoryMarshal.Cast<T, float>(values), float.CreateTruncating(alpha));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            PowerOfSine_SIMD(MemoryMarshal.Cast<T, double>(values), double.CreateTruncating(alpha));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T factor = T.CreateChecked(ConstantsFp32.Pi) / T.CreateChecked(n);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += T.One)
        {
            var w = T.Pow(T.Sin(index * factor), alpha);
            values[i] *= w;
        }
    }

    #endregion

    #region Flattop

    //tex:$$ w(n) = 0.216 - 0.417 \cos\left( \frac{2\pi n}{N-1} \right) + 0.278 \cos\left( \frac{4\pi n}{N-1} \right) - 0.084 \cos\left( \frac{6\pi n}{N-1} \right) + 0.007 \cos\left( \frac{8\pi n}{N-1} \right) $$

    /// <summary>
    /// Applies a flat-top window (five-term approximation, symmetric).
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Flattop<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Flattop_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Flattop_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T c0216 = T.CreateChecked(0.216);
        T c0417 = T.CreateChecked(0.417);
        T c0278 = T.CreateChecked(0.278);
        T c0084 = T.CreateChecked(0.084);
        T c0007 = T.CreateChecked(0.007);
        T two = T.CreateChecked(2);
        T three = T.CreateChecked(3);
        T four = T.CreateChecked(4);
        T factor = T.CreateChecked(ConstantsFp32.Two_Pi) / T.CreateChecked(n - 1);
        T index = T.Zero;

        for (int i = 0; i < n; i++, index += T.One)
        {
            var w = c0216 - c0417 * T.Cos(index * factor) + c0278 * T.Cos(two * index * factor) - c0084 * T.Cos(three * index * factor) + c0007 * T.Cos(four * index * factor);
            values[i] *= w;
        }
    }

    #endregion

    #region Liftering

    //tex:$$ w(n) = 1 + \frac{L}{2} \sin\left( \frac{\pi n}{L} \right) $$

    /// <summary>
    /// Applies a cepstral liftering window with parameter L.
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    /// <param name="l">Lifter parameter L (must be &gt; 0).</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Liftering<T>(Span<T> values, int l = 22) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Liftering_SIMD(MemoryMarshal.Cast<T, float>(values), l);
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Liftering_SIMD(MemoryMarshal.Cast<T, double>(values), l);
            return;
        }

        int n = values.Length;
        if (n <= 1) return;
        if (l <= 0) return;

        T one = T.One;
        T halfL = T.CreateChecked(l) / T.CreateChecked(2);
        T scale = T.CreateChecked(ConstantsFp32.Pi) / T.CreateChecked(l);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += one)
        {
            var w = one + halfL * T.Sin(scale * index);
            values[i] *= w;
        }
    }

    #endregion

    #region Blackman_Harris

    //tex:$$ w(n) = 0.35875 - 0.48829 \cos\left( \frac{2\pi n}{N} \right) + 0.14128 \cos\left( \frac{4\pi n}{N} \right) - 0.01168 \cos\left( \frac{6\pi n}{N} \right) $$

    /// <summary>
    /// Applies a 4-term Blackman–Harris window (denominator N).
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Blackman_Harris<T>(Span<T> values) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float))
        {
            Blackman_Harris_SIMD(MemoryMarshal.Cast<T, float>(values));
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Blackman_Harris_SIMD(MemoryMarshal.Cast<T, double>(values));
            return;
        }

        int n = values.Length;
        if (n <= 1) return;

        T c0 = T.CreateChecked(0.35875);
        T c1 = T.CreateChecked(0.48829);
        T c2 = T.CreateChecked(0.14128);
        T c3 = T.CreateChecked(0.01168);
        T two = T.CreateChecked(2);
        T three = T.CreateChecked(3);
        T factor = T.CreateChecked(ConstantsFp32.Two_Pi) / T.CreateChecked(n);
        T index = T.Zero;
        for (int i = 0; i < n; i++, index += T.One)
        {
            T arg = factor * index;
            T w = c0 - c1 * T.Cos(arg) + c2 * T.Cos(two * arg) - c3 * T.Cos(three * arg);
            values[i] *= w;
        }
    }

    #endregion

    #region Apply

    /// <summary>
    /// Applies the selected window function to the input span in place.
    /// </summary>
    /// <typeparam name="T">Floating-point sample type.</typeparam>
    /// <param name="values">Input data to be windowed in place.</param>
    /// <param name="windowType">Window function type.</param>
    /// <param name="alpha">Optional shape/exponent parameter (for Kaiser/PowerOfSine/KBD).</param>
    /// <param name="l">Optional lifter parameter L for cepstral liftering.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Apply<T>(Span<T> values, WindowType windowType, T alpha = default, int l = 22) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (typeof(T) == typeof(float) && EqualityComparer<T>.Default.Equals(alpha, default))
        {
            Apply(MemoryMarshal.Cast<T, float>(values), windowType);
            return;
        }

        if (typeof(T) == typeof(double) && EqualityComparer<T>.Default.Equals(alpha, default))
        {
            Apply(MemoryMarshal.Cast<T, double>(values), windowType);
            return;
        }

        switch (ComputingContextExecution.ResolveKernelMode(null, values.Length, simdAvailable: false))
        {
            case CpuExecutionMode.Parallel:
                Apply_Parallel(values, windowType, alpha, l);
                break;
            default:
                Apply_Normal(values, windowType, alpha, l);
                break;
        }
    }

    private static void Apply_Normal<T>(Span<T> values, WindowType windowType, T alpha, int l) where T : unmanaged, IFloatingPointIeee754<T>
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
                Kaiser(values, alpha);
                break;
            case WindowType.Kbd:
                Kbd(values, alpha);
                break;
            case WindowType.BartlettHann:
                Bartlett_Hann(values);
                break;
            case WindowType.Lanczos:
                Lanczos(values);
                break;
            case WindowType.PowerOfSine:
                PowerOfSine(values, alpha);
                break;
            case WindowType.Flattop:
                Flattop(values);
                break;
            case WindowType.Liftering:
                Liftering(values, l);
                break;
            case WindowType.BlackmanHarris:
                Blackman_Harris(values);
                break;
            case WindowType.Tukey:
            case WindowType.Nuttall:
            {
                if (typeof(T) == typeof(double))
                {
                    double[] window64 = WindowBuilder64.OfType(windowType, values.Length);
                    var dest = MemoryMarshal.Cast<T, double>(values);
                    for (int i = 0; i < dest.Length; i++)
                        dest[i] *= window64[i];
                }
                else if (typeof(T) == typeof(float))
                {
                    float[] window32 = WindowBuilder.OfType(windowType, values.Length);
                    var dest = MemoryMarshal.Cast<T, float>(values);
                    for (int i = 0; i < dest.Length; i++)
                        dest[i] *= window32[i];
                }
                else
                {
                    T[] window = WindowBuilder64.OfType<T>(windowType, values.Length);
                    for (int i = 0; i < values.Length; i++)
                        values[i] *= window[i];
                }

                break;
            }
            default:
                break;
        }
    }

    /// <summary>
    /// Parallel segments. Trigonometry stays scalar. No SIMD window exists for generic <typeparamref name="T"/>.
    /// </summary>
    private static void Apply_Parallel<T>(Span<T> values, WindowType windowType, T alpha, int l)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = values.Length;
        if (n <= 1)
        {
            Apply_Normal(values, windowType, alpha, l);
            return;
        }

        var weights = new T[n];
        Array.Fill(weights, T.One);
        Apply_Normal(weights, windowType, alpha, l);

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
