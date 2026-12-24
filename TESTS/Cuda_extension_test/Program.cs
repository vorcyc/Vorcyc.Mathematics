using System.Diagnostics;
using Vorcyc.Mathematics.Extensions.Cuda;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

CudaExtensionTest.Go();

static partial class CudaExtensionTest
{
    static readonly List<string> Failures = new();
    static int _checked;
    static double _worst = 0;
    static int _failureCount;

    public static void Go()
    {
        if (Environment.GetEnvironmentVariable("VORCYC_CUDA_DISABLE") == "1")
        {
            if (CudaDevice.IsAvailable)
                throw new InvalidOperationException("VORCYC_CUDA_DISABLE did not hide the device.");
            Console.WriteLine("SKIP " + (CudaDevice.UnavailableReason ?? "no NVIDIA driver"));
            Report();
            return;
        }

        Arguments();
        ExerciseDisabledDriver();
        if (!CudaDevice.IsAvailable)
        {
            Console.WriteLine("SKIP " + (CudaDevice.UnavailableReason ?? "no NVIDIA driver"));
            Report();
            return;
        }

        Console.WriteLine(CudaDevice.Info);
        Buffers();
        Operations();
        Transforms();
        Spectral();
        ExtendedScan();
        DspScan();
        Linear();
        Report();
    }

    static void Arguments()
    {
        Throws<ArgumentOutOfRangeException>("pow2", () => CudaFft.ComplexForward<float>(null!, null!, 6));
        Throws<ArgumentOutOfRangeException>("n0", () => CudaFft.ComplexForward<float>(null!, null!, 0));
        Throws<ArgumentOutOfRangeException>("batch0", () => CudaFft.ComplexForward<float>(null!, null!, 4, 0));
        Throws<ArgumentNullException>("null complex", () => CudaFft.ComplexForward<float>(null!, null!, 4));
        Throws<ArgumentNullException>("null scale", () => CudaOps.Scale<float>(null!, null!, 2f));
        Throws<ArgumentOutOfRangeException>("log floor", () => CudaOps.Log<float>(null!, null!, 0f));
        Throws<ArgumentOutOfRangeException>("frame", () => CudaOps.Unfold<float>(null!, null!, null!, 0, 1, 1));
        Throws<ArgumentOutOfRangeException>("stft length", () => CudaSpectral.SpectrogramFrames(0, 8, 4));
        Throws<ArgumentOutOfRangeException>("stft hop", () => CudaSpectral.SpectrogramFrames(32, 8, 0));
        Throws<ArgumentOutOfRangeException>("spectral fft", () => CudaSpectral.MagnitudePhase<float>(null!, 16, 4, WindowType.Hann, 6, null!, null!));
        Throws<NotSupportedException>("half gemm", () => CudaLinear.Multiply<Half>(null!, null!, null!, 2, 2, 2));
        Throws<NotSupportedException>("bf16 gemm", () => CudaLinear.Multiply<BFloat16>(null!, null!, null!, 2, 2, 2));
        Throws<ArgumentOutOfRangeException>("gemm dim", () => CudaLinear.Multiply<float>(null!, null!, null!, 0, 2, 2));
        Throws<ArgumentOutOfRangeException>("chol order", () => CudaLinear.Cholesky<float>(null!, 0));
        Throws<ArgumentNullException>("gemm null", () => CudaLinear.Multiply<float>(null!, null!, null!, 2, 2, 2));
        using (var real = new CudaBuffer<int>(4))
        using (var imag = new CudaBuffer<int>(4))
            Throws<NotSupportedException>("int fft", () => CudaFft.ComplexForward(real, imag, 4));
    }

    static void Buffers()
    {
        Throws<ArgumentOutOfRangeException>("length", () => new CudaBuffer<float>(0));
        using (var buffer = new CudaBuffer<float>(8))
        {
            buffer.Clear();
            buffer.Upload(new float[] { 1f, 2f, 3f }, 2);
            var all = new float[8];
            buffer.Download(all);
            Exact("offset upload", all, new float[] { 0, 0, 1, 2, 3, 0, 0, 0 });
            buffer.Dispose();
            Throws<ObjectDisposedException>("disposed", () => buffer.Download(all));
            buffer.Dispose();
        }

        using var real = new CudaBuffer<float>(4);
        Throws<ArgumentException>("same buffer", () => CudaFft.ComplexForward(real, real, 4));
        using var imag = new CudaBuffer<float>(4);
        Throws<ArgumentException>("short", () => CudaFft.ComplexForward(real, imag, 8));
    }

    static void Operations()
    {
        ExactScale();
        ExactMultiply();
        ExactComplex();
        ExactMagnitude();
        ExactReductions();
        ExactFrames();
        Transcendentals();
    }

    static void ExactScale()
    {
        float[] source = { 1, 2, 3, 4 };
        using var a = new CudaBuffer<float>(source.Length);
        using var b = new CudaBuffer<float>(source.Length);
        a.Upload(source);
        CudaOps.Scale(a, b, 3f);
        var got = new float[source.Length];
        b.Download(got);
        Exact("scale", got, new float[] { 3, 6, 9, 12 });
        CudaOps.Scale(a, a, 0.5f);
        a.Download(got);
        Exact("scale in place", got, new float[] { 0.5f, 1f, 1.5f, 2f });
    }

