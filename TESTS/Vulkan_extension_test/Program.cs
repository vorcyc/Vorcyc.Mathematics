using System.Diagnostics;
using Vorcyc.Mathematics.Extensions.Vulkan;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

VulkanExtensionTest.Go();

static class VulkanExtensionTest
{
    static readonly List<string> _failures = new();
    static int _checked;
    static double _worst;

    public static void Go()
    {
        if (Environment.GetEnvironmentVariable("VORCYC_VULKAN_DISABLE") == "1")
        {
            if (VulkanDevice.IsAvailable)
                throw new InvalidOperationException("VORCYC_VULKAN_DISABLE did not hide the device.");
            Console.WriteLine("SKIP " + (VulkanDevice.UnavailableReason ?? "Vulkan is disabled"));
            return;
        }

        Arguments();
        ExerciseDisabled();
        if (!VulkanDevice.IsAvailable)
        {
            Console.WriteLine("SKIP " + (VulkanDevice.UnavailableReason ?? "no Vulkan device"));
            return;
        }

        Console.WriteLine(VulkanDevice.Info);
        Console.WriteLine("eligible " + VulkanDevice.EligibleCount.ToString());
        Buffers();
        Operations();
        Transforms();
        Identity();
        Filters();
        Spectral();
        Cosine();
        Estimators();
        Wide();
        Throws<InvalidOperationException>("device locked", () => VulkanDevice.UseDevice(0));
        if (_failures.Count > 0)
        {
            foreach (string failure in _failures)
                Console.WriteLine("FAIL " + failure);
            throw new InvalidOperationException(_failures.Count.ToString() + " checks failed.");
        }

        Console.WriteLine("PASS " + _checked.ToString() + " checks, worst relative " + _worst.ToString("G4"));
    }

static void Arguments()
{
    Throws<ArgumentOutOfRangeException>("length", () => new VulkanBuffer<float>(0));
    Throws<ArgumentOutOfRangeException>("pow2", () => VulkanFft.ComplexForward<float>(null!, null!, 6));
    Throws<ArgumentOutOfRangeException>("n0", () => VulkanFft.ComplexForward<float>(null!, null!, 0));
    Throws<ArgumentOutOfRangeException>("batch0", () => VulkanFft.ComplexForward<float>(null!, null!, 4, 0));
    Throws<ArgumentNullException>("null fft", () => VulkanFft.ComplexForward<float>(null!, null!, 4));
    Throws<ArgumentNullException>("null scale", () => VulkanOps.Scale<float>(null!, null!, 2f));
    Throws<ArgumentOutOfRangeException>("frame", () => VulkanOps.Unfold<float>(null!, null!, null!, 0, 1, 1));
    Throws<ArgumentNullException>("null fir", () => VulkanFir.Direct<float>(null!, null!, null!));
    Throws<ArgumentOutOfRangeException>("empty kernel", () => VulkanFir.OverlapAdd(ReadOnlySpan<float>.Empty, 16));
    Throws<NotSupportedException>("int buffer", () => new VulkanBuffer<int>(4));
    Throws<ArgumentOutOfRangeException>("device index", () => VulkanDevice.UseDevice(-1));
}

static void ExerciseDisabled()
{
    string host = Environment.ProcessPath!;
    var start = new ProcessStartInfo(host)
    {
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        WorkingDirectory = Environment.CurrentDirectory
    };
    bool dotnetHost = Path.GetFileName(host).StartsWith("dotnet", StringComparison.OrdinalIgnoreCase);
    foreach (string arg in Environment.GetCommandLineArgs().Skip(dotnetHost ? 0 : 1))
        start.ArgumentList.Add(arg);
    start.Environment["VORCYC_VULKAN_DISABLE"] = "1";
    using var process = Process.Start(start);
    if (process is null)
    {
        Fail("disabled process did not start");
        return;
    }

    string output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0 || !output.Contains("SKIP", StringComparison.Ordinal))
        Fail("disabled exit=" + process.ExitCode.ToString() + " output=" + output);
}

static void Buffers()
{
    using var buffer = new VulkanBuffer<float>(8);
    buffer.Clear();
    buffer.Upload(new float[] { 1f, 2f, 3f }, 2);
    var all = new float[8];
    buffer.Download(all);
    Exact("offset upload", all, [0, 0, 1, 2, 3, 0, 0, 0]);
    buffer.Clear();
    buffer.Download(all);
    Exact("clear", all, new float[8]);
}

static void Operations()
{
    float[] left = [1f, -2f, 3f, 4f];
    float[] right = [5f, 6f, -7f, 0.5f];
    using var a = Upload(left);
    using var b = Upload(right);
    using var c = new VulkanBuffer<float>(4);
    VulkanOps.Scale(a, c, -2f);
    Exact("scale", Download(c), [-2f, 4f, -6f, -8f]);
    VulkanOps.Scale(a, a, 3f);
    Exact("scale in place", Download(a), [3f, -6f, 9f, 12f]);
    VulkanOps.Scale(a, a, 1f / 3f);
    VulkanOps.Multiply(a, b, c);
    Exact("mul", Download(c), [5f, -12f, -21f, 2f]);

    using var ar = Upload([1f, 2f]);
    using var ai = Upload([3f, -4f]);
    using var br = Upload([5f, 6f]);
    using var bi = Upload([-7f, 8f]);
    using var dr = new VulkanBuffer<float>(2);
    using var di = new VulkanBuffer<float>(2);
    VulkanOps.ComplexMultiply(ar, ai, br, bi, dr, di);
    Exact("complex mul", Download(dr), [1f * 5f - 3f * -7f, 2f * 6f - -4f * 8f]);
    Exact("complex mul imag", Download(di), [1f * -7f + 3f * 5f, 2f * 8f + -4f * 6f]);

    VulkanOps.Magnitude(ar, ai, dr);
    Exact("magnitude", Download(dr), [MathF.Sqrt(1 + 9), MathF.Sqrt(4 + 16)]);
    VulkanOps.Power(ar, ai, dr);
    Exact("power", Download(dr), [10f, 20f]);

    var ramp = new float[100];
    for (int i = 0; i < ramp.Length; i++)
        ramp[i] = i + 1;
    using var series = Upload(ramp);
    Exact("sum", VulkanOps.Sum(series), 5050f);
    Exact("max", VulkanOps.Max(series), 100f);
    using var negative = Upload([-4f, -1f, -9f]);
    Exact("max negative", VulkanOps.Max(negative), -1f);

    float[] matrix = [1, 2, 3, 4, 5, 6];
    using var rows = Upload(matrix);
    using var columns = new VulkanBuffer<float>(3);
    VulkanOps.SumColumns(rows, columns, 2, 3);
    Exact("columns", Download(columns), [5f, 7f, 9f]);

    using var signal = Upload([1, 2, 3, 4, 5, 6]);
    using var window = Upload([1f, 0.5f, 2f]);
    using var frames = new VulkanBuffer<float>(6);
    VulkanOps.Unfold(signal, frames, window, 3, 2, 2);
    Exact("unfold", Download(frames), [1f, 1f, 6f, 3f, 2f, 10f]);
    using var added = new VulkanBuffer<float>(5);
    added.Clear();
    VulkanOps.OverlapAdd(frames, added, 3, 2, 2);
    Exact("overlap add", Download(added), [1f, 1f, 9f, 2f, 10f]);
}

static void Transforms()
{
    int[] lengths = [1, 2, 4, 8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192, 16384, 65536, 1 << 18];
    foreach (int n in lengths)
        ComplexCase(n, 1);
    ComplexCase(128, 3);
    ComplexCase(4096, 2);
    RealCase(1, 1);
    foreach (int n in new[] { 2, 8, 256, 1024, 4096, 65536 })
        RealCase(n, 1);
    RealCase(256, 3);
}

static void ComplexCase(int n, int batch)
{
    int count = n * batch;
    var real = new float[count];
    var imag = new float[count];
    var expectReal = new float[count];
    var expectImag = new float[count];
    var cpu = new FftFp32(n);
    for (int row = 0; row < batch; row++)
    {
        for (int i = 0; i < n; i++)
        {
            real[row * n + i] = MathF.Sin(0.17f * i + row);
            imag[row * n + i] = MathF.Cos(0.11f * i - row);
        }

        cpu.Direct(
            real.AsSpan(row * n, n),
            imag.AsSpan(row * n, n),
            expectReal.AsSpan(row * n, n),
            expectImag.AsSpan(row * n, n));
    }

    using var deviceReal = Upload(real);
    using var deviceImag = Upload(imag);
    VulkanFft.ComplexForward(deviceReal, deviceImag, n, batch);
    Close("complex " + n.ToString() + "x" + batch.ToString(), Download(deviceReal), expectReal, Download(deviceImag), expectImag, n);
    VulkanFft.ComplexInverse(deviceReal, deviceImag, n, batch);
    Close("inverse " + n.ToString() + "x" + batch.ToString(), Download(deviceReal), real, Download(deviceImag), imag, n);
}

