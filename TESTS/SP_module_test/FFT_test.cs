using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Framework.Utilities;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace SP_module_test;

/// <summary>
/// 0.10.12: context-aware FastFourierTransform (and TransformToFrequencyDomain)
/// must match the scalar Normal DFT and round-trip through Inverse.
/// </summary>
internal static class FFT_test
{
    public static void Go()
    {
        "=== FastFourierTransform SoA kernel (0.10.12) ===".PrintLine(ConsoleColor.Cyan);

        AgreeWithNormal(4096);   // below SIMD crossover → still Normal
        AgreeWithNormal(16384);  // SIMD / Parallel take FftButterflyFp32
        Roundtrip(16384, ComputingContext.PreferSimd);
        Roundtrip(16384, ComputingContext.PreferParallel);
        RoundtripInPlace(16384, ComputingContext.PreferSimd);
        DetectSine();
        GenericFacadeAgrees();
        OmittedDirectFollowsNormalScope();
        ArbitraryLengths();

        "FFT_test OK".PrintLine(ConsoleColor.Green);
    }

    static void AgreeWithNormal(int n)
    {
        var rng = new Random(n);
        var samples = new float[n];
        for (int i = 0; i < n; i++)
            samples[i] = (float)(rng.NextDouble() * 2 - 1);

        var expected = new ComplexFp32[n];
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
        {
            if (!FastFourierTransform.Forward(samples, expected, null))
                throw new Exception($"Scalar Forward failed n={n}");
        }

        AssertClose("Simd", samples, expected, KernelForce.Kind.Simd, n);
        AssertClose("Parallel", samples, expected, KernelForce.Kind.Parallel, n);
    }

    static void AssertClose(string label, float[] samples, ComplexFp32[] expected, KernelForce.Kind kind, int n)
    {
        var actual = new ComplexFp32[n];
        using (KernelForce.Enter(kind))
        {
            if (!FastFourierTransform.Forward(samples, actual, null))
                throw new Exception($"{label} Forward failed n={n}");
        }

        float maxAbs = 0f;
        for (int i = 0; i < n; i++)
        {
            float dr = actual[i].Real - expected[i].Real;
            float di = actual[i].Imaginary - expected[i].Imaginary;
            float abs = MathF.Sqrt(dr * dr + di * di);
            if (abs > maxAbs)
                maxAbs = abs;
        }

        // Forced SIMD and parallel butterflies match the scalar DFT up to rounding.
        // 16384-point SIMD stays under 1e-2; 2e-2 covers the shorter forced runs too.
        float tol = 2e-2f;
        if (maxAbs > tol)
            throw new Exception($"{label} vs Normal n={n}: max |Δ|={maxAbs} (tol {tol})");
    }

    static void Roundtrip(int n, ComputingContext ctx)
    {
        var rng = new Random(n + 7);
        var samples = new float[n];
        for (int i = 0; i < n; i++)
            samples[i] = (float)(rng.NextDouble() * 2 - 1);

        var spec = new ComplexFp32[n];
        var time = new ComplexFp32[n];
        if (!FastFourierTransform.Forward(samples, spec, ctx))
            throw new Exception($"roundtrip Forward failed n={n}");
        if (!FastFourierTransform.Inverse(spec, time, scale: true, ctx))
            throw new Exception($"roundtrip Inverse failed n={n}");

        float maxAbs = 0f;
        for (int i = 0; i < n; i++)
        {
            float dr = time[i].Real - samples[i];
            float di = time[i].Imaginary;
            float abs = MathF.Sqrt(dr * dr + di * di);
            if (abs > maxAbs)
                maxAbs = abs;
        }

        if (maxAbs > 2e-4f)
            throw new Exception($"roundtrip {ctx.Preference} n={n}: max |Δ|={maxAbs}");
    }

    static void RoundtripInPlace(int n, ComputingContext ctx)
    {
        var rng = new Random(n + 11);
        var samples = new float[n];
        for (int i = 0; i < n; i++)
            samples[i] = (float)(rng.NextDouble() * 2 - 1);

        var spec = new ComplexFp32[n];
        for (int i = 0; i < n; i++)
            spec[i] = new ComplexFp32(samples[i], 0f);

        if (!FastFourierTransform.Forward(spec.AsSpan(), ctx))
            throw new Exception($"inplace Forward failed n={n}");
        if (!FastFourierTransform.Inverse(spec.AsSpan(), scale: true, ctx))
            throw new Exception($"inplace Inverse failed n={n}");

        float maxAbs = 0f;
        for (int i = 0; i < n; i++)
        {
            float dr = spec[i].Real - samples[i];
            float di = spec[i].Imaginary;
            float abs = MathF.Sqrt(dr * dr + di * di);
            if (abs > maxAbs)
                maxAbs = abs;
        }

        if (maxAbs > 2e-4f)
            throw new Exception($"inplace roundtrip {ctx.Preference} n={n}: max |Δ|={maxAbs}");
    }