    static void ExactMultiply()
    {
        using var a = new CudaBuffer<float>(3);
        using var b = new CudaBuffer<float>(3);
        using var c = new CudaBuffer<float>(3);
        a.Upload(new float[] { 2, 3, 4 });
        b.Upload(new float[] { 5, 6, 7 });
        CudaOps.Multiply(a, b, c);
        var got = new float[3];
        c.Download(got);
        Exact("mul", got, new float[] { 10, 18, 28 });
    }

    static void ExactComplex()
    {
        using var ar = new CudaBuffer<float>(1);
        using var ai = new CudaBuffer<float>(1);
        using var br = new CudaBuffer<float>(1);
        using var bi = new CudaBuffer<float>(1);
        using var dr = new CudaBuffer<float>(1);
        using var di = new CudaBuffer<float>(1);
        ar.Upload(new float[] { 1 });
        ai.Upload(new float[] { 2 });
        br.Upload(new float[] { 3 });
        bi.Upload(new float[] { 4 });
        CudaOps.ComplexMultiply(ar, ai, br, bi, dr, di);
        var re = new float[1];
        var im = new float[1];
        dr.Download(re);
        di.Download(im);
        Exact("complex mul re", re, new float[] { -5 });
        Exact("complex mul im", im, new float[] { 10 });

        using var mask = new CudaBuffer<float>(1);
        mask.Upload(new float[] { 0.5f });
        CudaOps.MultiplyReal(dr, di, mask);
        dr.Download(re);
        di.Download(im);
        Exact("mul real re", re, new float[] { -2.5f });
        Exact("mul real im", im, new float[] { 5 });
    }

    static void ExactMagnitude()
    {
        using var re = new CudaBuffer<float>(2);
        using var im = new CudaBuffer<float>(2);
        using var mag = new CudaBuffer<float>(2);
        re.Upload(new float[] { 3, 0 });
        im.Upload(new float[] { 4, 0 });
        CudaOps.Magnitude(re, im, mag);
        var got = new float[2];
        mag.Download(got);
        Exact("magnitude", got, new float[] { 5, 0 });
    }

    static void ExactReductions()
    {
        const int ones = 1_000_000;
        using var many = new CudaBuffer<float>(ones);
        many.Upload(Enumerable.Repeat(1f, ones).ToArray());
        float sum = CudaOps.Sum(many);
        if (sum != ones)
            Fail("sum ones got " + sum.ToString());
        else
            _checked++;

        int tail = 1_000_003;
        var sparse = new float[tail];
        sparse[^1] = 42f;
        using var tailBuffer = new CudaBuffer<float>(tail);
        tailBuffer.Upload(sparse);
        if (CudaOps.Sum(tailBuffer) != 42f)
            Fail("sum tail got " + CudaOps.Sum(tailBuffer).ToString());
        else
            _checked++;
        if (CudaOps.Max(tailBuffer) != 42f)
            Fail("max tail");
        else
            _checked++;

        var negative = new float[1000];
        Array.Fill(negative, -3f);
        negative[500] = -0.5f;
        using var neg = new CudaBuffer<float>(negative.Length);
        neg.Upload(negative);
        float max = CudaOps.Max(neg);
        if (max != -0.5f)
            Fail("max negative got " + max.ToString());
        else
            _checked++;

        int above = CudaOps.CountAbove(neg, -1f);
        if (above != 1)
            Fail("count above got " + above.ToString());
        else
            _checked++;
    }

    static void ExactFrames()
    {
        int frame = 4;
        int count = 3;
        float[] input = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
        float[] window = { 1, 1, 1, 2 };
        using var inp = new CudaBuffer<float>(input.Length);
        using var win = new CudaBuffer<float>(window.Length);
        using var frames = new CudaBuffer<float>(count * frame);
        inp.Upload(input);
        win.Upload(window);
        CudaOps.Unfold(inp, frames, win, frame, frame, count);
        var got = new float[count * frame];
        frames.Download(got);
        Exact("unfold", got, new float[] { 1, 2, 3, 8, 5, 6, 7, 16, 9, 10, 11, 24 });

        using var output = new CudaBuffer<float>(input.Length + 4);
        output.Upload(new float[] { 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 7, 7, 7, 7 });
        CudaOps.OverlapAdd(frames, output, frame, frame, count);
        var added = new float[output.Length];
        output.Download(added);
        Exact("ola contiguous", added, new float[] { 1, 2, 3, 8, 5, 6, 7, 16, 9, 10, 11, 24, 7, 7, 7, 7 });

        float[] hopFrames = { 1, 2, 3, 4, 10, 20, 30, 40, 100, 200, 300, 400 };
        using var hop = new CudaBuffer<float>(hopFrames.Length);
        hop.Upload(hopFrames);
        int span = 2 * 2 + 4;
        using var mixed = new CudaBuffer<float>(span);
        CudaOps.OverlapAdd(hop, mixed, frame, 2, count);
        var mix = new float[span];
        mixed.Download(mix);
        float[] expect = new float[span];
        for (int f = 0; f < count; f++)
            for (int s = 0; s < frame; s++)
                expect[f * 2 + s] += hopFrames[f * frame + s];
        Exact("ola overlap", mix, expect);
    }

