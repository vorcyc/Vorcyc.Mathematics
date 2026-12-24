using System.Numerics;
using System.Runtime.InteropServices;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Shared helpers for generic analysis algorithms.</summary>
internal static class AnalysisSupport
{
    public static T Num<T>(double value)
        where T : INumberBase<T>
        => T.CreateTruncating(value);

    public static int ToInt<T>(T value)
        where T : IFloatingPointIeee754<T>
        => int.CreateSaturating(T.Round(value));

    /// <summary>FFT length strictly greater than the sample count, so circular wrap does not fold the tail onto the start.</summary>
    public static int HilbertFftSize(int sampleCount)
    {
        if (sampleCount < 16) return 16;
        int fft = sampleCount.NextPowerOf2;
        if (fft <= sampleCount)
            fft <<= 1;
        return Math.Max(16, fft);
    }

    public static void RequireFft<T>()
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (!FftBackend<T>.IsAvailable)
            throw FftBackend<T>.Missing();
    }

    public static void RealDirect<T>(T[] input, T[] re, T[] im, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        RequireFft<T>();
        if (typeof(T) == typeof(float) || typeof(T) == typeof(double))
        {
            new RealFft<T>(input.Length).Direct(input, re, im, context);
            return;
        }

        FftBackend<T>.InvokeRegistered(input, re, im, context);
    }

    public static void RealInverseNorm<T>(T[] re, T[] im, T[] output, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        RequireFft<T>();
        if (typeof(T) == typeof(float) || typeof(T) == typeof(double))
        {
            new RealFft<T>(output.Length).InverseNorm(re, im, output, context);
            return;
        }

        InverseRealDft(re, im, output, context);
    }

    public static void ApplyWindow<T>(Span<T> frame, WindowType window)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (window == WindowType.Rectangular)
            return;
        float[] coefficients = WindowBuilder.OfType(window, frame.Length);
        int n = Math.Min(frame.Length, coefficients.Length);
        if (typeof(T) == typeof(float))
        {
            var samples = MemoryMarshal.Cast<T, float>(frame)[..n];
            samples.ApplyWindow(coefficients);
            return;
        }

        if (typeof(T) == typeof(double))
        {
            var samples = MemoryMarshal.Cast<T, double>(frame)[..n];
            double[] weights = new double[n];
            for (int i = 0; i < n; i++)
                weights[i] = coefficients[i];
            ApplyDoubleWindow(samples, weights);
            return;
        }

        switch (ComputingContextExecution.ResolveKernelMode(null, n, simdAvailable: false))
        {
            case CpuExecutionMode.Parallel:
                ApplyWindow_Parallel(frame, coefficients, n);
                break;
            default:
                ApplyWindow_Normal(frame, coefficients, n);
                break;
        }
    }

    private static void ApplyDoubleWindow(Span<double> samples, double[] weights)
    {
        double[] data = samples.ToArray();
        data.ApplyWindow(weights);
        data.AsSpan().CopyTo(samples);
    }

    private static void ApplyWindow_Normal<T>(Span<T> frame, float[] coefficients, int n)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        for (int i = 0; i < n; i++)
            frame[i] *= T.CreateTruncating(coefficients[i]);
    }

    private static void ApplyWindow_Parallel<T>(Span<T> frame, float[] coefficients, int n)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var data = new T[n];
        frame[..n].CopyTo(data);
        int workers = ComputingContextExecution.ParallelWorkerCount(null);
        int chunk = (n + workers - 1) / workers;
        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= n)
                return;
            int end = Math.Min(start + chunk, n);
            for (int i = start; i < end; i++)
                data[i] *= T.CreateTruncating(coefficients[i]);
        });
        data.AsSpan().CopyTo(frame[..n]);
    }

    public static void AnalyticSignal<T>(ReadOnlySpan<T> padded, Span<T> real, Span<T> imag, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = padded.Length;
        RequireFft<T>();
        var fullRe = new T[n];
        var fullIm = new T[n];
        padded.CopyTo(fullRe);

        if (typeof(T) == typeof(float) || typeof(T) == typeof(double))
        {
            var fft = new Fft<T>(n);
            fft.Direct(fullRe, fullIm, context);
            T two = Num<T>(2);
            for (int i = 1; i < n / 2; i++)
            {
                fullRe[i] *= two;
                fullIm[i] *= two;
            }

            for (int i = n / 2 + 1; i < n; i++)
            {
                fullRe[i] = T.Zero;
                fullIm[i] = T.Zero;
            }

            fft.InverseNorm(fullRe, fullIm, context);
        }
        else
        {
            int bins = n / 2 + 1;
            var re = new T[bins];
            var im = new T[bins];
            var input = new T[n];
            padded.CopyTo(input);
            RealDirect(input, re, im, context);
            fullRe[0] = re[0];
            fullIm[0] = im[0];
            if ((n & 1) == 0)
            {
                fullRe[n / 2] = re[n / 2];
                fullIm[n / 2] = im[n / 2];
            }

            T two = Num<T>(2);
            int lastPositive = (n & 1) == 0 ? n / 2 : (n + 1) / 2;
            for (int k = 1; k < lastPositive && k < bins; k++)
            {
                fullRe[k] = re[k] * two;
                fullIm[k] = im[k] * two;
                fullRe[n - k] = T.Zero;
                fullIm[n - k] = T.Zero;
            }

            InverseComplex(fullRe, fullIm, context);
        }

        int take = Math.Min(n, Math.Min(real.Length, imag.Length));
        fullRe.AsSpan(0, take).CopyTo(real);
        fullIm.AsSpan(0, take).CopyTo(imag);
    }

    public static void AnalyticMagnitude<T>(ReadOnlySpan<T> padded, Span<T> magnitude, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = padded.Length;
        var re = new T[n];
        var im = new T[n];
        AnalyticSignal(padded, re, im, context);
        int take = Math.Min(n, magnitude.Length);
        for (int i = 0; i < take; i++)
            magnitude[i] = T.Sqrt(re[i] * re[i] + im[i] * im[i]);
    }

    public static T[] UnwrapPhase<T>(ReadOnlySpan<T> real, ReadOnlySpan<T> imag, int count)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var phi = new T[Math.Max(0, count)];
        if (count < 1)
            return phi;

        for (int i = 0; i < count; i++)
            phi[i] = T.Atan2(imag[i], real[i]);
        return VMath.Unwrap(phi);
    }

    public static void RealDft<T>(ReadOnlySpan<T> input, T[] re, T[] im, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = input.Length;
        int bins = n / 2 + 1;
        var source = input.ToArray();
        ComputingContextExecution.ForEach(context, 0, bins, k =>
        {
            T sr = T.Zero;
            T si = T.Zero;
            T angleStep = (T.Pi + T.Pi) * Num<T>(k) / Num<T>(n);
            for (int t = 0; t < n; t++)
            {
                T angle = angleStep * Num<T>(t);
                sr += source[t] * T.Cos(angle);
                si -= source[t] * T.Sin(angle);
            }

            re[k] = sr;
            im[k] = si;
        }, workPerItem: n);
    }

    public static void InverseRealDft<T>(T[] re, T[] im, T[] output, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = output.Length;
        int bins = n / 2 + 1;
        T inv = T.One / Num<T>(n);
        bool even = (n & 1) == 0;
        ComputingContextExecution.ForEach(context, 0, n, t =>
        {
            T sum = re[0];
            int last = even ? n / 2 : (n - 1) / 2;
            for (int k = 1; k < last; k++)
            {
                T angle = (T.Pi + T.Pi) * Num<T>(k) * Num<T>(t) / Num<T>(n);
                sum += Num<T>(2) * (re[k] * T.Cos(angle) - im[k] * T.Sin(angle));
            }

            if (even)
                sum += re[n / 2] * ((t & 1) == 0 ? T.One : -T.One);
            else if (last > 0)
            {
                T angle = (T.Pi + T.Pi) * Num<T>(last) * Num<T>(t) / Num<T>(n);
                sum += Num<T>(2) * (re[last] * T.Cos(angle) - im[last] * T.Sin(angle));
            }

            output[t] = sum * inv;
        }, workPerItem: n);
        _ = bins;
    }

    static void InverseComplex<T>(T[] re, T[] im, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = re.Length;
        T inv = T.One / Num<T>(n);
        var outRe = new T[n];
        var outIm = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, t =>
        {
            T sr = T.Zero;
            T si = T.Zero;
            for (int k = 0; k < n; k++)
            {
                T angle = (T.Pi + T.Pi) * Num<T>(k) * Num<T>(t) / Num<T>(n);
                T c = T.Cos(angle);
                T s = T.Sin(angle);
                sr += re[k] * c - im[k] * s;
                si += re[k] * s + im[k] * c;
            }

            outRe[t] = sr * inv;
            outIm[t] = si * inv;
        }, workPerItem: n);
        outRe.CopyTo(re, 0);
        outIm.CopyTo(im, 0);
    }
}