static void RealCase(int n, int batch)
{
    int full = n * batch;
    int spectrum = (n / 2 + 1) * batch;
    var input = new float[full];
    var expectReal = new float[spectrum];
    var expectImag = new float[spectrum];
    var round = new float[full];
    var cpu = new RealFftFp32(n);
    for (int row = 0; row < batch; row++)
    {
        for (int i = 0; i < n; i++)
            input[row * n + i] = MathF.Sin(0.13f * i + 0.4f * row) + 0.25f * i;
        int bins = n / 2 + 1;
        cpu.Direct(input.AsSpan(row * n, n), expectReal.AsSpan(row * bins, bins), expectImag.AsSpan(row * bins, bins));
        cpu.InverseNorm(expectReal.AsSpan(row * bins, bins), expectImag.AsSpan(row * bins, bins), round.AsSpan(row * n, n));
    }

    using var deviceInput = Upload(input);
    using var deviceReal = new VulkanBuffer<float>(spectrum);
    using var deviceImag = new VulkanBuffer<float>(spectrum);
    using var deviceOut = new VulkanBuffer<float>(full);
    VulkanFft.RealForward(deviceInput, deviceReal, deviceImag, n, batch);
    Close("real " + n.ToString() + "x" + batch.ToString(), Download(deviceReal), expectReal, Download(deviceImag), expectImag, n);
    VulkanFft.RealInverse(deviceReal, deviceImag, deviceOut, n, batch);
    Close("real inverse " + n.ToString() + "x" + batch.ToString(), Download(deviceOut), round, new float[full], new float[full], n);
}

static void Identity()
{
    const int n = 256;
    var real = new float[n];
    var imag = new float[n];
    real[0] = 1f;
    using var deviceReal = Upload(real);
    using var deviceImag = Upload(imag);
    VulkanFft.ComplexForward(deviceReal, deviceImag, n);
    var gotReal = Download(deviceReal);
    var gotImag = Download(deviceImag);
    var ones = new float[n];
    Array.Fill(ones, 1f);
    Close("impulse forward", gotReal, ones, gotImag, imag, n);

    Array.Fill(real, 1f);
    Array.Clear(imag);
    deviceReal.Upload(real);
    deviceImag.Upload(imag);
    VulkanFft.ComplexForward(deviceReal, deviceImag, n);
    gotReal = Download(deviceReal);
    gotImag = Download(deviceImag);
    var dcReal = new float[n];
    var dcImag = new float[n];
    dcReal[0] = n;
    Close("dc forward", gotReal, dcReal, gotImag, dcImag, n);

    for (int i = 0; i < n; i++)
    {
        double angle = 2.0 * Math.PI * 3 * i / n;
        real[i] = (float)Math.Cos(angle);
        imag[i] = (float)Math.Sin(angle);
    }

    deviceReal.Upload(real);
    deviceImag.Upload(imag);
    VulkanFft.ComplexForward(deviceReal, deviceImag, n);
    gotReal = Download(deviceReal);
    gotImag = Download(deviceImag);
    var toneReal = new float[n];
    var toneImag = new float[n];
    toneReal[3] = n;
    Close("tone bin 3", gotReal, toneReal, gotImag, toneImag, n);
}

static void Filters()
{
    float[] kernel = [0.25f, 0.5f, 0.25f, -0.1f];
    float[] signal = new float[200];
    for (int i = 0; i < signal.Length; i++)
        signal[i] = MathF.Sin(0.07f * i);
    float[] expect = new FirFilter<float>(kernel).ApplyDifferenceEquation(signal);
    using var deviceSignal = Upload(signal);
    using var deviceKernel = Upload(kernel);
    using var direct = new VulkanBuffer<float>(expect.Length);
    VulkanFir.Direct(deviceSignal, deviceKernel, direct);
    Close("direct fir", Download(direct), expect, new float[expect.Length], new float[expect.Length], expect.Length);

    foreach (bool save in new[] { false, true })
    {
        using var convolver = save ? VulkanFir.OverlapSave(kernel, 30) : VulkanFir.OverlapAdd(kernel, 30);
        using var output = new VulkanBuffer<float>(expect.Length);
        convolver.Apply(deviceSignal, output);
        Close((save ? "ols " : "ola ") + convolver.FftSize.ToString(), Download(output), expect, new float[expect.Length], new float[expect.Length], expect.Length);

        using var stream = save ? VulkanFir.OverlapSave(kernel, 30) : VulkanFir.OverlapAdd(kernel, 30);
        int hops = signal.Length / stream.HopSize * stream.HopSize;
        using var chunk = new VulkanBuffer<float>(hops);
        chunk.Upload(signal.AsSpan(0, hops));
        using var streamed = new VulkanBuffer<float>(hops);
        stream.Process(chunk, streamed);
        Close((save ? "ols process " : "ola process ") + hops.ToString(), Download(streamed), expect.AsSpan(0, hops).ToArray(), new float[hops], new float[hops], hops);
    }
}

static VulkanBuffer<float> Upload(ReadOnlySpan<float> values)
{
    var buffer = new VulkanBuffer<float>(values.Length);
    buffer.Upload(values);
    return buffer;
}

static float[] Download(VulkanBuffer<float> buffer)
{
    var values = new float[buffer.Length];
    buffer.Download(values);
    return values;
}

static void Exact(string name, float actual, float expect)
{
    _checked++;
    float delta = MathF.Abs(actual - expect);
    if (delta <= 1e-4f)
        return;
    Fail(name + " got " + actual.ToString("G6") + " expected " + expect.ToString("G6"));
}

static void Exact(string name, float[] actual, float[] expect)
{
    _checked++;
    for (int i = 0; i < expect.Length; i++)
    {
        float delta = MathF.Abs(actual[i] - expect[i]);
        float scale = MathF.Max(1f, MathF.Abs(expect[i]));
        if (delta > 1e-4f * scale)
        {
            Fail(name + "[" + i.ToString() + "] got " + actual[i].ToString("G6") + " expected " + expect[i].ToString("G6"));
            return;
        }
    }
}

static void Close(string name, float[] gotReal, float[] expectReal, float[] gotImag, float[] expectImag, int n)
{
    _checked++;
    double error = 0;
    double energy = 0;
    for (int i = 0; i < expectReal.Length; i++)
    {
        double real = gotReal[i] - expectReal[i];
        double imag = gotImag[i] - expectImag[i];
        error += real * real + imag * imag;
        energy += (double)expectReal[i] * expectReal[i] + (double)expectImag[i] * expectImag[i];
    }

    double relative = Math.Sqrt(error) / Math.Max(Math.Sqrt(energy), 1e-20);
    if (relative > _worst)
        _worst = relative;
    double tolerance = n <= 4096 ? 1e-4 : n < 65536 ? 2e-4 : 1e-3;
    if (relative > tolerance)
        Fail(name + " relative " + relative.ToString("G4"));
}

static void Throws<T>(string name, Action action) where T : Exception
{
    _checked++;
    try
    {
        action();
        Fail(name + " did not throw");
    }
    catch (T)
    {
    }
    catch (Exception ex)
    {
        Fail(name + " threw " + ex.GetType().Name);
    }
}