    static void Transcendentals()
    {
        const int n = 64;
        var values = new float[n];
        var logs = new float[n];
        var sines = new float[n];
        var cosines = new float[n];
        for (int i = 0; i < n; i++)
        {
            values[i] = MathF.Pow(10f, -3f + 6f * i / (n - 1));
            logs[i] = MathF.Log(values[i]);
            float angle = -MathF.PI + 2f * MathF.PI * i / (n - 1);
            sines[i] = angle;
            cosines[i] = angle;
        }

        using var src = new CudaBuffer<float>(n);
        using var dst = new CudaBuffer<float>(n);
        src.Upload(values);
        CudaOps.Log(src, dst, 1e-6f);
        var got = new float[n];
        dst.Download(got);
        CloseSpan("log", got, logs, 1e-5, 1e-4);

        var clamped = (float[])values.Clone();
        clamped[0] = -4f;
        logs[0] = MathF.Log(1e-3f);
        src.Upload(clamped);
        CudaOps.Log(src, dst, 1e-3f);
        dst.Download(got);
        Close("log floor", got[0], logs[0], 1e-5, 1e-4);

        src.Upload(sines);
        CudaOps.Sin(src, dst);
        dst.Download(got);
        var expectSin = new float[n];
        for (int i = 0; i < n; i++)
            expectSin[i] = MathF.Sin(sines[i]);
        CloseSpan("sin", got, expectSin, 1e-5, 1e-4);

        CudaOps.Cos(src, dst);
        dst.Download(got);
        var expectCos = new float[n];
        for (int i = 0; i < n; i++)
            expectCos[i] = MathF.Cos(sines[i]);
        CloseSpan("cos", got, expectCos, 1e-5, 1e-4);

        float maxAtan = 0;
        var y = new float[n];
        var x = new float[n];
        var expectAtan = new float[n];
        for (int i = 0; i < n; i++)
        {
            y[i] = -8f + 16f * i / (n - 1);
            x[i] = 0.25f * ((i % 7) - 3);
            if (x[i] == 0 && y[i] == 0)
                x[i] = 1;
            expectAtan[i] = MathF.Atan2(y[i], x[i]);
        }
        using var yb = new CudaBuffer<float>(n);
        using var xb = new CudaBuffer<float>(n);
        yb.Upload(y);
        xb.Upload(x);
        CudaOps.Atan2(yb, xb, dst);
        dst.Download(got);
        for (int i = 0; i < n; i++)
            maxAtan = MathF.Max(maxAtan, MathF.Abs(got[i] - expectAtan[i]));
        if (maxAtan > 5e-6f)
            Fail("atan2 maxAbs " + maxAtan.ToString("E3"));
        else
            _checked++;

        using var mag = new CudaBuffer<float>(1);
        using var phase = new CudaBuffer<float>(1);
        using var re = new CudaBuffer<float>(1);
        using var im = new CudaBuffer<float>(1);
        mag.Upload(new float[] { 2f });
        phase.Upload(new float[] { MathF.PI / 2f });
        CudaOps.Polar(mag, phase, re, im);
        var pr = new float[1];
        var pi = new float[1];
        re.Download(pr);
        im.Download(pi);
        Close("polar re", pr[0], 0f, 2e-5, 1);
        Close("polar im", pi[0], 2f, 2e-5, 1e-5);
    }

    static void Transforms()
    {
        int[] sizes = { 1, 2, 4, 8, 16, 32, 64, 128, 256, 512, 1024, 4096, 65536, 1 << 20 };
        foreach (int n in sizes)
        {
            bool rich = n <= 4096;
            ComplexCase(n, Zeros(n), Zeros(n), "zeros");
            ComplexCase(n, Impulse(n), Zeros(n), "impulse");
            ComplexCase(n, Alternate(n), Zeros(n), "nyquist");
            ComplexCase(n, Random(n, 1), Random(n, 2), "random");
            if (rich)
            {
                ComplexCase(n, Constant(n, 0.5f), Zeros(n), "constant");
                ComplexCase(n, Ramp(n), Zeros(n), "ramp");
                ComplexCase(n, Sine(n, 3), Sine(n, 1), "sine");
                if (n == 1024)
                {
                    var dynamic = Zeros(n);
                    dynamic[0] = 1e-4f;
                    dynamic[n / 3] = 1000f;
                    ComplexCase(n, dynamic, Zeros(n), "dynamic");
                }
            }
            RealCase(n, Impulse(n), "impulse");
            RealCase(n, Random(n, 3), "random");
            if (rich)
            {
                RealCase(n, Zeros(n), "zeros");
                RealCase(n, Constant(n, 1f), "constant");
                RealCase(n, Alternate(n), "nyquist");
                RealCase(n, Ramp(n), "ramp");
            }
        }

        BatchComplex(64, 17);
        BatchReal(128, 3);
        Parseval(1024);
        ComplexCase(1 << 21, Random(1 << 21, 4), Zeros(1 << 21), "random");
        RealCase(1 << 21, Random(1 << 21, 5), "random");
        ComplexCase(1 << 22, Random(1 << 22, 6), Zeros(1 << 22), "random");
        SelfRoundtrip(1 << 23);
        SelfRoundtrip(1 << 24);
        TimeForward(1 << 20);
    }

