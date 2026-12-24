using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.SignalProcessing;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace SP_module_test;

/// <summary>Float / double / T agreement, Scalar vs PreferSimd, and SIMD vs scalar kernels.</summary>
internal static class PrecisionDispatch_test
{
    public static void Go()
    {
        ScalarAndPreferSimd();
        Windows();
        Dct();
        FilterBankDots();
        SignalAlignment();
        LpcDouble();
        FrequencyResponseDouble();
        Console.WriteLine("PrecisionDispatch_test OK");
    }

    static void ScalarAndPreferSimd()
    {
        const int n = 100_000;
        var a = new float[n];
        var b = new float[n];
        for (int i = 0; i < n; i++)
        {
            a[i] = MathF.Sin(i * 0.01f);
            b[i] = MathF.Cos(i * 0.02f);
        }

        float scalar = VectorSpan.Dot(a.AsSpan(), b.AsSpan(), ComputingContext.Scalar);
        float simd = VectorSpan.Dot(a.AsSpan(), b.AsSpan(), ComputingContext.PreferSimd);
        float forced;
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            forced = VectorSpan.Dot(a.AsSpan(), b.AsSpan(), null);
        if (MathF.Abs(scalar - forced) > 1e-3f)
            throw new Exception($"Scalar Dot {scalar} differed from forced scalar {forced}");
        if (MathF.Abs(simd - scalar) > 1e-2f)
            throw new Exception($"PreferSimd Dot {simd} differed from Scalar {scalar}");
        if (ComputingContextExecution.UseParallel(ComputingContext.Scalar, n) || ComputingContextExecution.UseParallel(ComputingContext.PreferSimd, n))
            throw new Exception("Scalar or PreferSimd started a parallel reduction");
    }

    static void Windows()
    {
        var scalar = Tone32(4096);
        var simd = (float[])scalar.Clone();
        WindowApplier.Hamming(scalar.AsSpan());
        WindowApplier.Hamming_SIMD(simd.AsSpan());
        Close("Hamming SIMD", simd, scalar, 5e-5f);

        var generic = Tone32(4096);
        WindowApplier.Hamming<float>(generic.AsSpan());
        Close("Hamming<float>", generic, simd, 5e-5f);

        var hannScalar = Tone32(4096);
        var hannSimd = (float[])hannScalar.Clone();
        WindowApplier.Hann(hannScalar.AsSpan());
        WindowApplier.Hann_SIMD(hannSimd.AsSpan());
        Close("Hann SIMD", hannSimd, hannScalar, 5e-5f);
        var hannGeneric = Tone32(4096);
        WindowApplier.Hann<float>(hannGeneric.AsSpan());
        Close("Hann<float>", hannGeneric, hannSimd, 5e-5f);

        var dScalar = Tone64(4096);
        var dSimd = (double[])dScalar.Clone();
        WindowApplier.Hamming(dScalar.AsSpan());
        WindowApplier.Hamming_SIMD(dSimd.AsSpan());
        Close("Hamming double SIMD", dSimd, dScalar, 1e-12);

        var complex = new Vorcyc.Mathematics.Numerics.Complex<float>[1024];
        var complexScalar = new Vorcyc.Mathematics.Numerics.Complex<float>[1024];
        for (int i = 0; i < complex.Length; i++)
        {
            complex[i] = new Vorcyc.Mathematics.Numerics.Complex<float>(MathF.Sin(i * 0.1f), MathF.Cos(i * 0.1f));
            complexScalar[i] = complex[i];
        }

        WindowApplier.Apply(complex.AsSpan(), WindowType.Hamming);
        float[] window = WindowBuilder.OfType(WindowType.Hamming, complexScalar.Length);
        for (int i = 0; i < complexScalar.Length; i++)
            complexScalar[i] *= window[i];
        for (int i = 0; i < complex.Length; i++)
        {
            if (MathF.Abs(complex[i].Real - complexScalar[i].Real) > 5e-5f || MathF.Abs(complex[i].Imaginary - complexScalar[i].Imaginary) > 5e-5f)
                throw new Exception($"complex Hamming SIMD mismatch at {i}");
        }
    }

    static void Dct()
    {
        const int n = 64;
        var input32 = Tone32(n);
        var input64 = Tone64(n);
        var out32 = new float[n];
        var out64 = new double[n];
        var outT = new float[n];
        new Dct2Fp32(n).Direct(input32, out32);
        new Dct2Fp64(n).Direct(input64, out64);
        new Dct2<float>(n).Direct(input32, outT);
        Close("Dct2 float vs T", outT, out32, 1e-4f);
        for (int i = 0; i < n; i++)
        {
            if (Math.Abs(out64[i] - out32[i]) > 1e-3)
                throw new Exception($"Dct2 double vs float at {i}: {out64[i]} vs {out32[i]}");
        }

        var fast32 = new float[n];
        var fast64 = new double[n];
        new FastDct2Fp32(n).Direct(input32, fast32);
        new FastDct2Fp64(n).Direct(input64, fast64);
        for (int i = 0; i < n; i++)
        {
            if (Math.Abs(fast64[i] - fast32[i]) > 2e-3)
                throw new Exception($"FastDct2 double vs float at {i}");
        }

        const int simdN = 2048;
        var simdIn = Tone32(simdN);
        var dctScalar = new float[simdN];
        var dctSimd = new float[simdN];
        new Dct2Fp32(simdN).Direct(simdIn, dctScalar, ComputingContext.Scalar);
        new Dct2Fp32(simdN).Direct(simdIn, dctSimd, ComputingContext.PreferSimd);
        Close("Dct2 Scalar vs PreferSimd", dctSimd, dctScalar, 5e-3f);
    }