static void Spectral()
{
    float[] values = [0.2f, 1.5f, -0.4f, 0.05f];
    using (var source = Upload(values))
    using (var destination = new VulkanBuffer<float>(values.Length))
    {
        VulkanOps.Log(source, destination, 1e-3f);
        var logged = new float[values.Length];
        for (int i = 0; i < values.Length; i++)
            logged[i] = MathF.Log(MathF.Max(values[i], 1e-3f));
        Exact("log", Download(destination), logged);

        VulkanOps.Sin(source, destination);
        for (int i = 0; i < values.Length; i++)
            logged[i] = MathF.Sin(values[i]);
        Exact("sin", Download(destination), logged);

        VulkanOps.Cos(source, destination);
        for (int i = 0; i < values.Length; i++)
            logged[i] = MathF.Cos(values[i]);
        Exact("cos", Download(destination), logged);

        var phase = new float[values.Length];
        for (int i = 0; i < values.Length; i++)
            phase[i] = MathF.Atan2(values[i], 0.3f * (i + 1));
        using var axis = Upload(new[] { 0.3f, 0.6f, 0.9f, 1.2f });
        VulkanOps.Atan2(source, axis, destination);
        Exact("atan2", Download(destination), phase);

        using var real = new VulkanBuffer<float>(values.Length);
        using var imag = new VulkanBuffer<float>(values.Length);
        VulkanOps.Polar(source, destination, real, imag);
        var polarReal = new float[values.Length];
        var polarImag = new float[values.Length];
        float[] angleValues = Download(destination);
        for (int i = 0; i < values.Length; i++)
        {
            polarReal[i] = values[i] * MathF.Cos(angleValues[i]);
            polarImag[i] = values[i] * MathF.Sin(angleValues[i]);
        }

        Close("polar", Download(real), polarReal, Download(imag), polarImag, values.Length);
        using var mask = Upload(new[] { 2f, -1f, 0.5f, 4f });
        VulkanOps.MultiplyReal(real, imag, mask, real, imag);
        for (int i = 0; i < values.Length; i++)
        {
            polarReal[i] *= new[] { 2f, -1f, 0.5f, 4f }[i];
            polarImag[i] *= new[] { 2f, -1f, 0.5f, 4f }[i];
        }

        Close("mul real", Download(real), polarReal, Download(imag), polarImag, values.Length);
        VulkanOps.RandomPhase(destination, 17);
        var hashed = new float[values.Length];
        for (int i = 0; i < hashed.Length; i++)
            hashed[i] = HashPhase(i, 17);
        Exact("random phase", Download(destination), hashed);
    }

    Throws<ArgumentOutOfRangeException>("log floor", () =>
    {
        using var source = new VulkanBuffer<float>(2);
        VulkanOps.Log(source, source, -1f);
    });

    const int window = 32;
    const int hop = 16;
    const int fft = 32;
    float[] signal = new float[80];
    for (int i = 0; i < signal.Length; i++)
        signal[i] = 0.4f * MathF.Sin(0.2f * i) + 0.05f * ((i % 5) - 2);
    var stft = new StftFp32(window, hop, WindowType.Hann, fft);
    var spectrogram = stft.MagnitudePhaseSpectrogram(signal);
    int frames = spectrogram.Magnitudes.Count;
    int bins = fft / 2 + 1;
    float[] expectMag = Flatten(spectrogram.Magnitudes);
    float[] expectPhase = Flatten(spectrogram.Phases);
    using var audio = Upload(signal);
    using var magnitude = new VulkanBuffer<float>(frames * bins);
    using var angles = new VulkanBuffer<float>(frames * bins);
    VulkanSpectral.MagnitudePhase(audio, window, hop, WindowType.Hann, fft, magnitude, angles);
    Close("stft magnitude", Download(magnitude), expectMag, Download(angles), expectPhase, fft);

    float[] restored = stft.ReconstructMagnitudePhase(spectrogram, true);
    int inverseLength = VulkanSpectral.InverseLength(frames, hop, window);
    using var rebuilt = new VulkanBuffer<float>(inverseLength);
    VulkanSpectral.InverseMagnitudePhase(magnitude, angles, frames, window, hop, WindowType.Hann, fft, rebuilt, true);
    int compared = Math.Min(restored.Length, inverseLength);
    Close("istft", Download(rebuilt).AsSpan(0, compared).ToArray(), restored.AsSpan(0, compared).ToArray(), new float[compared], new float[compared], fft);

    var magnitudes = new List<float[]>(frames);
    for (int frame = 0; frame < frames; frame++)
        magnitudes.Add((float[])spectrogram.Magnitudes[frame].Clone());
    using var magCopy = Upload(Flatten(magnitudes));
    using var seed = Upload(signal);
    using var griffin = new VulkanBuffer<float>(inverseLength);
    VulkanSpectral.GriffinLim(magCopy, frames, window, hop, WindowType.Hann, fft, 2, griffin, seed: 3, gain: 16f, squared: false, seed);
    var reconstructor = new GriffinLimReconstructorFp32(magnitudes, stft, 1);
    float[] cpuGriffin = signal;
    cpuGriffin = reconstructor.Iterate(cpuGriffin);
    cpuGriffin = reconstructor.Iterate(cpuGriffin);
    int griffinCount = Math.Min(cpuGriffin.Length, inverseLength);
    Loose("griffin", Download(griffin).AsSpan(0, griffinCount).ToArray(), cpuGriffin.AsSpan(0, griffinCount).ToArray(), 5e-3);

    float[] welch = Operation.Welch<float>(signal, window, hop, WindowType.Hann, fft);
    using var periodogram = new VulkanBuffer<float>(welch.Length);
    VulkanSpectral.Welch(audio, window, hop, WindowType.Hann, fft, periodogram);
    Loose("welch", Download(periodogram), welch, 2e-4);

    float[] other = new float[signal.Length];
    for (int i = 0; i < other.Length; i++)
        other[i] = 0.3f * MathF.Cos(0.11f * i);
    using var second = Upload(other);
    Complex<float>[] cpsd = Operation.Cpsd<float>(signal, other, window, hop, WindowType.Hann, fft);
    using var crossReal = new VulkanBuffer<float>(cpsd.Length);
    using var crossImag = new VulkanBuffer<float>(cpsd.Length);
    VulkanSpectral.Cpsd(audio, second, crossReal, crossImag, window, hop, WindowType.Hann, fft);
    var cpsdReal = new float[cpsd.Length];
    var cpsdImag = new float[cpsd.Length];
    for (int i = 0; i < cpsd.Length; i++)
    {
        cpsdReal[i] = cpsd[i].Real;
        cpsdImag[i] = cpsd[i].Imaginary;
    }

    Loose("cpsd", Download(crossReal), cpsdReal, 2e-4);
    Loose("cpsd imag", Download(crossImag), cpsdImag, 2e-4);
    float[] coherence = Operation.Mscohere<float>(signal, other, window, hop, WindowType.Hann, fft);
    using var cohere = new VulkanBuffer<float>(coherence.Length);
    VulkanSpectral.Mscohere(audio, second, cohere, window, hop, WindowType.Hann, fft);
    Loose("coherence", Download(cohere), coherence, 5e-3);
    Complex<float>[] transfer = Operation.TfEstimate<float>(signal, other, window, hop, WindowType.Hann, fft);
    using var transferReal = new VulkanBuffer<float>(transfer.Length);
    using var transferImag = new VulkanBuffer<float>(transfer.Length);
    VulkanSpectral.TfEstimate(audio, second, transferReal, transferImag, window, hop, WindowType.Hann, fft);
    var tfReal = new float[transfer.Length];
    var tfImag = new float[transfer.Length];
    for (int i = 0; i < transfer.Length; i++)
    {
        tfReal[i] = transfer[i].Real;
        tfImag[i] = transfer[i].Imaginary;
    }

    Loose("transfer", Download(transferReal), tfReal, 2e-4);
    Loose("transfer imag", Download(transferImag), tfImag, 2e-4);

    const int hilbert = 64;
    float[] tone = new float[hilbert];
    for (int i = 0; i < tone.Length; i++)
        tone[i] = 0.15f * (i - 32) / 32f + 0.25f * MathF.Sin(2f * MathF.PI * 3f * i / hilbert);
    var analytic = new float[hilbert];
    var analyticImag = new float[hilbert];
    tone.CopyTo(analytic);
    HilbertTransform<float>.AnalyticSignalInPlace(analytic, analyticImag);
    using var hilbertIn = Upload(tone);
    using var hilbertReal = new VulkanBuffer<float>(hilbert);
    using var hilbertImag = new VulkanBuffer<float>(hilbert);
    VulkanSpectral.Analytic(hilbertIn, hilbertReal, hilbertImag);
    Close("hilbert", Download(hilbertReal), analytic, Download(hilbertImag), analyticImag, hilbert);
    using var envelope = new VulkanBuffer<float>(hilbert);
    VulkanSpectral.AnalyticMagnitude(hilbertIn, envelope);
    var envelopeExpect = new float[hilbert];
    for (int i = 0; i < hilbert; i++)
        envelopeExpect[i] = MathF.Sqrt(analytic[i] * analytic[i] + analyticImag[i] * analyticImag[i]);
    Loose("envelope", Download(envelope), envelopeExpect, 2e-4);

    var cepstrum = new float[hilbert];
    new CepstralTransformFp32(hilbert, hilbert).RealCepstrum(tone, cepstrum);
    using var cepstrumOut = new VulkanBuffer<float>(hilbert);
    VulkanSpectral.RealCepstrum(hilbertIn, cepstrumOut);
    Loose("cepstrum", Download(cepstrumOut), cepstrum, 2e-3);

    float[] left = [1f, 2f, 3f, 0.5f];
    float[] right = [0.25f, -1f, 0.5f];
    float[] convolved = DirectConvolve(left, right);
    using var leftBuffer = Upload(left);
    using var rightBuffer = Upload(right);
    using var convolution = new VulkanBuffer<float>(convolved.Length);
    VulkanSpectral.Convolve(leftBuffer, rightBuffer, convolution);
    Loose("convolve", Download(convolution), convolved, 1e-4);
    float[] correlated = DirectConvolve(left, Reversed(right));
    float[] rightBefore = (float[])right.Clone();
    using var correlation = new VulkanBuffer<float>(correlated.Length);
    VulkanSpectral.CrossCorrelate(leftBuffer, rightBuffer, correlation);
    Loose("correlate", Download(correlation), correlated, 1e-4);
    Exact("correlate keeps input", Download(rightBuffer), rightBefore);

    var bankFrequencies = FilterBanks.MelBands(8, 8000);
    float[][] bank = FilterBanks.Triangular(fft, 8000, bankFrequencies, mapper: Scale.HerzToMel);
    float[] spectrum = new float[bins];
    for (int i = 0; i < spectrum.Length; i++)
        spectrum[i] = 0.05f + 0.2f * MathF.Abs(MathF.Sin(i));
    float[] loggedBands = new float[8];
    FilterBanks.ApplyAndLog10(bank, spectrum, loggedBands);
    var flat = new float[8 * bins];
    for (int filter = 0; filter < 8; filter++)
        bank[filter].CopyTo(flat.AsSpan(filter * bins));
    using var spectrumBuffer = Upload(spectrum);
    using var weightBuffer = Upload(flat);
    using var bands = new VulkanBuffer<float>(8);
    VulkanSpectral.ApplyFilterbank(spectrumBuffer, weightBuffer, bands, bins, 8, VulkanSpectral.FilterbankLog.Log10, float.Epsilon);
    Loose("filterbank", Download(bands), loggedBands, 1e-4);

    float[] mfccSignal = new float[64 + 32 * 3];
    for (int i = 0; i < mfccSignal.Length; i++)
        mfccSignal[i] = 0.2f * MathF.Sin(2f * MathF.PI * 3f * i / 64f);
    var extractor = new MfccExtractorFp32(new MfccOptions
    {
        SamplingRate = 8000,
        FrameSize = 64,
        HopSize = 32,
        FftSize = 64,
        FilterBankSize = 8,
        FeatureCount = 4
    });
    List<float[]> mfccFrames = extractor.ComputeFrom(mfccSignal);
    float[] mfccExpect = Flatten(mfccFrames);
    using var mfccAudio = Upload(mfccSignal);
    using var mfcc = new VulkanBuffer<float>(mfccExpect.Length);
    VulkanSpectral.Mfcc(mfccAudio, mfcc, 64, 32, 64, 8000, 8, 4);
    Loose("mfcc", Download(mfcc), mfccExpect, 2e-3);
    Throws<ArgumentOutOfRangeException>("mfcc filters", () =>
    {
        using var tiny = new VulkanBuffer<float>(64);
        using var output = new VulkanBuffer<float>(8);
        VulkanSpectral.Mfcc(tiny, output, 64, 32, 64, 8000, 513, 4);
    });
}