    static void SelfRoundtrip(int n)
    {
        float[] time = Random(n, 9);
        using var real = new CudaBuffer<float>(n);
        using var imag = new CudaBuffer<float>(n);
        real.Upload(time);
        imag.Upload(Zeros(n));
        CudaFft.ComplexForward(real, imag, n);
        CudaFft.ComplexInverse(real, imag, n);
        var got = new float[n];
        var gotImag = new float[n];
        real.Download(got);
        imag.Download(gotImag);
        NearComplex("self roundtrip n=" + n.ToString(), got, gotImag, time, Zeros(n), 2e-3);
    }

    static void TimeForward(int n)
    {
        using var real = new CudaBuffer<float>(n);
        using var imag = new CudaBuffer<float>(n);
        real.Upload(Random(n, 8));
        imag.Upload(Zeros(n));
        CudaFft.ComplexForward(real, imag, n);
        var watch = Stopwatch.StartNew();
        CudaFft.ComplexForward(real, imag, n);
        watch.Stop();
        Console.WriteLine("complex forward 2^" + int.TrailingZeroCount(n).ToString() + ": " + watch.Elapsed.TotalMilliseconds.ToString("F1") + " ms");
        _checked++;
    }

    static void Spectral()
    {
        SumColumnsAndPhase();
        StftCase(160, 32, 8, 64);
        StftCase(160, 32, 8, 32);
        GriffinCase();
        WelchCase(0);
        WelchCase(8000);
        HilbertCase();
        CepstrumCase();
        ConvolveCase();
        CorrelateCase();
    }

    static void SumColumnsAndPhase()
    {
        using var source = new CudaBuffer<float>(6);
        source.Upload(new float[] { 1f, 2f, 3f, 4f, 5f, 6f });
        using var sum = new CudaBuffer<float>(3);
        CudaOps.SumColumns(source, sum, 3);
        var got = new float[3];
        sum.Download(got);
        Exact("sum columns", got, new float[] { 5f, 7f, 9f });

        using var re = new CudaBuffer<float>(1);
        using var im = new CudaBuffer<float>(1);
        using var power = new CudaBuffer<float>(1);
        re.Upload(new float[] { 3f });
        im.Upload(new float[] { 4f });
        CudaOps.SquaredMagnitude(re, im, power);
        var squared = new float[1];
        power.Download(squared);
        Exact("squared magnitude", squared, new float[] { 25f });

        using var phase = new CudaBuffer<float>(128);
        CudaOps.RandomPhase(phase, 42);
        var values = new float[128];
        phase.Download(values);
        var expect = new float[128];
        for (int i = 0; i < expect.Length; i++)
            expect[i] = DevicePhase(i, 42);
        Exact("random phase", values, expect);
    }

    static float DevicePhase(int index, int seed)
    {
        uint hash = unchecked((uint)seed) + (uint)index * 0x9E3779B9u;
        hash ^= hash << 13;
        hash ^= hash >> 17;
        hash ^= hash << 5;
        return (hash >> 9) * (1f / 8388608f) * (MathF.PI * 2f);
    }

    static void StftCase(int length, int window, int hop, int fft)
    {
        float[] signal = new float[length];
        for (int i = 0; i < length; i++)
            signal[i] = MathF.Sin(2f * MathF.PI * 3f * i / window) + 0.25f * MathF.Cos(2f * MathF.PI * i / 11f);
        var stft = new StftFp32(window, hop, WindowType.Hann, fft);
        var cpu = stft.MagnitudePhaseSpectrogram(signal);
        int frames = CudaSpectral.SpectrogramFrames(length, window, hop);
        if (cpu.Magnitudes.Count != frames)
            Fail("stft frames fft=" + fft.ToString() + " cpu=" + cpu.Magnitudes.Count.ToString() + " cuda=" + frames.ToString());
        int bins = fft / 2 + 1;
        float[] cpuMag = Flatten(cpu.Magnitudes);
        float[] cpuPhase = Flatten(cpu.Phases);
        using var input = new CudaBuffer<float>(length);
        using var magnitude = new CudaBuffer<float>(frames * bins);
        using var phase = new CudaBuffer<float>(frames * bins);
        input.Upload(signal);
        CudaSpectral.MagnitudePhase(input, window, hop, WindowType.Hann, fft, magnitude, phase);
        var gotMag = new float[cpuMag.Length];
        var gotPhase = new float[cpuPhase.Length];
        magnitude.Download(gotMag);
        phase.Download(gotPhase);
        Near("stft mag fft=" + fft.ToString(), gotMag, cpuMag, 2e-4);
        var cpuReal = new float[cpuMag.Length];
        var cpuImag = new float[cpuMag.Length];
        var gotReal = new float[cpuMag.Length];
        var gotImag = new float[cpuMag.Length];
        ToPolar(cpuMag, cpuPhase, cpuReal, cpuImag);
        ToPolar(gotMag, gotPhase, gotReal, gotImag);
        NearComplex("stft polar fft=" + fft.ToString(), gotReal, gotImag, cpuReal, cpuImag, 2e-4);

        float[] cpuTime = stft.ReconstructMagnitudePhase(cpu, true);
        magnitude.Upload(cpuMag);
        phase.Upload(cpuPhase);
        using var output = new CudaBuffer<float>(cpuTime.Length);
        CudaSpectral.InverseMagnitudePhase(magnitude, phase, frames, window, hop, WindowType.Hann, fft, output, true);
        var gotTime = new float[cpuTime.Length];
        output.Download(gotTime);
        Near("istft fft=" + fft.ToString(), gotTime, cpuTime, 5e-4);
    }