    static void FilterBankDots()
    {
        float[][] bank = FilterBanks.Triangular(64, 16_000, [(0f, 1000f, 2000f), (1000f, 2000f, 4000f)]);
        var spectrum = Tone32(33);
        var filtered = new float[bank.Length];
        FilterBanks.Apply(bank, spectrum, filtered);
        for (int i = 0; i < bank.Length; i++)
        {
            float sum = 0;
            for (int j = 0; j < spectrum.Length; j++)
                sum += bank[i][j] * spectrum[j];
            if (MathF.Abs(filtered[i] - sum) > 1e-4f)
                throw new Exception($"FilterBanks.Apply SIMD mismatch at {i}");
        }
    }

    static void SignalAlignment()
    {
        var samples32 = Tone32(256);
        var samples64 = Tone64(256);
        var s32 = SignalFp32.FromCopy(samples32, 8000f);
        var s64 = SignalFp64.FromCopy(samples64, 8000d);
        if (Math.Abs(s64.Rms - s32.Rms) > 1e-4)
            throw new Exception($"SignalFp64 RMS {s64.Rms} vs SignalFp32 {s32.Rms}");
        if (Math.Abs(s64.ZeroCrossingRate - s32.ZeroCrossingRate) > 1e-4)
            throw new Exception("SignalFp64 zero-crossing rate");
        var slice = s64.CloneRange(10..20);
        if (slice.Length != 10)
            throw new Exception("SignalFp64 CloneRange");
        var freq = s64.TransformToFrequencyDomain();
        if (freq.PowerSpectralDensity.Length == 0)
            throw new Exception("FrequencyDomain<double> PSD");
        freq.Inverse();
    }

    static void LpcDouble()
    {
        var frame32 = Tone32(128);
        var frame64 = Tone64(128);
        var a32 = new float[9];
        var a64 = new double[9];
        float err32 = Lpc.LevinsonDurbin(Auto32(frame32, 8), a32, 8);
        double err64 = Lpc.LevinsonDurbin(Auto64(frame64, 8), a64, 8);
        if (Math.Abs(err64 - err32) > 1e-3)
            throw new Exception($"LPC error {err64} vs {err32}");
        for (int i = 0; i < a32.Length; i++)
        {
            if (Math.Abs(a64[i] - a32[i]) > 1e-3)
                throw new Exception($"LPC coefficient {i}");
        }
    }

    static void FrequencyResponseDouble()
    {
        double[] b = [0.2, 0.3, 0.2];
        double[] a = [1.0, -0.4, 0.1];
        double[] omega = new double[64];
        for (int i = 0; i < omega.Length; i++)
            omega[i] = i * Math.PI / omega.Length;
        var serial = ZTransform.EvaluateFrequencyResponse(b, a, omega, ComputingContext.Scalar);
        var simd = ZTransform.EvaluateFrequencyResponse(b, a, omega, ComputingContext.PreferSimd);
        for (int i = 0; i < omega.Length; i++)
        {
            if (Math.Abs(serial[i].Real - simd[i].Real) > 1e-10 || Math.Abs(serial[i].Imaginary - simd[i].Imaginary) > 1e-10)
                throw new Exception($"ZTransform double SIMD mismatch at {i}");
        }

        var lapSerial = LaplaceTransform.FrequencyResponse(b, a, omega, ComputingContext.Scalar);
        var lapSimd = LaplaceTransform.FrequencyResponse(b, a, omega, ComputingContext.PreferSimd);
        for (int i = 0; i < omega.Length; i++)
        {
            if (Math.Abs(lapSerial[i].Real - lapSimd[i].Real) > 1e-10 || Math.Abs(lapSerial[i].Imaginary - lapSimd[i].Imaginary) > 1e-10)
                throw new Exception($"Laplace double SIMD mismatch at {i}");
        }
    }

    static float[] Auto32(float[] frame, int order)
    {
        var r = new float[order + 1];
        for (int lag = 0; lag <= order; lag++)
        {
            float sum = 0;
            for (int i = 0; i < frame.Length - lag; i++)
                sum += frame[i] * frame[i + lag];
            r[lag] = sum;
        }

        return r;
    }

    static double[] Auto64(double[] frame, int order)
    {
        var r = new double[order + 1];
        for (int lag = 0; lag <= order; lag++)
        {
            double sum = 0;
            for (int i = 0; i < frame.Length - lag; i++)
                sum += frame[i] * frame[i + lag];
            r[lag] = sum;
        }

        return r;
    }

    static float[] Tone32(int n)
    {
        var values = new float[n];
        for (int i = 0; i < n; i++)
            values[i] = MathF.Sin(i * 0.07f) + 0.25f;
        return values;
    }

    static double[] Tone64(int n)
    {
        var values = new double[n];
        for (int i = 0; i < n; i++)
            values[i] = Math.Sin(i * 0.07) + 0.25;
        return values;
    }

    static void Close(string label, float[] actual, float[] expected, float tol)
    {
        for (int i = 0; i < expected.Length; i++)
        {
            if (MathF.Abs(actual[i] - expected[i]) > tol)
                throw new Exception($"{label} at {i}: {actual[i]} vs {expected[i]}");
        }
    }

    static void Close(string label, double[] actual, double[] expected, double tol)
    {
        for (int i = 0; i < expected.Length; i++)
        {
            if (Math.Abs(actual[i] - expected[i]) > tol)
                throw new Exception($"{label} at {i}: {actual[i]} vs {expected[i]}");
        }
    }
}