static void Cosine()
{
    foreach (int n in new[] { 1, 8, 24, 32, 256 })
    {
        float[] input = new float[n];
        for (int i = 0; i < n; i++)
            input[i] = 0.15f * (i + 1) - 0.4f * MathF.Sin(0.3f * i);
        CompareDct(n, input);
    }

    float[] batch = new float[16];
    for (int i = 0; i < batch.Length; i++)
        batch[i] = 0.1f * i - 0.7f;
    CompareDct(8, batch);

    float[] type1 = new float[16];
    for (int i = 0; i < type1.Length; i++)
        type1[i] = MathF.Cos(0.2f * i);
    var dct1 = new Dct1Fp32(16);
    Relative("dct1 16", RunDct(type1, 16, type1.Length, VulkanDct.Dct1), HostRows(type1, 16, 16, dct1.Direct), 2e-4);
    Relative("dct1n 16", RunDct(type1, 16, type1.Length, VulkanDct.Dct1Norm), HostRows(type1, 16, 16, dct1.DirectNorm), 2e-4);
    Relative("idct1 16", RunDct(type1, 16, type1.Length, VulkanDct.Idct1), HostRows(type1, 16, 16, dct1.Inverse), 2e-4);
    Relative("idct1n 16", RunDct(type1, 16, type1.Length, VulkanDct.Idct1Norm), HostRows(type1, 16, 16, dct1.InverseNorm), 2e-4);

    Throws<ArgumentException>("dct 600", () =>
    {
        using var input = new VulkanBuffer<float>(600);
        using var output = new VulkanBuffer<float>(600);
        VulkanDct.Dct2(input, output, 600);
    });
}

static void CompareDct(int n, float[] input)
{
    var dct2 = new Dct2Fp32(n);
    var dct3 = new Dct3Fp32(n);
    var dct4 = new Dct4Fp32(n);
    var mdct = new MdctFp32(n);
    Relative("dct2 " + n, RunDct(input, n, input.Length, VulkanDct.Dct2), HostRows(input, n, n, dct2.Direct), 2e-4);
    Relative("dct2n " + n, RunDct(input, n, input.Length, VulkanDct.Dct2Norm), HostRows(input, n, n, dct2.DirectNorm), 2e-4);
    Relative("idct2 " + n, RunDct(input, n, input.Length, VulkanDct.Idct2), HostRows(input, n, n, dct2.Inverse), 2e-4);
    Relative("idct2n " + n, RunDct(input, n, input.Length, VulkanDct.Idct2Norm), HostRows(input, n, n, dct2.InverseNorm), 2e-4);
    Relative("dct3 " + n, RunDct(input, n, input.Length, VulkanDct.Dct3), HostRows(input, n, n, dct3.Direct), 2e-4);
    Relative("dct3n " + n, RunDct(input, n, input.Length, VulkanDct.Dct3Norm), HostRows(input, n, n, dct3.DirectNorm), 2e-4);
    Relative("idct3 " + n, RunDct(input, n, input.Length, VulkanDct.Idct3), HostRows(input, n, n, dct3.Inverse), 2e-4);
    Relative("idct3n " + n, RunDct(input, n, input.Length, VulkanDct.Idct3Norm), HostRows(input, n, n, dct3.InverseNorm), 2e-4);
    Relative("dct4 " + n, RunDct(input, n, input.Length, VulkanDct.Dct4), HostRows(input, n, n, dct4.Direct), 2e-4);
    Relative("dct4n " + n, RunDct(input, n, input.Length, VulkanDct.Dct4Norm), HostRows(input, n, n, dct4.DirectNorm), 2e-4);
    Relative("idct4 " + n, RunDct(input, n, input.Length, VulkanDct.Idct4), HostRows(input, n, n, dct4.Inverse), 2e-4);
    Relative("idct4n " + n, RunDct(input, n, input.Length, VulkanDct.Idct4Norm), HostRows(input, n, n, dct4.InverseNorm), 2e-4);

    float[] mdctIn = new float[input.Length * 2];
    for (int i = 0; i < mdctIn.Length; i++)
        mdctIn[i] = 0.05f * ((i % 9) - 4);
    Relative("mdct " + n, RunDct(mdctIn, n, input.Length, VulkanDct.Mdct), HostRows(mdctIn, n * 2, n, mdct.Direct), 2e-4);
    Relative("mdctn " + n, RunDct(mdctIn, n, input.Length, VulkanDct.MdctNorm), HostRows(mdctIn, n * 2, n, mdct.DirectNorm), 2e-4);
    float[] spectrum = RunDct(mdctIn, n, input.Length, VulkanDct.Mdct);
    Relative("imdct " + n, RunDct(spectrum, n, mdctIn.Length, VulkanDct.Imdct), HostRows(spectrum, n, n * 2, mdct.Inverse), 2e-4);
    Relative("imdctn " + n, RunDct(spectrum, n, mdctIn.Length, VulkanDct.ImdctNorm), HostRows(spectrum, n, n * 2, mdct.InverseNorm), 2e-4);
}

static float[] RunDct(float[] input, int n, int outputLength, Action<VulkanBuffer<float>, VulkanBuffer<float>, int> transform)
{
    using var source = Upload(input);
    using var destination = new VulkanBuffer<float>(outputLength);
    transform(source, destination, n);
    return Download(destination);
}

static float[] HostRows(float[] input, int inRow, int outRow, Action<float[], float[]> transform)
{
    int rows = input.Length / inRow;
    var output = new float[rows * outRow];
    var row = new float[inRow];
    var transformed = new float[outRow];
    for (int r = 0; r < rows; r++)
    {
        input.AsSpan(r * inRow, inRow).CopyTo(row);
        Array.Clear(transformed);
        transform(row, transformed);
        transformed.CopyTo(output.AsSpan(r * outRow, outRow));
    }

    return output;
}