    static void GriffinCase()
    {
        const int window = 32;
        const int hop = 8;
        const int fft = 32;
        float[] signal = new float[96];
        for (int i = 0; i < signal.Length; i++)
            signal[i] = MathF.Sin(2f * MathF.PI * 2f * i / window);
        var stft = new StftFp32(window, hop, WindowType.Hann, fft);
        var spec = stft.MagnitudePhaseSpectrogram(signal);
        float[] raw = Flatten(spec.Magnitudes);
        var reconstructor = new GriffinLimReconstructorFp32(spec.Magnitudes, stft, power: 1);
        float[] once = reconstructor.Iterate(signal);
        float[] twice = reconstructor.Iterate(once);
        int frames = spec.Magnitudes.Count;
        using var magnitude = new CudaBuffer<float>(raw.Length);
        using var initial = new CudaBuffer<float>(signal.Length);
        using var output = new CudaBuffer<float>(twice.Length);
        magnitude.Upload(raw);
        initial.Upload(signal);
        CudaSpectral.GriffinLim(magnitude, frames, window, hop, WindowType.Hann, fft, 2, output, seed: 1, gain: 16f, squared: false, initial);
        var got = new float[twice.Length];
        output.Download(got);
        Near("griffin", got, twice, 2e-3);
    }

    static void WelchCase(int samplingRate)
    {
        const int window = 32;
        const int hop = 16;
        const int fft = 64;
        float[] signal = new float[200];
        for (int i = 0; i < signal.Length; i++)
            signal[i] = MathF.Sin(2f * MathF.PI * 5f * i / fft);
        float[] cpu = Operation.Welch<float>(signal, window, hop, WindowType.Hann, fft, samplingRate);
        using var input = new CudaBuffer<float>(signal.Length);
        using var destination = new CudaBuffer<float>(cpu.Length);
        input.Upload(signal);
        CudaSpectral.Welch(input, window, hop, WindowType.Hann, fft, destination, samplingRate);
        var got = new float[cpu.Length];
        destination.Download(got);
        Near("welch rate=" + samplingRate.ToString(), got, cpu, 2e-4);
    }

    static void HilbertCase()
    {
        const int n = 64;
        float[] signal = Sine(n, 3);
        var hilbert = new HilbertTransformFp32(n);
        var analytic = hilbert.AnalyticSignal(signal);
        using var input = new CudaBuffer<float>(n);
        using var real = new CudaBuffer<float>(n);
        using var imag = new CudaBuffer<float>(n);
        input.Upload(signal);
        CudaSpectral.Analytic(input, real, imag);
        var gotReal = new float[n];
        var gotImag = new float[n];
        real.Download(gotReal);
        imag.Download(gotImag);
        NearComplex("analytic", gotReal, gotImag, analytic.Real, analytic.Imag, 2e-4);
        using var magnitude = new CudaBuffer<float>(n);
        CudaSpectral.AnalyticMagnitude(input, magnitude);
        var got = new float[n];
        magnitude.Download(got);
        var expect = new float[n];
        for (int i = 0; i < n; i++)
            expect[i] = MathF.Sqrt(analytic.Real[i] * analytic.Real[i] + analytic.Imag[i] * analytic.Imag[i]);
        Near("analytic magnitude", got, expect, 2e-4);
    }

    static void CepstrumCase()
    {
        const int n = 64;
        float[] signal = new float[n];
        for (int i = 0; i < n; i++)
            signal[i] = 0.5f + MathF.Sin(2f * MathF.PI * 4f * i / n);
        var cepstrum = new CepstralTransformFp32(n, n);
        var cpu = new float[n];
        cepstrum.RealCepstrum(signal, cpu, true);
        using var input = new CudaBuffer<float>(n);
        using var output = new CudaBuffer<float>(n);
        input.Upload(signal);
        CudaSpectral.RealCepstrum(input, output, true);
        var got = new float[n];
        output.Download(got);
        Near("cepstrum", got, cpu, 3e-2);
    }

    static void ConvolveCase()
    {
        float[] left = { 1f, 2f, 3f, 4f };
        float[] right = { 1f, -1f, 0.5f };
        float[] cpu = DirectConvolve(left, right);
        using var a = new CudaBuffer<float>(left.Length);
        using var b = new CudaBuffer<float>(right.Length);
        using var output = new CudaBuffer<float>(cpu.Length);
        a.Upload(left);
        b.Upload(right);
        CudaSpectral.Convolve(a, b, output);
        var got = new float[cpu.Length];
        output.Download(got);
        Near("convolve", got, cpu, 1e-5);
    }