    static void DetectSine()
    {
        const float rate = 8000f;
        const float targetHz = 440f;
        const int length = 16384;

        var tone = new SignalFp32(length, rate);
        tone.GenerateWave(WaveShape.Sine, targetHz, Behaviour.Replace);

        float normal = tone.TransformToFrequencyDomain(ComputingContext.PreferSimd, WindowType.Hamming).Frequency;
        float simd = tone.TransformToFrequencyDomain(ComputingContext.PreferSimd, WindowType.Hamming).Frequency;
        float parallel = tone.TransformToFrequencyDomain(ComputingContext.PreferParallel, WindowType.Hamming).Frequency;

        if (MathF.Abs(normal - targetHz) > 2f)
            throw new Exception($"Normal FFT peak {normal} Hz, expected ~{targetHz}");
        if (MathF.Abs(simd - normal) > 0.5f || MathF.Abs(parallel - normal) > 0.5f)
            throw new Exception($"peak mismatch Normal={normal} Simd={simd} Parallel={parallel}");
    }

    static void GenericFacadeAgrees()
    {
        const int n = 256;
        var rng = new Random(18);

        var re32 = new float[n];
        var im32 = new float[n];
        var re32b = new float[n];
        var im32b = new float[n];
        var re64 = new double[n];
        var im64 = new double[n];
        var re64b = new double[n];
        var im64b = new double[n];
        for (int i = 0; i < n; i++)
        {
            re32[i] = re32b[i] = (float)(rng.NextDouble() * 2 - 1);
            im32[i] = im32b[i] = (float)(rng.NextDouble() * 2 - 1);
            re64[i] = re64b[i] = rng.NextDouble() * 2 - 1;
            im64[i] = im64b[i] = rng.NextDouble() * 2 - 1;
        }

        new FftFp32(n).Direct(re32, im32);
        new Fft<float>(n).Direct(re32b, im32b);
        float max32 = 0;
        for (int i = 0; i < n; i++)
        {
            max32 = Math.Max(max32, Math.Abs(re32[i] - re32b[i]));
            max32 = Math.Max(max32, Math.Abs(im32[i] - im32b[i]));
        }
        if (max32 > 0)
            throw new Exception($"Fft<float> vs FftFp32: max |Δ|={max32}");

        new FftFp64(n).Direct(re64, im64);
        new Fft<double>(n).Direct(re64b, im64b);
        double max64 = 0;
        for (int i = 0; i < n; i++)
        {
            max64 = Math.Max(max64, Math.Abs(re64[i] - re64b[i]));
            max64 = Math.Max(max64, Math.Abs(im64[i] - im64b[i]));
        }
        if (max64 > 0)
            throw new Exception($"Fft<double> vs FftFp64: max |Δ|={max64}");
    }

    static void OmittedDirectFollowsNormalScope()
    {
        const int n = 64;
        var fft = new FftFp32(n);
        var re = new float[n];
        var im = new float[n];
        var reNormal = new float[n];
        var imNormal = new float[n];
        var rng = new Random(64);
        for (int i = 0; i < n; i++)
            re[i] = reNormal[i] = (float)(rng.NextDouble() * 2 - 1);

        using (ComputingScope.Enter(ComputingContext.PreferSimd))
            fft.Direct(re, im);
        fft.Direct(reNormal, imNormal, ComputingContext.PreferSimd);
        for (int i = 0; i < n; i++)
        {
            if (re[i] != reNormal[i] || im[i] != imNormal[i])
                throw new Exception($"omitted FftFp32.Direct left the Normal scope at bin {i}");
        }

        var re64 = new double[n];
        var im64 = new double[n];
        var re64Normal = new double[n];
        var im64Normal = new double[n];
        for (int i = 0; i < n; i++)
            re64[i] = re64Normal[i] = rng.NextDouble() * 2 - 1;
        var fft64 = new FftFp64(n);
        using (ComputingScope.Enter(ComputingContext.PreferSimd))
            fft64.Direct(re64, im64);
        fft64.Direct(re64Normal, im64Normal, ComputingContext.PreferSimd);
        for (int i = 0; i < n; i++)
        {
            if (re64[i] != re64Normal[i] || im64[i] != im64Normal[i])
                throw new Exception($"omitted FftFp64.Direct left the Normal scope at bin {i}");
        }
    }

    static void ArbitraryLengths()
    {
        RoundTripArbitrary<float>(16, 1e-4);
        RoundTripArbitrary<float>(15, 1e-3);
        RoundTripArbitrary<double>(16, 1e-10);
        RoundTripArbitrary<double>(15, 1e-9);
    }

    static void RoundTripArbitrary<T>(int n, double tolerance)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var rng = new Random(n + 90);
        var re = new T[n];
        var im = new T[n];
        var originalRe = new T[n];
        var originalIm = new T[n];
        for (int i = 0; i < n; i++)
        {
            re[i] = originalRe[i] = T.CreateTruncating(rng.NextDouble() * 2 - 1);
            im[i] = originalIm[i] = T.CreateTruncating(rng.NextDouble() * 2 - 1);
        }

        if (typeof(T) == typeof(float))
        {
            ArbitraryFftFp32.Direct((float[])(object)re, (float[])(object)im);
            ArbitraryFftFp32.Inverse((float[])(object)re, (float[])(object)im);
        }
        else
        {
            ArbitraryFftFp64.Direct((double[])(object)re, (double[])(object)im);
            ArbitraryFftFp64.Inverse((double[])(object)re, (double[])(object)im);
        }

        double max = 0;
        for (int i = 0; i < n; i++)
        {
            max = Math.Max(max, Math.Abs(double.CreateTruncating(re[i] - originalRe[i])));
            max = Math.Max(max, Math.Abs(double.CreateTruncating(im[i] - originalIm[i])));
        }

        if (max > tolerance)
            throw new Exception($"arbitrary round-trip {typeof(T).Name} n={n}: max |Δ|={max}");
    }
}