static void Wide()
{
    if (VulkanDevice.Info is not { SupportsDouble: true } info)
    {
        Console.WriteLine("SKIP double: this device does not support shaderFloat64");
        return;
    }

    const int n = 256;
    var real = new double[n];
    var imag = new double[n];
    for (int i = 0; i < n; i++)
    {
        real[i] = Math.Sin(0.17 * i);
        imag[i] = Math.Cos(0.11 * i);
    }

    var expectReal = new double[n];
    var expectImag = new double[n];
    new FftFp64(n).Direct(real, imag, expectReal, expectImag);
    using var deviceReal = Upload(real);
    using var deviceImag = Upload(imag);
    VulkanFft.ComplexForward(deviceReal, deviceImag, n);
    Loose("double complex", Download(deviceReal), expectReal, Download(deviceImag), expectImag, 1e-6);
    VulkanFft.ComplexInverse(deviceReal, deviceImag, n);
    Loose("double inverse", Download(deviceReal), real, Download(deviceImag), imag, 1e-6);

    const int wide = 4096;
    var longReal = new double[wide];
    var longImag = new double[wide];
    for (int i = 0; i < wide; i++)
        longReal[i] = Math.Sin(0.01 * i);
    var longExpectReal = new double[wide];
    var longExpectImag = new double[wide];
    new FftFp64(wide).Direct(longReal, longImag, longExpectReal, longExpectImag);
    using var longDeviceReal = Upload(longReal);
    using var longDeviceImag = Upload(longImag);
    VulkanFft.ComplexForward(longDeviceReal, longDeviceImag, wide);
    Loose("double four-step", Download(longDeviceReal), longExpectReal, Download(longDeviceImag), longExpectImag, 1e-5);

    double[] kernel = [0.25, 0.5, 0.25, -0.1];
    double[] firSignal = new double[48];
    for (int i = 0; i < firSignal.Length; i++)
        firSignal[i] = Math.Sin(0.07 * i);
    double[] firExpect = new FirFilter<double>(kernel).ApplyDifferenceEquation(firSignal);
    using var firIn = Upload(firSignal);
    using var firKernel = Upload(kernel);
    using var firOut = new VulkanBuffer<double>(firExpect.Length);
    VulkanFir.Direct(firIn, firKernel, firOut);
    Loose("double fir", Download(firOut), firExpect, 1e-8);

    const int window = 32;
    const int hop = 16;
    const int fft = 32;
    double[] audio = new double[80];
    for (int i = 0; i < audio.Length; i++)
        audio[i] = 0.4 * Math.Sin(0.2 * i);
    int frames = VulkanSpectral.SpectrogramFrames(audio.Length, window, hop);
    int bins = fft / 2 + 1;
    var expectMag = new double[frames * bins];
    var expectPhase = new double[frames * bins];
    float[] weights = WindowBuilder.OfType(WindowType.Hann, window);
    var cpu = new RealFftFp64(fft);
    var buffer = new double[fft];
    var rowReal = new double[bins];
    var rowImag = new double[bins];
    for (int frame = 0; frame < frames; frame++)
    {
        Array.Clear(buffer);
        int position = frame * hop;
        int count = Math.Min(window, Math.Max(0, audio.Length - position));
        for (int i = 0; i < count; i++)
            buffer[i] = audio[position + i] * weights[i];
        cpu.Direct(buffer, rowReal, rowImag);
        for (int bin = 0; bin < bins; bin++)
        {
            expectMag[frame * bins + bin] = Math.Sqrt(rowReal[bin] * rowReal[bin] + rowImag[bin] * rowImag[bin]);
            expectPhase[frame * bins + bin] = Math.Atan2(rowImag[bin], rowReal[bin]);
        }
    }

    using var audioBuffer = Upload(audio);
    using var magnitude = new VulkanBuffer<double>(expectMag.Length);
    using var phase = new VulkanBuffer<double>(expectPhase.Length);
    VulkanSpectral.MagnitudePhase(audioBuffer, window, hop, WindowType.Hann, fft, magnitude, phase);
    Loose("double stft", Download(magnitude), expectMag, Download(phase), expectPhase, 1e-4);

    double[] welch = Operation.Welch<double>(audio, window, hop, WindowType.Hann, fft);
    using var periodogram = new VulkanBuffer<double>(welch.Length);
    VulkanSpectral.Welch(audioBuffer, window, hop, WindowType.Hann, fft, periodogram);
    Loose("double welch", Download(periodogram), welch, 1e-5);

    const int cosine = 32;
    double[] cosineIn = new double[cosine];
    for (int i = 0; i < cosine; i++)
        cosineIn[i] = Math.Sin(0.2 * i) + 0.01 * i;
    Relative("double dct2", RunDct(cosineIn, cosine, cosineIn.Length, VulkanDct.Dct2), HostDct2(cosineIn, cosine, inverse: false, normalize: false), 1e-8);
    Relative("double idct2", RunDct(cosineIn, cosine, cosineIn.Length, VulkanDct.Idct2), HostDct2(cosineIn, cosine, inverse: true, normalize: false), 1e-8);
    Relative("double dct4", RunDct(cosineIn, cosine, cosineIn.Length, VulkanDct.Dct4), HostDct4(cosineIn, cosine, normalize: false), 1e-8);
    double[] mdctWide = new double[cosine * 2];
    for (int i = 0; i < mdctWide.Length; i++)
        mdctWide[i] = Math.Cos(0.13 * i);
    Relative("double mdct", RunDct(mdctWide, cosine, cosine, VulkanDct.Mdct), HostMdctDouble(mdctWide, cosine), 1e-8);
    _ = info;
}

static double[] RunDct(double[] input, int n, int outputLength, Action<VulkanBuffer<double>, VulkanBuffer<double>, int> transform)
{
    using var source = Upload(input);
    using var destination = new VulkanBuffer<double>(outputLength);
    transform(source, destination, n);
    return Download(destination);
}

static double[] HostDct2(double[] input, int n, bool inverse, bool normalize)
{
    int rows = input.Length / n;
    var output = new double[input.Length];
    for (int row = 0; row < rows; row++)
    {
        for (int k = 0; k < n; k++)
        {
            double sum = inverse ? input[row * n] : 0;
            int start = inverse ? 1 : 0;
            for (int i = start; i < n; i++)
            {
                double angle = inverse
                    ? Math.PI * (2 * k + 1) * i / (2.0 * n)
                    : Math.PI * (2 * i + 1) * k / (2.0 * n);
                sum += input[row * n + i] * 2.0 * Math.Cos(angle);
            }

            if (normalize && !inverse)
            {
                sum *= Math.Sqrt(0.5 / n);
                if (k == 0)
                    sum *= Math.Sqrt(0.5);
            }
            else if (normalize)
                sum = (sum - input[row * n]) * Math.Sqrt(0.5 / n) + input[row * n] / Math.Sqrt(n);
            output[row * n + k] = sum;
        }
    }

    return output;
}

static double[] HostDct4(double[] input, int n, bool normalize)
{
    int rows = input.Length / n;
    var output = new double[input.Length];
    double scale = 0.5 * Math.Sqrt(2.0 / n);
    for (int row = 0; row < rows; row++)
    {
        for (int k = 0; k < n; k++)
        {
            double sum = 0;
            for (int i = 0; i < n; i++)
                sum += input[row * n + i] * 2.0 * Math.Cos(Math.PI * (2 * k + 1) * (2 * i + 1) / (4.0 * n));
            output[row * n + k] = normalize ? sum * scale : sum;
        }
    }

    return output;
}

static double[] HostMdctDouble(double[] input, int n)
{
    int rows = input.Length / (2 * n);
    var temp = new double[n];
    var output = new double[rows * n];
    for (int row = 0; row < rows; row++)
    {
        int origin = row * 2 * n;
        for (int i = 0; i < n / 2; i++)
            temp[i] = -input[origin + 3 * n / 2 - 1 - i] - input[origin + 3 * n / 2 + i];
        for (int i = n / 2; i < n; i++)
            temp[i] = input[origin + i - n / 2] - input[origin + 3 * n / 2 - 1 - i];
        HostDct4(temp, n, normalize: false).CopyTo(output.AsSpan(row * n, n));
    }

    return output;
}

static float HashPhase(int index, int seed)
{
    uint h = unchecked((uint)index * 0x9E3779B9u + (uint)seed);
    h ^= h << 13;
    h ^= h >> 17;
    h ^= h << 5;
    return (h >> 9) * (1f / 8388608f) * (2f * MathF.PI);
}

static float[] Flatten(List<float[]> rows)
{
    int width = rows[0].Length;
    var flat = new float[rows.Count * width];
    for (int row = 0; row < rows.Count; row++)
        rows[row].CopyTo(flat.AsSpan(row * width));
    return flat;
}

static float[] DirectConvolve(float[] a, float[] b)
{
    var output = new float[a.Length + b.Length - 1];
    for (int i = 0; i < a.Length; i++)
    {
        for (int j = 0; j < b.Length; j++)
            output[i + j] += a[i] * b[j];
    }

    return output;
}

static float[] Reversed(float[] values)
{
    var copy = (float[])values.Clone();
    Array.Reverse(copy);
    return copy;
}

static VulkanBuffer<double> Upload(ReadOnlySpan<double> values)
{
    var buffer = new VulkanBuffer<double>(values.Length);
    buffer.Upload(values);
    return buffer;
}

static double[] Download(VulkanBuffer<double> buffer)
{
    var values = new double[buffer.Length];
    buffer.Download(values);
    return values;
}

static void Relative(string name, float[] actual, float[] expect, double tolerance)
{
    _checked++;
    double error = 0;
    double energy = 0;
    for (int i = 0; i < expect.Length; i++)
    {
        double delta = actual[i] - expect[i];
        error += delta * delta;
        energy += (double)expect[i] * expect[i];
    }

    double relative = Math.Sqrt(error) / Math.Max(Math.Sqrt(energy), 1e-20);
    if (relative > _worst)
        _worst = relative;
    if (relative > tolerance)
        Fail(name + " relative " + relative.ToString("G4"));
}