    static void CorrelateCase()
    {
        float[] left = { 1f, 2f, 3f, 4f };
        float[] right = { 1f, -1f, 0.5f };
        float[] cpu = DirectConvolve(left, Reversed(right));
        using var a = new CudaBuffer<float>(left.Length);
        using var b = new CudaBuffer<float>(right.Length);
        using var output = new CudaBuffer<float>(cpu.Length);
        a.Upload(left);
        b.Upload(right);
        CudaSpectral.CrossCorrelate(a, b, output);
        var got = new float[cpu.Length];
        output.Download(got);
        Near("correlate", got, cpu, 1e-5);
    }

    static float[] DirectConvolve(float[] a, float[] b)
    {
        var conv = new float[a.Length + b.Length - 1];
        for (int n = 0; n < conv.Length; n++)
        {
            for (int k = 0; k < b.Length; k++)
            {
                if (n >= k && n - k < a.Length)
                    conv[n] += a[n - k] * b[k];
            }
        }

        return conv;
    }

    static float[] Reversed(float[] values)
    {
        var reversed = new float[values.Length];
        for (int i = 0; i < values.Length; i++)
            reversed[i] = values[values.Length - 1 - i];
        return reversed;
    }

    static float[] Flatten(List<float[]> rows)
    {
        int bins = rows[0].Length;
        var all = new float[rows.Count * bins];
        for (int i = 0; i < rows.Count; i++)
            rows[i].CopyTo(all.AsSpan(i * bins));
        return all;
    }

    static void ToPolar(float[] magnitude, float[] phase, float[] real, float[] imag)
    {
        for (int i = 0; i < magnitude.Length; i++)
        {
            real[i] = magnitude[i] * MathF.Cos(phase[i]);
            imag[i] = magnitude[i] * MathF.Sin(phase[i]);
        }
    }

    static void ComplexCase(int n, float[] timeReal, float[] timeImag, string name)
    {
        var cpuReal = (float[])timeReal.Clone();
        var cpuImag = (float[])timeImag.Clone();
        var fft = new FftFp32(n);
        fft.Direct(cpuReal, cpuImag);

        using var real = new CudaBuffer<float>(n);
        using var imag = new CudaBuffer<float>(n);
        real.Upload(timeReal);
        imag.Upload(timeImag);
        CudaFft.ComplexForward(real, imag, n);
        var gotReal = new float[n];
        var gotImag = new float[n];
        real.Download(gotReal);
        imag.Download(gotImag);
        string label = "complex forward n=" + n.ToString() + " " + name;
        NearComplex(label, gotReal, gotImag, cpuReal, cpuImag, Limit(n));
        if (n <= 64)
        {
            Naive(timeReal, timeImag, out float[] naiveReal, out float[] naiveImag, inverse: false);
            NearComplex(label + " naive", gotReal, gotImag, naiveReal, naiveImag, 2e-4);
        }

        CudaFft.ComplexInverse(real, imag, n);
        real.Download(gotReal);
        imag.Download(gotImag);
        NearComplex("complex roundtrip n=" + n.ToString() + " " + name, gotReal, gotImag, timeReal, timeImag, Limit(n));

        fft.InverseNorm(cpuReal, cpuImag);
        real.Upload(timeReal);
        imag.Upload(timeImag);
        CudaFft.ComplexForward(real, imag, n);
        CudaFft.ComplexInverse(real, imag, n);
        real.Download(gotReal);
        imag.Download(gotImag);
        // Two independent float32 round trips, so the difference budget is twice one transform.
        NearComplex("complex inverse vs FftFp32 n=" + n.ToString() + " " + name, gotReal, gotImag, cpuReal, cpuImag, Limit(n) * 2);
    }

    static void RealCase(int n, float[] time, string name)
    {
        int spectrum = n / 2 + 1;
        var expectReal = new float[spectrum];
        var expectImag = new float[spectrum];
        if (n == 1)
        {
            expectReal[0] = time[0];
        }
        else
        {
            var cpu = new RealFftFp32(n);
            cpu.Direct(time, expectReal, expectImag);
        }

        using var input = new CudaBuffer<float>(n);
        using var real = new CudaBuffer<float>(spectrum);
        using var imag = new CudaBuffer<float>(spectrum);
        using var output = new CudaBuffer<float>(n);
        input.Upload(time);
        CudaFft.RealForward(input, real, imag, n, 1);
        var kept = new float[n];
        input.Download(kept);
        Exact("real input preserved n=" + n.ToString(), kept, time);
        var gotReal = new float[spectrum];
        var gotImag = new float[spectrum];
        real.Download(gotReal);
        imag.Download(gotImag);
        string label = "real forward n=" + n.ToString() + " " + name;
        NearComplex(label, gotReal, gotImag, expectReal, expectImag, Limit(n));
        if (n <= 64)
        {
            var zeros = new float[n];
            Naive(time, zeros, out float[] fullReal, out float[] fullImag, inverse: false);
            var naiveReal = new float[spectrum];
            var naiveImag = new float[spectrum];
            fullReal.AsSpan(0, spectrum).CopyTo(naiveReal);
            fullImag.AsSpan(0, spectrum).CopyTo(naiveImag);
            naiveImag[0] = 0;
            naiveImag[^1] = 0;
            NearComplex(label + " naive", gotReal, gotImag, naiveReal, naiveImag, 2e-4);
        }

        var spectrumReal = (float[])gotReal.Clone();
        var spectrumImag = (float[])gotImag.Clone();
        CudaFft.RealInverse(real, imag, output, n, 1);
        real.Download(gotReal);
        imag.Download(gotImag);
        Exact("real spectrum preserved re n=" + n.ToString(), gotReal, spectrumReal);
        Exact("real spectrum preserved im n=" + n.ToString(), gotImag, spectrumImag);
        var back = new float[n];
        output.Download(back);
        Near("real roundtrip n=" + n.ToString() + " " + name, back, time, Limit(n));

        if (n > 1)
        {
            var cpu = new RealFftFp32(n);
            var cpuOut = new float[n];
            cpu.InverseNorm(expectReal, expectImag, cpuOut);
            Near("real inverse vs RealFftFp32 n=" + n.ToString() + " " + name, back, cpuOut, Limit(n));
        }
    }

