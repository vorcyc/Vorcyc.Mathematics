using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Vorcyc.Mathematics.Extensions.Cuda;
using Vorcyc.Mathematics.Extensions.FFTW;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Transforms;

static partial class CudaExtensionTest
{
    static void ExerciseDisabledDriver()
    {
        string host = Environment.ProcessPath!;
        var start = new ProcessStartInfo(host)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            WorkingDirectory = Environment.CurrentDirectory
        };
        bool dotnetHost = Path.GetFileName(host).StartsWith("dotnet", StringComparison.OrdinalIgnoreCase);
        foreach (string arg in Environment.GetCommandLineArgs().Skip(dotnetHost ? 0 : 1))
            start.ArgumentList.Add(arg);
        start.Environment["VORCYC_CUDA_DISABLE"] = "1";
        using var process = Process.Start(start);
        if (process is null)
        {
            Fail("disabled-driver process did not start");
            return;
        }

        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0 || !output.Contains("SKIP", StringComparison.Ordinal))
            Fail("disabled-driver exit=" + process.ExitCode.ToString() + " output=" + output);
    }

    static void ExtendedScan()
    {
        Console.WriteLine(NativeLibrary.TryLoad("cufft64_12", out _) || NativeLibrary.TryLoad("cufft", out _)
            ? "cuFFT present"
            : "cuFFT absent");

        for (int log = 1; log <= 20; log++)
            FloatPower(1 << log, cpu: true, fftw: true);
        FloatPower(1 << 21, cpu: true, fftw: true);
        FloatPower(1 << 22, cpu: true, fftw: true);
        FloatForwardFftw(1 << 23);
        FloatForwardFftw(1 << 24);
        BatchComplex(256, 2);
        BatchComplex(256, 3);
        BatchComplex(128, 17);
        BatchReal(256, 2);
        BatchReal(64, 17);
        Throughput(1 << 20);
        Throughput(1 << 22);
        Throughput(1 << 24);

        for (int log = 1; log <= 16; log++)
            DoublePower(1 << log);
        DoubleRoundtrip(1 << 20);
        DoubleOps();
        DoubleSpectral();
        using (var real = new CudaBuffer<double>(1))
        using (var imag = new CudaBuffer<double>(1))
            Throws<ArgumentOutOfRangeException>("double 2^23", () => CudaFft.ComplexForward(real, imag, 1 << 23));

        NarrowScan<Half>(1e-2);
        NarrowScan<BFloat16>(2e-2);
    }

    static void FloatPower(int n, bool cpu, bool fftw)
    {
        float[][] signals =
        [
            Random(n, 11),
            Sine(n, 3),
            Impulse(n),
            Zeros(n),
            Constant(n, 0.5f),
            Alternate(n),
            Dynamic(n)
        ];
        string[] names = ["random", "tone", "impulse", "zeros", "constant", "nyquist", "dynamic"];
        for (int s = 0; s < signals.Length; s++)
        {
            if (cpu)
            {
                ComplexCase(n, signals[s], Zeros(n), "scan " + names[s]);
                RealCase(n, signals[s], "scan " + names[s]);
            }

            if (fftw)
            {
                FftwComplex(n, signals[s], Zeros(n), names[s]);
                FftwReal(n, signals[s], names[s]);
            }
        }
    }

    static float[] Dynamic(int n)
    {
        var data = Zeros(n);
        data[0] = 1e-4f;
        data[n / 3] = 1000f;
        return data;
    }

    static void FftwComplex(int n, float[] timeReal, float[] timeImag, string name)
    {
        var input = new ComplexFp32[n];
        var output = new ComplexFp32[n];
        for (int i = 0; i < n; i++)
            input[i] = new ComplexFp32(timeReal[i], timeImag[i]);
        Dft1D.Forward(input, output);

        using var real = new CudaBuffer<float>(n);
        using var imag = new CudaBuffer<float>(n);
        real.Upload(timeReal);
        imag.Upload(timeImag);
        CudaFft.ComplexForward(real, imag, n);
        var gotReal = new float[n];
        var gotImag = new float[n];
        real.Download(gotReal);
        imag.Download(gotImag);
        var expectReal = new float[n];
        var expectImag = new float[n];
        for (int i = 0; i < n; i++)
        {
            expectReal[i] = output[i].Real;
            expectImag[i] = output[i].Imaginary;
        }

        NearComplex("fftw complex " + name + " n=" + n.ToString(), gotReal, gotImag, expectReal, expectImag, Limit(n));
        if (n > 65536)
            return;

        var inverseIn = new ComplexFp32[n];
        var inverseOut = new ComplexFp32[n];
        for (int i = 0; i < n; i++)
            inverseIn[i] = output[i];
        Dft1D.Inverse(inverseIn, inverseOut);
        for (int i = 0; i < n; i++)
        {
            expectReal[i] = inverseOut[i].Real / n;
            expectImag[i] = inverseOut[i].Imaginary / n;
        }

        CudaFft.ComplexInverse(real, imag, n);
        real.Download(gotReal);
        imag.Download(gotImag);
        NearComplex("fftw inverse " + name + " n=" + n.ToString(), gotReal, gotImag, expectReal, expectImag, Limit(n) * 2);
    }

    static void FftwReal(int n, float[] time, string name)
    {
        int spectrum = n / 2 + 1;
        var output = new ComplexFp32[spectrum];
        Dft1D.Forward(time, output);
        using var input = new CudaBuffer<float>(n);
        using var real = new CudaBuffer<float>(spectrum);
        using var imag = new CudaBuffer<float>(spectrum);
        input.Upload(time);
        CudaFft.RealForward(input, real, imag, n, 1);
        var gotReal = new float[spectrum];
        var gotImag = new float[spectrum];
        real.Download(gotReal);
        imag.Download(gotImag);
        var expectReal = new float[spectrum];
        var expectImag = new float[spectrum];
        for (int i = 0; i < spectrum; i++)
        {
            expectReal[i] = output[i].Real;
            expectImag[i] = output[i].Imaginary;
        }

        NearComplex("fftw real " + name + " n=" + n.ToString(), gotReal, gotImag, expectReal, expectImag, Limit(n));
    }

    static void FloatForwardFftw(int n)
    {
        FftwComplex(n, Random(n, 21), Zeros(n), "large");
        FftwReal(n, Random(n, 22), "large");
    }

    static void Throughput(int n)
    {
        using var real = new CudaBuffer<float>(n);
        using var imag = new CudaBuffer<float>(n);
        real.Upload(Random(n, 30));
        imag.Clear();
        CudaFft.ComplexForward(real, imag, n);
        var watch = Stopwatch.StartNew();
        CudaFft.ComplexForward(real, imag, n);
        watch.Stop();
        double cudaMs = watch.Elapsed.TotalMilliseconds;

        var input = new ComplexFp32[n];
        var output = new ComplexFp32[n];
        var signal = new float[n];
        real.Download(signal);
        for (int i = 0; i < n; i++)
            input[i] = new ComplexFp32(signal[i], 0f);
        Dft1D.Forward(input, output);
        watch.Restart();
        Dft1D.Forward(input, output);
        watch.Stop();
        Console.WriteLine("throughput n=" + n.ToString() + " cuda " + cudaMs.ToString("F3") + " ms, fftw " + watch.Elapsed.TotalMilliseconds.ToString("F3") + " ms");
    }

    static void DoublePower(int n)
    {
        double[][] signals =
        [
            DoubleRandom(n, 4),
            DoubleTone(n, 3),
            DoubleImpulse(n),
            new double[n],
            DoubleFill(n, 0.5),
            DoubleAlternate(n),
            DoubleDynamic(n)
        ];
        string[] names = ["random", "tone", "impulse", "zeros", "constant", "nyquist", "dynamic"];
        double limit = n <= 4096 ? 1e-9 : 1e-8;
        for (int s = 0; s < signals.Length; s++)
        {
            DoubleComplex(n, signals[s], new double[n], names[s], limit);
            DoubleReal(n, signals[s], names[s], limit);
        }
    }

    static void DoubleComplex(int n, double[] timeReal, double[] timeImag, string name, double limit)
    {
        var cpuReal = (double[])timeReal.Clone();
        var cpuImag = (double[])timeImag.Clone();
        new FftFp64(n).Direct(cpuReal, cpuImag);
        using var real = new CudaBuffer<double>(n);
        using var imag = new CudaBuffer<double>(n);
        real.Upload(timeReal);
        imag.Upload(timeImag);
        CudaFft.ComplexForward(real, imag, n);
        var gotReal = new double[n];
        var gotImag = new double[n];
        real.Download(gotReal);
        imag.Download(gotImag);
        NearD("f64 " + name + " n=" + n.ToString(), gotReal, gotImag, cpuReal, cpuImag, limit);

        var input = new Complex[n];
        var output = new Complex[n];
        for (int i = 0; i < n; i++)
            input[i] = new Complex(timeReal[i], timeImag[i]);
        Dft1D.Forward(input, output);
        for (int i = 0; i < n; i++)
        {
            cpuReal[i] = output[i].Real;
            cpuImag[i] = output[i].Imaginary;
        }

        NearD("fftw f64 " + name + " n=" + n.ToString(), gotReal, gotImag, cpuReal, cpuImag, limit);
    }

    static void DoubleReal(int n, double[] time, string name, double limit)
    {
        int spectrum = n / 2 + 1;
        var expectReal = new double[spectrum];
        var expectImag = new double[spectrum];
        if (n == 1)
        {
            expectReal[0] = time[0];
        }
        else
        {
            new RealFftFp64(n).Direct(time, expectReal, expectImag);
        }

        using var input = new CudaBuffer<double>(n);
        using var real = new CudaBuffer<double>(spectrum);
        using var imag = new CudaBuffer<double>(spectrum);
        input.Upload(time);
        CudaFft.RealForward(input, real, imag, n, 1);
        var gotReal = new double[spectrum];
        var gotImag = new double[spectrum];
        real.Download(gotReal);
        imag.Download(gotImag);
        NearD("f64 real " + name + " n=" + n.ToString(), gotReal, gotImag, expectReal, expectImag, limit);

        var fftw = new Complex[spectrum];
        Dft1D.Forward(time, fftw);
        for (int i = 0; i < spectrum; i++)
        {
            expectReal[i] = fftw[i].Real;
            expectImag[i] = fftw[i].Imaginary;
        }

        NearD("fftw f64 real " + name + " n=" + n.ToString(), gotReal, gotImag, expectReal, expectImag, limit);
    }

    static void DoubleRoundtrip(int n)
    {
        double[] time = DoubleRandom(n, 9);
        using var real = new CudaBuffer<double>(n);
        using var imag = new CudaBuffer<double>(n);
        real.Upload(time);
        imag.Clear();
        CudaFft.ComplexForward(real, imag, n);
        CudaFft.ComplexInverse(real, imag, n);
        var got = new double[n];
        var gotImag = new double[n];
        real.Download(got);
        imag.Download(gotImag);
        NearD("f64 roundtrip n=" + n.ToString(), got, gotImag, time, new double[n], 1e-8);
    }

    static void DoubleOps()
    {
        double[] values = [0, 0.5, -1.25, 2, Math.PI, -0.3];
        using var source = new CudaBuffer<double>(values.Length);
        using var other = new CudaBuffer<double>(values.Length);
        using var dest = new CudaBuffer<double>(values.Length);
        source.Upload(values);
        other.Upload(values);
        CudaOps.Scale(source, dest, 1.5);
        var got = new double[values.Length];
        dest.Download(got);
        var expect = new double[values.Length];
        for (int i = 0; i < values.Length; i++)
            expect[i] = values[i] * 1.5;
        NearD("f64 scale", got, default, expect, default, 0);

        CudaOps.Sin(source, dest);
        dest.Download(got);
        for (int i = 0; i < values.Length; i++)
            expect[i] = Math.Sin(values[i]);
        NearD("f64 sin", got, default, expect, default, 1e-12);

        CudaOps.Cos(source, dest);
        dest.Download(got);
        for (int i = 0; i < values.Length; i++)
            expect[i] = Math.Cos(values[i]);
        NearD("f64 cos", got, default, expect, default, 1e-12);

        CudaOps.Log(source, dest, 1e-6);
        dest.Download(got);
        for (int i = 0; i < values.Length; i++)
            expect[i] = Math.Log(Math.Max(values[i], 1e-6));
        NearD("f64 log", got, default, expect, default, 1e-12);

        CudaOps.Atan2(source, other, dest);
        dest.Download(got);
        for (int i = 0; i < values.Length; i++)
            expect[i] = Math.Atan2(values[i], values[i]);
        NearD("f64 atan2", got, default, expect, default, 1e-12);

        double[] ints = [1, 2, 3, 4, 5, 6];
        source.Upload(ints);
        if (CudaOps.Sum(source) != 21d)
            Fail("f64 sum");
        _checked++;
        if (CudaOps.Max(source) != 6d)
            Fail("f64 max");
        _checked++;
    }

    static void DoubleSpectral()
    {
        const int n = 32;
        double[] signal = DoubleTone(n, 2);
        var re = (double[])signal.Clone();
        var im = new double[n];
        HilbertTransform<double>.AnalyticSignalInPlace(re, im);
        using var input = new CudaBuffer<double>(n);
        using var real = new CudaBuffer<double>(n);
        using var imag = new CudaBuffer<double>(n);
        input.Upload(signal);
        CudaSpectral.Analytic(input, real, imag);
        var gotReal = new double[n];
        var gotImag = new double[n];
        real.Download(gotReal);
        imag.Download(gotImag);
        NearD("f64 analytic", gotReal, gotImag, re, im, 1e-8);

        var cepSignal = new double[n];
        for (int i = 0; i < n; i++)
            cepSignal[i] = 0.5 + 0.1 * i + Math.Sin(2 * Math.PI * 3 * i / n);
        var cep = new double[n];
        DoubleCepstrum(cepSignal, cep);
        using var cepInput = new CudaBuffer<double>(n);
        cepInput.Upload(cepSignal);
        using var output = new CudaBuffer<double>(n);
        CudaSpectral.RealCepstrum(cepInput, output, true);
        var got = new double[n];
        output.Download(got);
        NearD("f64 cepstrum", got, default, cep, default, 1e-6);
    }

    static void DoubleCepstrum(double[] signal, double[] cepstrum)
    {
        var re = (double[])signal.Clone();
        var im = new double[signal.Length];
        var fft = new FftFp64(signal.Length);
        fft.Direct(re, im);
        for (int i = 0; i < re.Length; i++)
        {
            re[i] = Math.Log(Math.Sqrt(re[i] * re[i] + im[i] * im[i]) + double.Epsilon);
            im[i] = 0;
        }

        fft.InverseNorm(re, im);
        Array.Copy(re, cepstrum, cepstrum.Length);
    }

    static void NarrowScan<T>(double relLimit) where T : unmanaged
    {
        for (int log = 1; log <= 12; log++)
        {
            int n = 1 << log;
            float[] signal = Sine(n, 1);
            signal[0] += 0.25f;
            NarrowComplex<T>(n, signal, relLimit);
            NarrowReal<T>(n, signal, relLimit);
        }

        T[] ints = [ElementKindValue<T>(1), ElementKindValue<T>(2), ElementKindValue<T>(3), ElementKindValue<T>(4)];
        using var source = new CudaBuffer<T>(ints.Length);
        source.Upload(ints);
        T sum = CudaOps.Sum(source);
        if (!sum.Equals(ElementKindValue<T>(10)))
            Fail(typeof(T).Name + " sum got " + sum.ToString());
        _checked++;
        T max = CudaOps.Max(source);
        if (!max.Equals(ElementKindValue<T>(4)))
            Fail(typeof(T).Name + " max");
        _checked++;

        const int nSpec = 32;
        float[] tone = Sine(nSpec, 2);
        using var input = new CudaBuffer<T>(nSpec);
        using var real = new CudaBuffer<T>(nSpec);
        using var imag = new CudaBuffer<T>(nSpec);
        input.Upload(Quantize<T>(tone));
        CudaSpectral.Analytic(input, real, imag);
        var gotReal = Dequantize(Download<T>(real));
        var gotImag = Dequantize(Download<T>(imag));
        using var wide = new CudaBuffer<float>(nSpec);
        using var refReal = new CudaBuffer<float>(nSpec);
        using var refImag = new CudaBuffer<float>(nSpec);
        wide.Upload(Dequantize(Quantize<T>(tone)));
        CudaSpectral.Analytic(wide, refReal, refImag);
        var expectReal = new float[nSpec];
        var expectImag = new float[nSpec];
        refReal.Download(expectReal);
        refImag.Download(expectImag);
        Near(typeof(T).Name + " analytic", gotReal, expectReal, relLimit);
        Near(typeof(T).Name + " analytic im", gotImag, expectImag, relLimit);
    }

    static void NarrowComplex<T>(int n, float[] signal, double relLimit) where T : unmanaged
    {
        T[] realQ = Quantize<T>(signal);
        T[] imagQ = Quantize<T>(new float[n]);
        using var real = new CudaBuffer<T>(n);
        using var imag = new CudaBuffer<T>(n);
        real.Upload(realQ);
        imag.Upload(imagQ);
        CudaFft.ComplexForward(real, imag, n);
        float[] gotReal = Dequantize(Download<T>(real));
        float[] gotImag = Dequantize(Download<T>(imag));

        using var wideReal = new CudaBuffer<float>(n);
        using var wideImag = new CudaBuffer<float>(n);
        wideReal.Upload(Dequantize(realQ));
        wideImag.Upload(Dequantize(imagQ));
        CudaFft.ComplexForward(wideReal, wideImag, n);
        var expectReal = new float[n];
        var expectImag = new float[n];
        wideReal.Download(expectReal);
        wideImag.Download(expectImag);
        NearComplex(typeof(T).Name + " n=" + n.ToString(), gotReal, gotImag, expectReal, expectImag, relLimit);
    }

    static void NarrowReal<T>(int n, float[] signal, double relLimit) where T : unmanaged
    {
        int spectrum = n / 2 + 1;
        T[] time = Quantize<T>(signal);
        using var input = new CudaBuffer<T>(n);
        using var real = new CudaBuffer<T>(spectrum);
        using var imag = new CudaBuffer<T>(spectrum);
        input.Upload(time);
        CudaFft.RealForward(input, real, imag, n, 1);
        float[] gotReal = Dequantize(Download<T>(real));
        float[] gotImag = Dequantize(Download<T>(imag));
        using var wide = new CudaBuffer<float>(n);
        using var refReal = new CudaBuffer<float>(spectrum);
        using var refImag = new CudaBuffer<float>(spectrum);
        wide.Upload(Dequantize(time));
        CudaFft.RealForward(wide, refReal, refImag, n, 1);
        var expectReal = new float[spectrum];
        var expectImag = new float[spectrum];
        refReal.Download(expectReal);
        refImag.Download(expectImag);
        NearComplex(typeof(T).Name + " real n=" + n.ToString(), gotReal, gotImag, expectReal, expectImag, relLimit);
    }

    static T ElementKindValue<T>(float value) where T : unmanaged
    {
        if (typeof(T) == typeof(Half))
            return (T)(object)(Half)value;
        if (typeof(T) == typeof(BFloat16))
            return (T)(object)BFloat16.FromSingle(value);
        return (T)(object)value;
    }

    static T[] Quantize<T>(float[] values) where T : unmanaged
    {
        var result = new T[values.Length];
        for (int i = 0; i < values.Length; i++)
            result[i] = ElementKindValue<T>(values[i]);
        return result;
    }

    static T[] Download<T>(CudaBuffer<T> buffer) where T : unmanaged
    {
        var values = new T[buffer.Length];
        buffer.Download(values);
        return values;
    }

    static float[] Dequantize<T>(T[] values) where T : unmanaged
    {
        var result = new float[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            if (typeof(T) == typeof(Half))
                result[i] = (float)(Half)(object)values[i];
            else if (typeof(T) == typeof(BFloat16))
                result[i] = ((BFloat16)(object)values[i]).ToSingle();
            else
                result[i] = (float)(object)values[i];
        }

        return result;
    }

    static void NearD(string label, ReadOnlySpan<double> gotReal, ReadOnlySpan<double> gotImag,
        ReadOnlySpan<double> expectReal, ReadOnlySpan<double> expectImag, double relLimit)
    {
        _checked++;
        double num = 0, den = 0, max = 0;
        int at = 0;
        string part = "re";
        Accumulate(gotReal, expectReal, "re");
        if (!gotImag.IsEmpty)
            Accumulate(gotImag, expectImag, "im");
        double rel = den == 0 ? Math.Sqrt(num) : Math.Sqrt(num / den);
        if (rel > _worst)
            _worst = rel;
        if (rel > relLimit)
            Fail(label + " " + part + " rel=" + rel.ToString("E3") + " maxAbs=" + max.ToString("E3") + " at " + at.ToString());

        void Accumulate(ReadOnlySpan<double> got, ReadOnlySpan<double> expect, string name)
        {
            for (int i = 0; i < got.Length; i++)
            {
                double delta = got[i] - expect[i];
                double abs = Math.Abs(delta);
                if (abs > max)
                {
                    max = abs;
                    at = i;
                    part = name;
                }

                num += delta * delta;
                den += expect[i] * expect[i];
            }
        }
    }

    static double[] DoubleRandom(int n, int seed)
    {
        var data = new double[n];
        var random = new Random(seed);
        for (int i = 0; i < n; i++)
            data[i] = random.NextDouble() * 2 - 1;
        return data;
    }

    static double[] DoubleTone(int n, int cycles)
    {
        var data = new double[n];
        for (int i = 0; i < n; i++)
            data[i] = Math.Sin(2 * Math.PI * cycles * i / n);
        return data;
    }

    static double[] DoubleImpulse(int n)
    {
        var data = new double[n];
        data[0] = 1;
        return data;
    }

    static double[] DoubleFill(int n, double value)
    {
        var data = new double[n];
        Array.Fill(data, value);
        return data;
    }

    static double[] DoubleAlternate(int n)
    {
        var data = new double[n];
        for (int i = 0; i < n; i++)
            data[i] = (i & 1) == 0 ? 1 : -1;
        return data;
    }

    static double[] DoubleDynamic(int n)
    {
        var data = new double[n];
        data[0] = 1e-8;
        data[n / 3] = 1000;
        return data;
    }
}