static void Relative(string name, double[] actual, double[] expect, double tolerance)
{
    _checked++;
    double error = 0;
    double energy = 0;
    for (int i = 0; i < expect.Length; i++)
    {
        double delta = actual[i] - expect[i];
        error += delta * delta;
        energy += expect[i] * expect[i];
    }

    double relative = Math.Sqrt(error) / Math.Max(Math.Sqrt(energy), 1e-30);
    if (relative > _worst)
        _worst = relative;
    if (relative > tolerance)
        Fail(name + " relative " + relative.ToString("G4"));
}

static void Loose(string name, float[] actual, float[] expect, double tolerance)
{
    _checked++;
    for (int i = 0; i < expect.Length; i++)
    {
        double delta = Math.Abs(actual[i] - expect[i]);
        double scale = Math.Max(1.0, Math.Abs(expect[i]));
        if (delta > tolerance * scale)
        {
            Fail(name + "[" + i.ToString() + "] got " + actual[i].ToString("G6") + " expected " + expect[i].ToString("G6"));
            return;
        }
    }
}

static void Loose(string name, double[] gotReal, double[] expectReal, double[] gotImag, double[] expectImag, double tolerance)
{
    _checked++;
    double error = 0;
    double energy = 0;
    for (int i = 0; i < expectReal.Length; i++)
    {
        double real = gotReal[i] - expectReal[i];
        double imag = gotImag[i] - expectImag[i];
        error += real * real + imag * imag;
        energy += expectReal[i] * expectReal[i] + expectImag[i] * expectImag[i];
    }

    double relative = Math.Sqrt(error) / Math.Max(Math.Sqrt(energy), 1e-20);
    if (relative > _worst)
        _worst = relative;
    if (relative > tolerance)
        Fail(name + " relative " + relative.ToString("G4"));
}

static void Loose(string name, double[] actual, double[] expect, double tolerance)
    => Loose(name, actual, expect, new double[actual.Length], new double[expect.Length], tolerance);