    static void BatchComplex(int n, int batch)
    {
        var real = new float[n * batch];
        var imag = new float[n * batch];
        for (int row = 0; row < batch; row++)
        {
            float[] rowReal = Random(n, 10 + row);
            float[] rowImag = Random(n, 100 + row);
            rowReal.CopyTo(real.AsSpan(row * n));
            rowImag.CopyTo(imag.AsSpan(row * n));
        }

        using var re = new CudaBuffer<float>(real.Length);
        using var im = new CudaBuffer<float>(imag.Length);
        re.Upload(real);
        im.Upload(imag);
        CudaFft.ComplexForward(re, im, n, batch);
        var gotReal = new float[real.Length];
        var gotImag = new float[imag.Length];
        re.Download(gotReal);
        im.Download(gotImag);
        var fft = new FftFp32(n);
        for (int row = 0; row < batch; row++)
        {
            var cpuReal = real.AsSpan(row * n, n).ToArray();
            var cpuImag = imag.AsSpan(row * n, n).ToArray();
            fft.Direct(cpuReal, cpuImag);
            NearComplex("batch complex row " + row.ToString(), gotReal.AsSpan(row * n, n), gotImag.AsSpan(row * n, n), cpuReal, cpuImag, Limit(n));
        }
    }

    static void BatchReal(int n, int batch)
    {
        var time = new float[n * batch];
        for (int row = 0; row < batch; row++)
            Random(n, 20 + row).CopyTo(time.AsSpan(row * n));
        int spectrum = n / 2 + 1;
        using var input = new CudaBuffer<float>(time.Length);
        using var real = new CudaBuffer<float>(spectrum * batch);
        using var imag = new CudaBuffer<float>(spectrum * batch);
        using var output = new CudaBuffer<float>(time.Length);
        input.Upload(time);
        CudaFft.RealForward(input, real, imag, n, batch);
        var gotReal = new float[spectrum * batch];
        var gotImag = new float[spectrum * batch];
        real.Download(gotReal);
        imag.Download(gotImag);
        var cpu = new RealFftFp32(n);
        var cpuReal = new float[spectrum];
        var cpuImag = new float[spectrum];
        for (int row = 0; row < batch; row++)
        {
            cpu.Direct(time.AsSpan(row * n, n), cpuReal, cpuImag);
            NearComplex("batch real row " + row.ToString(), gotReal.AsSpan(row * spectrum, spectrum), gotImag.AsSpan(row * spectrum, spectrum), cpuReal, cpuImag, Limit(n));
        }

        CudaFft.RealInverse(real, imag, output, n, batch);
        var back = new float[time.Length];
        output.Download(back);
        Near("batch real roundtrip", back, time, Limit(n));
    }

    static void Parseval(int n)
    {
        float[] time = Random(n, 7);
        var zeros = new float[n];
        using var real = new CudaBuffer<float>(n);
        using var imag = new CudaBuffer<float>(n);
        real.Upload(time);
        imag.Upload(zeros);
        CudaFft.ComplexForward(real, imag, n);
        var re = new float[n];
        var im = new float[n];
        real.Download(re);
        imag.Download(im);
        double timeEnergy = 0, freqEnergy = 0;
        for (int i = 0; i < n; i++)
        {
            timeEnergy += (double)time[i] * time[i];
            freqEnergy += (double)re[i] * re[i] + (double)im[i] * im[i];
        }
        double rel = Math.Abs(freqEnergy - n * timeEnergy) / (n * timeEnergy);
        if (rel > 1e-4)
            Fail("parseval rel " + rel.ToString("E3"));
        else
            _checked++;
    }

    static void Naive(float[] real, float[] imag, out float[] outReal, out float[] outImag, bool inverse)
    {
        int n = real.Length;
        outReal = new float[n];
        outImag = new float[n];
        double sign = inverse ? 1.0 : -1.0;
        for (int k = 0; k < n; k++)
        {
            double sumReal = 0, sumImag = 0;
            for (int t = 0; t < n; t++)
            {
                double angle = sign * 2.0 * Math.PI * k * t / n;
                double cosine = Math.Cos(angle);
                double sine = Math.Sin(angle);
                sumReal += real[t] * cosine - imag[t] * sine;
                sumImag += real[t] * sine + imag[t] * cosine;
            }
            if (inverse)
            {
                sumReal /= n;
                sumImag /= n;
            }
            outReal[k] = (float)sumReal;
            outImag[k] = (float)sumImag;
        }
    }