static void Estimators()
{
    float[] signal = new float[256];
    for (int i = 0; i < signal.Length; i++)
    {
        float t = i / (float)signal.Length;
        signal[i] = MathF.Sin(2f * MathF.PI * 5f * t) + 0.35f * MathF.Sin(2f * MathF.PI * 17f * t);
    }

    CompareSpectrum("pmtm", signal, Operation.Pmtm<float>(signal, 4.0, 0, 64, 32, 128, 0), (input, output) => VulkanSpectral.Pmtm(input, output, 4.0, 0, 64, 32, 128, 0));
    CompareSpectrum("yule", signal, Operation.Pyulear<float>(signal, 8, 64, 0), (input, output) => VulkanSpectral.Pyulear(input, output, 8, 64, 0));
    CompareSpectrum("burg", signal, Operation.Pburg<float>(signal, 8, 64, 8000), (input, output) => VulkanSpectral.Pburg(input, output, 8, 64, 8000));
    CompareSpectrum("cov", signal, Operation.Pcov<float>(signal, 8, 64, 0), (input, output) => VulkanSpectral.Pcov(input, output, 8, 64, 0));

    float[] times = new float[signal.Length];
    float[] freqs = new float[16];
    for (int i = 0; i < times.Length; i++)
        times[i] = i / 256f;
    for (int i = 0; i < freqs.Length; i++)
        freqs[i] = (i + 1) * 0.2f;
    float[] lomb = Operation.LombScargle<float>(times, signal, freqs, true, true);
    using (var timeBuffer = Upload(times))
    using (var sampleBuffer = Upload(signal))
    using (var freqBuffer = Upload(freqs))
    using (var lombOut = new VulkanBuffer<float>(lomb.Length))
    {
        VulkanSpectral.LombScargle(timeBuffer, sampleBuffer, freqBuffer, lombOut, true, true);
        Relative("lomb", Download(lombOut), lomb, 2e-4);
    }

    float[] tone = new float[64];
    for (int i = 0; i < tone.Length; i++)
        tone[i] = 0.15f * (i - 32) / 32f + 0.25f * MathF.Sin(2f * MathF.PI * i / 16f);
    var cepstrum = new CepstralTransformFp32(32, 64);
    var expectCep = new float[32];
    float delay = cepstrum.ComplexCepstrum(tone, expectCep, true);
    var inverseExpect = new float[64];
    cepstrum.InverseComplexCepstrum(expectCep, inverseExpect, true, delay);
    using (var input = Upload(tone))
    using (var output = new VulkanBuffer<float>(32))
    {
        float gotDelay = VulkanSpectral.ComplexCepstrum(input, output, true);
        Relative("complex cepstrum", Download(output), expectCep, 2e-4);
        Check("cepstrum delay", Math.Abs(gotDelay - delay) < 1e-3);
        using var inverseOut = new VulkanBuffer<float>(64);
        VulkanSpectral.InverseComplexCepstrum(output, inverseOut, true, gotDelay);
        Relative("inverse cepstrum", Download(inverseOut), inverseExpect, 2e-4);
    }

    var expectPower = new float[32];
    cepstrum.PowerCepstrum(tone, expectPower, true);
    using (var input = Upload(tone))
    using (var output = new VulkanBuffer<float>(32))
    {
        VulkanSpectral.PowerCepstrum(input, output, true);
        Relative("power cepstrum", Download(output), expectPower, 2e-4);
    }

    var expectPhase = new float[32];
    cepstrum.PhaseCepstrum(tone, expectPhase, true);
    using (var input = Upload(tone))
    using (var output = new VulkanBuffer<float>(32))
    {
        VulkanSpectral.PhaseCepstrum(input, output, true);
        Relative("phase cepstrum", Download(output), expectPhase, 2e-4);
    }

    var hartley = new HartleyTransformFp32(32);
    float[] row = tone.AsSpan(0, 32).ToArray();
    var expectHartley = new float[32];
    hartley.Direct(row, expectHartley);
    using (var input = Upload(row))
    using (var output = new VulkanBuffer<float>(32))
    {
        VulkanSpectral.Hartley(input, output, 32);
        Relative("hartley", Download(output), expectHartley, 2e-4);
        var restored = new float[32];
        hartley.InverseNorm(expectHartley, restored);
        using var back = new VulkanBuffer<float>(32);
        VulkanSpectral.HartleyInverseNorm(output, back, 32);
        Relative("hartley inverse", Download(back), restored, 2e-4);
    }

    var goertzel = new GoertzelFp32(64);
    var expectReal = new float[8];
    var expectImag = new float[8];
    for (int k = 0; k < 8; k++)
    {
        var bin = goertzel.Direct(tone, k);
        expectReal[k] = bin.Real;
        expectImag[k] = bin.Imaginary;
    }

    using (var input = Upload(tone))
    using (var real = new VulkanBuffer<float>(8))
    using (var imag = new VulkanBuffer<float>(8))
    {
        VulkanSpectral.Goertzel(input, real, imag, 64);
        Relative("goertzel real", Download(real), expectReal, 2e-4);
        Relative("goertzel imag", Download(imag), expectImag, 2e-4);
    }

    float[] audio = new float[400];
    for (int i = 0; i < audio.Length; i++)
        audio[i] = signal[i % signal.Length];
    float[] expectLpc = HostLpcFloat(audio, 64, 32, 8);
    using (var input = Upload(audio))
    using (var output = new VulkanBuffer<float>(expectLpc.Length))
    {
        VulkanFeatures.Lpc(input, output, 64, 32, 8);
        Relative("lpc", Download(output), expectLpc, 2e-4);
    }

    float[] expectLpcc = HostLpcc(audio, 64, 32, 13, 8, 22);
    using (var input = Upload(audio))
    using (var output = new VulkanBuffer<float>(expectLpcc.Length))
    {
        VulkanFeatures.Lpcc(input, output, 64, 32, 13, 8, 22);
        Relative("lpcc", Download(output), expectLpcc, 2e-4);
    }

    var chroma = new ChromaExtractorFp32(new ChromaOptions { SamplingRate = 8000, FrameSize = 64, HopSize = 32, FeatureCount = 12, Window = WindowType.Hann, FftSize = 128 });
    float[] expectChroma = Flatten(chroma.ComputeFrom(audio));
    using (var input = Upload(audio))
    using (var output = new VulkanBuffer<float>(expectChroma.Length))
    {
        VulkanFeatures.Chroma(input, output, 64, 32, 128, 8000);
        Relative("chroma", Download(output), expectChroma, 2e-4);
    }

    int bins = 65;
    int filters = 4;
    var weights = new float[filters * bins];
    for (int f = 0; f < filters; f++)
        for (int b = 0; b < bins; b++)
            weights[f * bins + b] = b >= f * 8 && b < f * 8 + 12 ? 0.2f : 0f;
    float[] window = WindowBuilder.OfType(WindowType.Hann, 64);
    CompareFilterbank("filterbank power", audio, window, false, weights, filters, FilterbankSpectrum.Power, FilterbankNonlinearity.None, 0);
    CompareFilterbank("filterbank log10", audio, window, false, weights, filters, FilterbankSpectrum.Power, FilterbankNonlinearity.Log10, 0);
    CompareFilterbank("filterbank cube", audio, window, false, weights, filters, FilterbankSpectrum.Power, FilterbankNonlinearity.CubeRoot, 0);
    CompareFilterbank("filterbank preemphasis", audio, window, false, weights, filters, FilterbankSpectrum.Power, FilterbankNonlinearity.Log10, 0.97f);
    CompareFilterbank("filterbank rectangular", audio, null, false, weights, filters, FilterbankSpectrum.Power, FilterbankNonlinearity.None, 0);

    float[] samples = new float[128];
    for (int i = 0; i < samples.Length; i++)
        samples[i] = MathF.Sin(2f * MathF.PI * 3 * i / samples.Length);
    var source = SignalFp32.FromCopy(samples, 8000);
    var resampler = new Resampler();
    CompareResample("interpolate", samples, 2, 1, 0, resampler.Interpolate(source, 2).Samples.ToArray());
    CompareResample("decimate", samples, 0, 2, 0, resampler.Decimate(source, 2).Samples.ToArray());
    CompareResample("resample", samples, 0, 0, 16000, resampler.Resample(source, 16000).Samples.ToArray());
    CompareResample("resample down", samples, 0, 0, 4000, resampler.Resample(source, 4000).Samples.ToArray());
    CompareResample("updown", samples, 3, 2, 8000, resampler.ResampleUpDown(source, 3, 2).Samples.ToArray());
    CompareResample("updown far", samples, 21, 22, 8000, resampler.ResampleUpDown(source, 21, 22).Samples.ToArray());

    int above = 0;
    for (int i = 0; i < signal.Length; i++)
        if (signal[i] > 0.2f)
            above++;
    using (var input = Upload(signal))
        Check("count above", VulkanOps.CountAbove(input, 0.2f) == above);

    if (VulkanDevice.Info is not { SupportsDouble: true })
    {
        Console.WriteLine("SKIP double estimators: shaderFloat64 is off");
        return;
    }

    double[] wide = new double[signal.Length];
    for (int i = 0; i < wide.Length; i++)
        wide[i] = signal[i];
    CompareSpectrum("pmtm double", wide, Operation.Pmtm<double>(wide, 4.0, 0, 64, 32, 128, 0), (input, output) => VulkanSpectral.Pmtm(input, output, 4.0, 0, 64, 32, 128, 0), 1e-6);
    CompareSpectrum("yule double", wide, Operation.Pyulear<double>(wide, 8, 64, 0), (input, output) => VulkanSpectral.Pyulear(input, output, 8, 64, 0), 1e-4);
    CompareSpectrum("burg double", wide, Operation.Pburg<double>(wide, 8, 64, 0), (input, output) => VulkanSpectral.Pburg(input, output, 8, 64, 0), 1e-4);
    CompareSpectrum("cov double", wide, Operation.Pcov<double>(wide, 8, 64, 0), (input, output) => VulkanSpectral.Pcov(input, output, 8, 64, 0), 1e-4);

    double[] wideTimes = new double[times.Length];
    double[] wideFreqs = new double[freqs.Length];
    for (int i = 0; i < times.Length; i++)
        wideTimes[i] = times[i];
    for (int i = 0; i < freqs.Length; i++)
        wideFreqs[i] = freqs[i];
    double[] lombWide = Operation.LombScargle<double>(wideTimes, wide, wideFreqs, true, true);
    using (var timeBuffer = Upload(wideTimes))
    using (var sampleBuffer = Upload(wide))
    using (var freqBuffer = Upload(wideFreqs))
    using (var lombOut = new VulkanBuffer<double>(lombWide.Length))
    {
        VulkanSpectral.LombScargle(timeBuffer, sampleBuffer, freqBuffer, lombOut, true, true);
        Relative("lomb double", Download(lombOut), lombWide, 1e-4);
    }

    var hartleyWide = new double[32];
    for (int i = 0; i < 32; i++)
        hartleyWide[i] = row[i];
    Relative("hartley double", RunHartleyDouble(hartleyWide), HostHartley(hartleyWide), 1e-6);
    double[] toneWide = new double[tone.Length];
    for (int i = 0; i < tone.Length; i++)
        toneWide[i] = tone[i];
    using (var input = Upload(toneWide))
    using (var output = new VulkanBuffer<double>(32))
    {
        float gotDelay = VulkanSpectral.ComplexCepstrum(input, output, true);
        var cepWide = new double[expectCep.Length];
        for (int i = 0; i < cepWide.Length; i++)
            cepWide[i] = expectCep[i];
        Relative("complex cepstrum double", Download(output), cepWide, 1e-4);
        Check("cepstrum delay double", Math.Abs(gotDelay - delay) < 1e-3);
        using var inverseOut = new VulkanBuffer<double>(64);
        VulkanSpectral.InverseComplexCepstrum(output, inverseOut, true, gotDelay);
        var inverseWide = new double[64];
        for (int i = 0; i < inverseExpect.Length; i++)
            inverseWide[i] = inverseExpect[i];
        Relative("inverse cepstrum double", Download(inverseOut), inverseWide, 1e-4);
    }

    using (var input = Upload(toneWide))
    using (var output = new VulkanBuffer<double>(32))
    {
        VulkanSpectral.PowerCepstrum(input, output, true);
        var powerWide = new double[expectPower.Length];
        for (int i = 0; i < powerWide.Length; i++)
            powerWide[i] = expectPower[i];
        Relative("power cepstrum double", Download(output), powerWide, 1e-4);
    }

    using (var input = Upload(toneWide))
    using (var output = new VulkanBuffer<double>(32))
    {
        VulkanSpectral.PhaseCepstrum(input, output, true);
        var phaseWide = new double[expectPhase.Length];
        for (int i = 0; i < phaseWide.Length; i++)
            phaseWide[i] = expectPhase[i];
        Relative("phase cepstrum double", Download(output), phaseWide, 1e-4);
    }

    var goertzelWide = new GoertzelFp32(64);
    var expectRealWide = new double[8];
    var expectImagWide = new double[8];
    for (int k = 0; k < 8; k++)
    {
        var bin = goertzelWide.Direct(toneWide, k);
        expectRealWide[k] = bin.Real;
        expectImagWide[k] = bin.Imaginary;
    }

    using (var input = Upload(toneWide))
    using (var real = new VulkanBuffer<double>(8))
    using (var imag = new VulkanBuffer<double>(8))
    {
        VulkanSpectral.Goertzel(input, real, imag, 64);
        Relative("goertzel real double", Download(real), expectRealWide, 1e-4);
        Relative("goertzel imag double", Download(imag), expectImagWide, 1e-4);
    }
    double[] audioWide = new double[audio.Length];
    for (int i = 0; i < audio.Length; i++)
        audioWide[i] = audio[i];
    using (var input = Upload(audioWide))
    using (var output = new VulkanBuffer<double>(expectLpc.Length))
    {
        VulkanFeatures.Lpc(input, output, 64, 32, 8);
        Relative("lpc double", Download(output), HostLpc(audioWide, 64, 32, 8), 1e-6);
    }

    using (var input = Upload(audioWide))
    using (var output = new VulkanBuffer<double>(expectChroma.Length))
    {
        VulkanFeatures.Chroma(input, output, 64, 32, 128, 8000);
        var chromaFloat = new double[expectChroma.Length];
        for (int i = 0; i < chromaFloat.Length; i++)
            chromaFloat[i] = expectChroma[i];
        Relative("chroma double", Download(output), chromaFloat, 1e-4);
    }

    var expectResample = resampler.Resample(source, 16000).Samples.ToArray();
    double[] resampled = new double[expectResample.Length];
    for (int i = 0; i < resampled.Length; i++)
        resampled[i] = expectResample[i];
    double[] sine = new double[samples.Length];
    for (int i = 0; i < sine.Length; i++)
        sine[i] = samples[i];
    using (var input = Upload(sine))
    using (var output = new VulkanBuffer<double>(resampled.Length))
    {
        VulkanResampler.Resample(input, output, 8000, 16000);
        Relative("sinc double", Download(output), resampled, 1e-4);
    }
}

static void CompareSpectrum<T>(string name, T[] signal, T[] expect, Action<VulkanBuffer<T>, VulkanBuffer<T>> run, double tolerance = 2e-4) where T : unmanaged
{
    using var input = new VulkanBuffer<T>(signal.Length);
    input.Upload(signal);
    using var output = new VulkanBuffer<T>(expect.Length);
    run(input, output);
    var got = new T[expect.Length];
    output.Download(got);
    if (typeof(T) == typeof(double))
        Relative(name, (double[])(object)got, (double[])(object)expect, tolerance);
    else
        Relative(name, (float[])(object)got, (float[])(object)expect, tolerance);
}

static void CompareResample(string name, float[] samples, int up, int down, int rate, float[] expect)
{
    using var input = Upload(samples);
    using var output = new VulkanBuffer<float>(expect.Length);
    if (name == "interpolate")
        VulkanResampler.Interpolate(input, output, up);
    else if (name == "decimate")
        VulkanResampler.Decimate(input, output, down);
    else if (name.StartsWith("resample"))
        VulkanResampler.Resample(input, output, 8000, rate);
    else
        VulkanResampler.ResampleUpDown(input, output, up, down, rate);
    Relative(name, Download(output), expect, 2e-4);
}

static void CompareFilterbank(string name, float[] audio, float[]? window, bool rectangular, float[] weights, int filters, FilterbankSpectrum spectrum, FilterbankNonlinearity nonlinearity, float preEmphasis)
{
    float[] expect = HostFilterbank(audio, 64, 32, 128, window, weights, filters, spectrum, nonlinearity, preEmphasis);
    using var input = Upload(audio);
    using var weightBuffer = Upload(weights);
    using var output = new VulkanBuffer<float>(expect.Length);
    VulkanFeatures.FilterbankFeatures(input, output, 64, 32, 128, window, rectangular, weightBuffer, filters, spectrum, nonlinearity, double.NaN, preEmphasis);
    Relative(name, Download(output), expect, 2e-4);
}

static float[] HostFilterbank(float[] signal, int frameSize, int hop, int fftSize, float[]? window, float[] weights, int filters, FilterbankSpectrum spectrum, FilterbankNonlinearity nonlinearity, float preEmphasis)
{
    int frames = (signal.Length - frameSize) / hop + 1;
    int bins = fftSize / 2 + 1;
    var output = new float[frames * filters];
    var fft = new RealFftFp32(fftSize);
    float[] hann = window ?? Enumerable.Repeat(1f, frameSize).ToArray();
    for (int frame = 0; frame < frames; frame++)
    {
        int start = frame * hop;
        var block = new float[fftSize];
        float previous = start == 0 ? 0f : signal[start - 1];
        for (int s = 0; s < frameSize; s++)
        {
            float sample = signal[start + s];
            if (preEmphasis > 1e-10f)
            {
                float emphasized = sample - preEmphasis * previous;
                previous = sample;
                sample = emphasized;
            }

            block[s] = sample * hann[s];
        }

        var real = new float[bins];
        var imag = new float[bins];
        fft.Direct(block, real, imag);
        for (int f = 0; f < filters; f++)
        {
            float energy = 0f;
            for (int b = 0; b < bins; b++)
            {
                float power = real[b] * real[b] + imag[b] * imag[b];
                float mapped = spectrum switch
                {
                    FilterbankSpectrum.Magnitude => MathF.Sqrt(power),
                    FilterbankSpectrum.PowerNormalized => power / fftSize,
                    FilterbankSpectrum.MagnitudeNormalized => MathF.Sqrt(power) / fftSize,
                    _ => power
                };
                energy += weights[f * bins + b] * mapped;
            }

            output[frame * filters + f] = nonlinearity switch
            {
                FilterbankNonlinearity.Natural => MathF.Log(MathF.Max(energy, float.Epsilon)),
                FilterbankNonlinearity.Log10 => MathF.Log(MathF.Max(energy, float.Epsilon)) / 2.30258509f,
                FilterbankNonlinearity.Decibel => 10f * MathF.Log(MathF.Max(energy, 1e-10f) + float.Epsilon) / 2.30258509f,
                FilterbankNonlinearity.CubeRoot => energy > 0f ? MathF.Exp(0.33f * MathF.Log(energy)) : energy < 0f ? float.NaN : 0f,
                _ => energy
            };
        }
    }

    return output;
}

static float[] HostLpcFloat(float[] signal, int frameSize, int hop, int order)
{
    int frames = (signal.Length - frameSize) / hop + 1;
    var result = new float[frames * (order + 1)];
    var frame = new float[frameSize];
    for (int index = 0; index < frames; index++)
    {
        for (int i = 0; i < frameSize; i++)
            frame[i] = signal[index * hop + i];
        Levinson(frame, order, out float[] coeff, out float err);
        result[index * (order + 1)] = err;
        for (int k = 1; k <= order; k++)
            result[index * (order + 1) + k] = coeff[k];
    }

    return result;
}

static float[] HostLpcc(float[] signal, int frameSize, int hop, int featureCount, int order, int lifterSize)
{
    int frames = (signal.Length - frameSize) / hop + 1;
    var result = new float[frames * featureCount];
    var frame = new float[frameSize];
    int plen = order + 1;
    for (int index = 0; index < frames; index++)
    {
        for (int i = 0; i < frameSize; i++)
            frame[i] = signal[index * hop + i];
        Levinson(frame, order, out float[] coeff, out float gain);
        var cep = new float[featureCount];
        cep[0] = gain < 0f ? float.NaN : gain == 0f ? float.NegativeInfinity : MathF.Log(gain);
        int limit = Math.Min(featureCount, plen);
        for (int m = 1; m < limit; m++)
        {
            float acc = 0f;
            for (int k = 1; k < m; k++)
                acc += k * cep[k] * coeff[m - k];
            cep[m] = -coeff[m] - acc / m;
        }

        for (int m = plen; m < featureCount; m++)
        {
            float acc = 0f;
            for (int k = 1; k < plen; k++)
                acc += (m - k) * cep[m - k] * coeff[k];
            cep[m] = -acc / m;
        }

        if (lifterSize > 0)
        {
            for (int slot = 0; slot < featureCount; slot++)
                cep[slot] *= 1f + 0.5f * lifterSize * MathF.Sin(MathF.PI * slot / lifterSize);
        }

        cep.CopyTo(result, index * featureCount);
    }

    return result;
}

static void Levinson(float[] frame, int order, out float[] coeff, out float err)
{
    var lags = new float[order + 1];
    for (int lag = 0; lag <= order; lag++)
    {
        float sum = 0f;
        for (int n = lag; n < frame.Length; n++)
            sum += frame[n] * frame[n - lag];
        lags[lag] = sum;
    }

    coeff = new float[order + 1];
    coeff[0] = 1f;
    err = lags[0];
    for (int step = 1; step <= order; step++)
    {
        float lambda = 0f;
        for (int j = 0; j < step; j++)
            lambda -= coeff[j] * lags[step - j];
        lambda /= err;
        int pairs = step >> 1;
        for (int n = 0; n <= pairs; n++)
        {
            float left = coeff[n];
            float right = coeff[step - n];
            coeff[n] = left + lambda * right;
            coeff[step - n] = right + lambda * left;
        }

        err *= 1f - lambda * lambda;
    }
}

static double[] RunHartleyDouble(double[] row)
{
    using var input = Upload(row);
    using var output = new VulkanBuffer<double>(row.Length);
    VulkanSpectral.Hartley(input, output, row.Length);
    return Download(output);
}

static double[] HostHartley(double[] row)
{
    int n = row.Length;
    var real = new double[n];
    var imag = new double[n];
    var outReal = new double[n];
    var outImag = new double[n];
    row.CopyTo(real, 0);
    new FftFp64(n).Direct(real, imag, outReal, outImag);
    var hartley = new double[n];
    for (int i = 0; i < n; i++)
        hartley[i] = outReal[i] - outImag[i];
    return hartley;
}

static double[] HostLpc(double[] signal, int frameSize, int hop, int order)
{
    int frames = (signal.Length - frameSize) / hop + 1;
    var result = new double[frames * (order + 1)];
    var frame = new double[frameSize];
    var coeff = new double[order + 1];
    for (int index = 0; index < frames; index++)
    {
        for (int i = 0; i < frameSize; i++)
            frame[i] = signal[index * hop + i];
        var lags = new double[order + 1];
        for (int lag = 0; lag <= order; lag++)
        {
            double sum = 0;
            for (int n = lag; n < frameSize; n++)
                sum += frame[n] * frame[n - lag];
            lags[lag] = sum;
        }

        Array.Clear(coeff);
        coeff[0] = 1;
        double err = lags[0];
        for (int step = 1; step <= order; step++)
        {
            double lambda = 0;
            for (int j = 0; j < step; j++)
                lambda -= coeff[j] * lags[step - j];
            lambda /= err;
            int pairs = step >> 1;
            for (int n = 0; n <= pairs; n++)
            {
                double left = coeff[n];
                double right = coeff[step - n];
                coeff[n] = left + lambda * right;
                coeff[step - n] = right + lambda * left;
            }

            err *= 1.0 - lambda * lambda;
        }

        result[index * (order + 1)] = err;
        for (int k = 1; k <= order; k++)
            result[index * (order + 1) + k] = coeff[k];
    }

    return result;
}

static void Check(string name, bool ok)
{
    _checked++;
    if (!ok)
        Fail(name);
}

static void Fail(string message) => _failures.Add(message);
}