    static double Limit(int n) => n <= 4096 ? 1e-4 : n < 65536 ? 2e-4 : 1e-3;

    static float[] Zeros(int n) => new float[n];
    static float[] Impulse(int n) { var x = new float[n]; x[0] = 1f; return x; }
    static float[] Constant(int n, float value) { var x = new float[n]; Array.Fill(x, value); return x; }
    static float[] Alternate(int n) { var x = new float[n]; for (int i = 0; i < n; i++) x[i] = (i & 1) == 0 ? 1f : -1f; return x; }
    static float[] Ramp(int n) { var x = new float[n]; for (int i = 0; i < n; i++) x[i] = i + 1; return x; }
    static float[] Sine(int n, int cycles) { var x = new float[n]; for (int i = 0; i < n; i++) x[i] = MathF.Sin(2f * MathF.PI * cycles * i / n); return x; }
    static float[] Random(int n, int seed)
    {
        var random = new Random(seed);
        var x = new float[n];
        for (int i = 0; i < n; i++)
            x[i] = (float)(random.NextDouble() * 2 - 1);
        return x;
    }

    static void Near(string label, ReadOnlySpan<float> got, ReadOnlySpan<float> expect, double relLimit)
        => Score(label, got, default, expect, default, relLimit, complex: false);

    static void NearComplex(string label, ReadOnlySpan<float> gotReal, ReadOnlySpan<float> gotImag,
        ReadOnlySpan<float> expectReal, ReadOnlySpan<float> expectImag, double relLimit)
        => Score(label, gotReal, gotImag, expectReal, expectImag, relLimit, complex: true);

    static void Score(string label, ReadOnlySpan<float> gotReal, ReadOnlySpan<float> gotImag,
        ReadOnlySpan<float> expectReal, ReadOnlySpan<float> expectImag, double relLimit, bool complex)
    {
        _checked++;
        double num = 0, den = 0, max = 0;
        int at = 0;
        float gotAt = 0, expectAt = 0;
        string part = "re";
        Accumulate(gotReal, expectReal, "re");
        if (complex)
            Accumulate(gotImag, expectImag, "im");
        double rel = den == 0 ? Math.Sqrt(num) : Math.Sqrt(num / den);
        if (rel > _worst)
            _worst = rel;
        if (rel > relLimit)
            Fail(label + " " + part + " rel=" + rel.ToString("E3") + " maxAbs=" + max.ToString("E3") + " at " + at.ToString()
                + " got=" + gotAt.ToString() + " expect=" + expectAt.ToString());

        void Accumulate(ReadOnlySpan<float> got, ReadOnlySpan<float> expect, string name)
        {
            for (int i = 0; i < got.Length; i++)
            {
                double delta = got[i] - (double)expect[i];
                double abs = Math.Abs(delta);
                if (abs > max)
                {
                    max = abs;
                    at = i;
                    part = name;
                    gotAt = got[i];
                    expectAt = expect[i];
                }
                num += delta * delta;
                den += (double)expect[i] * expect[i];
            }
        }
    }

    static void CloseSpan(string label, float[] got, float[] expect, double absLimit, double relLimit)
    {
        for (int i = 0; i < got.Length; i++)
            Close(label + "[" + i.ToString() + "]", got[i], expect[i], absLimit, relLimit);
    }

    static void Close(string label, float got, float expect, double absLimit, double relLimit)
    {
        _checked++;
        double abs = Math.Abs(got - expect);
        double rel = Math.Abs(expect) < 1e-8 ? abs : abs / Math.Abs(expect);
        if (abs > absLimit && rel > relLimit)
            Fail(label + " got=" + got.ToString() + " expect=" + expect.ToString() + " abs=" + abs.ToString("E3"));
    }

    static void Exact(string label, float[] got, float[] expect)
    {
        _checked++;
        for (int i = 0; i < got.Length; i++)
        {
            if (got[i] != expect[i])
            {
                Fail(label + " [" + i.ToString() + "] got " + got[i].ToString() + " expect " + expect[i].ToString());
                return;
            }
        }
    }

    static void Throws<T>(string label, Action action) where T : Exception
    {
        _checked++;
        try
        {
            action();
            Fail(label + " did not throw");
        }
        catch (T)
        {
        }
        catch (Exception ex)
        {
            Fail(label + " threw " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    static void Fail(string message)
    {
        _failureCount++;
        if (Failures.Count < 24)
            Failures.Add(message);
    }

    static void Report()
    {
        Console.WriteLine("checked " + _checked.ToString() + ", failures " + _failureCount.ToString() + ", worst relative L2 " + _worst.ToString("E3"));
        if (_failureCount == 0)
        {
            Console.WriteLine("PASS");
            return;
        }

        foreach (string failure in Failures)
            Console.WriteLine("FAIL " + failure);
        if (_failureCount > Failures.Count)
            Console.WriteLine("... " + (_failureCount - Failures.Count).ToString() + " more");
        throw new InvalidOperationException(_failureCount.ToString() + " CUDA checks failed. First: " + Failures[0]);
    }
}
