using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Cuda;
using Vorcyc.Mathematics.SignalProcessing;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

static partial class CudaExtensionTest
{
    static void DspScan()
    {
        DirectFir();
        BlockConvolution();
        CosineTransforms();
        MelAndMfcc();
        CrossSpectrum();
        Resampling();
        NarrowDsp();
        SpectraAndFeatures();
    }

    static void DirectFir()
    {
        float[] signal = { 1, 2, 3, 4, 5 };
        float[] kernel = { 2, 0, -1, 4 };
        float[] expect = new FirFilter<float>(kernel).ApplyDifferenceEquation(signal);
        float[] got = Direct<float>(signal, kernel);
        Exact("fir integer", got, expect);

        double[] signalD = { 1, 2, 3, 4, 5 };
        double[] kernelD = { 2, 0, -1, 4 };
        double[] expectD = new FirFilter<double>(kernelD).ApplyDifferenceEquation(signalD);
        ExactDouble("fir double integer", DirectDouble(signalD, kernelD), expectD);

        float[] noisy = Random(257, 11);
        float[] taps = Sine(17, 3);
        Near("fir float", Direct<float>(noisy, taps), new FirFilter<float>(taps).ApplyDifferenceEquation(noisy), 1e-5);

        double[] noisyD = ToDouble(noisy);
        double[] tapsD = ToDouble(taps);
        NearDouble("fir double", DirectDouble(noisyD, tapsD), new FirFilter<double>(tapsD).ApplyDifferenceEquation(noisyD), 1e-12);
    }

    static void BlockConvolution()
    {
        float[] kernel = { 1, -2, 0.5f, 3 };
        float[] signal = Random(200, 19);
        CompareBlocks("ola", kernel, 64, signal, overlapSave: false);
        CompareBlocks("ols", kernel, 64, signal, overlapSave: true);
        CompareBlocks("ola short", kernel, 32, Random(5, 2), overlapSave: false);
        CompareBlocks("ols short", kernel, 32, Random(5, 2), overlapSave: true);

        float[] impulse = { 1 };
        CompareBlocks("ola impulse", impulse, 16, Ramp(16), overlapSave: false);
        CompareBlocks("ols impulse", impulse, 16, Ramp(16), overlapSave: true);

        float[] full = Random(8, 4);
        CompareBlocks("ola full kernel", full, 8, Random(4, 5), overlapSave: false);
        CompareBlocks("ols full kernel", full, 8, Random(4, 5), overlapSave: true);

        float[] longKernel = Random(200, 8);
        float[] longSignal = Random(57 * 3, 9);
        CompareBlocks("ola long", longKernel, 256, longSignal, overlapSave: false);
        CompareBlocks("ols long", longKernel, 256, longSignal, overlapSave: true);

        double[] kernelD = ToDouble(kernel);
        double[] signalD = ToDouble(signal);
        CompareBlocksDouble("ola", kernelD, 64, signalD, overlapSave: false);
        CompareBlocksDouble("ols", kernelD, 64, signalD, overlapSave: true);

        Throws<ArgumentOutOfRangeException>("kernel longer than fft", () => CudaBlockConvolver<float>.OverlapAdd(new float[300], 256));
        using var conv = CudaBlockConvolver<float>.OverlapAdd(kernel, 64);
        Throws<ArgumentException>("process length", () =>
        {
            using var input = Upload(new float[conv.HopSize + 1]);
            using var output = new CudaBuffer<float>(input.Length);
            conv.Process(input, output);
        });
    }

    static void CompareBlocks(string label, float[] kernel, int fftSize, float[] signal, bool overlapSave)
    {
        float[] expect = overlapSave
            ? new OlsBlockConvolver<float>(kernel, fftSize).ApplyTo(signal)
            : new OlaBlockConvolver<float>(kernel, fftSize).ApplyTo(signal);
        using var once = overlapSave
            ? CudaBlockConvolver<float>.OverlapSave(kernel, fftSize)
            : CudaBlockConvolver<float>.OverlapAdd(kernel, fftSize);
        float[] got = Apply(once, signal);
        Near(label + " apply", got, expect, 5e-4);

        int hop = once.HopSize;
        int aligned = signal.Length / hop * hop;
        if (aligned < hop)
            return;
        int left = aligned == hop ? aligned : (aligned / hop / 2) * hop;
        if (left < hop)
            left = hop;
        float[] first = signal[..left];
        float[] second = signal[left..aligned];
        StreamMatches(label, kernel, fftSize, first, second, overlapSave);
    }

    static void StreamMatches(string label, float[] kernel, int fftSize, float[] first, float[] second, bool overlapSave)
    {
        float[] signal = Concat(first, second);
        using var once = overlapSave
            ? CudaBlockConvolver<float>.OverlapSave(kernel, fftSize)
            : CudaBlockConvolver<float>.OverlapAdd(kernel, fftSize);
        float[] applied = Apply(once, signal);
        using var stream = overlapSave
            ? CudaBlockConvolver<float>.OverlapSave(kernel, fftSize)
            : CudaBlockConvolver<float>.OverlapAdd(kernel, fftSize);
        float[] head = ProcessBlock(stream, first);
        float[] tail = second.Length == 0 ? Array.Empty<float>() : ProcessBlock(stream, second);
        float[] prefix = Concat(head, tail);
        Near(label + " process", prefix, applied.AsSpan(0, signal.Length).ToArray(), 5e-4);

        int pending = applied.Length - signal.Length;
        if (pending <= 0)
            return;
        int zeros = ((pending + stream.HopSize - 1) / stream.HopSize) * stream.HopSize;
        float[] flushed = ProcessBlock(stream, new float[zeros]);
        float[] whole = Concat(prefix, flushed);
        Near(label + " flush", whole.AsSpan(0, applied.Length).ToArray(), applied, 5e-4);
    }

    static void CompareBlocksDouble(string label, double[] kernel, int fftSize, double[] signal, bool overlapSave)
    {
        double[] expect = overlapSave
            ? new OlsBlockConvolver<double>(kernel, fftSize).ApplyTo(signal)
            : new OlaBlockConvolver<double>(kernel, fftSize).ApplyTo(signal);
        using var once = overlapSave
            ? CudaBlockConvolver<double>.OverlapSave(kernel, fftSize)
            : CudaBlockConvolver<double>.OverlapAdd(kernel, fftSize);
        NearDouble(label + " double apply", Apply(once, signal), expect, 1e-8);
    }

    static void CosineTransforms()
    {
        foreach (int n in new[] { 1, 8, 24, 32, 256 })
        {
            float[] input = n == 1 ? new[] { 0.75f } : Random(n, 20 + n);
            CompareDct(n, input);
            if ((n & (n - 1)) == 0 && n > 1)
                CompareFastDct2(n, input);
        }

        float[] batch = Random(16, 21);
        CompareDct(8, batch);
        Throws<ArgumentException>("dct 600", () =>
        {
            using var input = new CudaBuffer<float>(600);
            using var output = new CudaBuffer<float>(600);
            CudaDct.Dct2(input, output, 600);
        });
    }

    static void CompareDct(int n, float[] input)
    {
        int rows = input.Length / n;
        Near("dct2 " + n, Run(input, n, CudaDct.Dct2), HostDct(new Dct2Fp32(n), input, rows, static (dct, row, output) => dct.Direct(row, output)), 2e-4);
        Near("dct2n " + n, Run(input, n, CudaDct.Dct2Norm), HostDct(new Dct2Fp32(n), input, rows, static (dct, row, output) => dct.DirectNorm(row, output)), 2e-4);
        Near("idct2 " + n, Run(input, n, CudaDct.Idct2), HostDct(new Dct2Fp32(n), input, rows, static (dct, row, output) => dct.Inverse(row, output)), 2e-4);
        Near("idct2n " + n, Run(input, n, CudaDct.Idct2Norm), HostDct(new Dct2Fp32(n), input, rows, static (dct, row, output) => dct.InverseNorm(row, output)), 2e-4);
        Near("dct3 " + n, Run(input, n, CudaDct.Dct3), HostDct(new Dct3Fp32(n), input, rows, static (dct, row, output) => dct.Direct(row, output)), 2e-4);
        Near("dct3n " + n, Run(input, n, CudaDct.Dct3Norm), HostDct(new Dct3Fp32(n), input, rows, static (dct, row, output) => dct.DirectNorm(row, output)), 2e-4);
        Near("idct3 " + n, Run(input, n, CudaDct.Idct3), HostDct(new Dct3Fp32(n), input, rows, static (dct, row, output) => dct.Inverse(row, output)), 2e-4);
        Near("idct3n " + n, Run(input, n, CudaDct.Idct3Norm), HostDct(new Dct3Fp32(n), input, rows, static (dct, row, output) => dct.InverseNorm(row, output)), 2e-4);
        Near("dct4 " + n, Run(input, n, CudaDct.Dct4), HostDct(new Dct4Fp32(n), input, rows, static (dct, row, output) => dct.Direct(row, output)), 2e-4);
        Near("dct4n " + n, Run(input, n, CudaDct.Dct4Norm), HostDct(new Dct4Fp32(n), input, rows, static (dct, row, output) => dct.DirectNorm(row, output)), 2e-4);
        Near("idct4 " + n, Run(input, n, CudaDct.Idct4), HostDct(new Dct4Fp32(n), input, rows, static (dct, row, output) => dct.Inverse(row, output)), 2e-4);
        Near("idct4n " + n, Run(input, n, CudaDct.Idct4Norm), HostDct(new Dct4Fp32(n), input, rows, static (dct, row, output) => dct.InverseNorm(row, output)), 2e-4);

        float[] mdctIn = rows == 1 ? Random(n * 2, 30 + n) : Random(n * 2 * rows, 30 + n);
        var mdct = new MdctFp32(n);
        Near("mdct " + n, RunMdct(mdctIn, n, false, CudaDct.Mdct), HostMdct(mdct, mdctIn, inverse: false, normalized: false), 2e-4);
        Near("mdctn " + n, RunMdct(mdctIn, n, false, CudaDct.MdctNorm), HostMdct(mdct, mdctIn, inverse: false, normalized: true), 2e-4);
        float[] spectrum = Random(n * rows, 40 + n);
        Near("imdct " + n, RunMdct(spectrum, n, true, CudaDct.Imdct), HostMdct(mdct, spectrum, inverse: true, normalized: false), 2e-4);
        Near("imdctn " + n, RunMdct(spectrum, n, true, CudaDct.ImdctNorm), HostMdct(mdct, spectrum, inverse: true, normalized: true), 2e-4);

        double[] wide = ToDouble(input);
        NearDouble("dct2 double " + n, Run(wide, n, CudaDct.Dct2), HostDct2(wide, n, inverse: false, normalize: false), 1e-8);
        NearDouble("idct2 double " + n, Run(wide, n, CudaDct.Idct2), HostDct2(wide, n, inverse: true, normalize: false), 1e-8);
        NearDouble("dct4 double " + n, Run(wide, n, CudaDct.Dct4), HostDct4(wide, n, normalize: false), 1e-8);
        NearDouble("mdct double " + n, RunMdct(ToDouble(mdctIn), n, false, CudaDct.Mdct), HostMdctDouble(ToDouble(mdctIn), n, inverse: false), 1e-8);
    }

    static void CompareFastDct2(int n, float[] input)
    {
        var fast = new FastDct2Fp32(n);
        float[] direct = new float[n];
        float[] inverse = new float[n];
        fast.Direct(input, direct);
        fast.Inverse(input, inverse);
        Near("fast dct2 " + n, Run(input, n, CudaDct.Dct2), direct, 2e-4);
        Near("fast idct2 " + n, Run(input, n, CudaDct.Idct2), inverse, 2e-4);
    }

    static void MelAndMfcc()
    {
        float[] spectrum = new float[257];
        for (int i = 0; i < spectrum.Length; i++)
            spectrum[i] = 0.01f + 0.25f * MathF.Abs(MathF.Sin(i * 0.17f));
        var frequencies = FilterBanks.MelBands(24, 16000);
        float[][] bank = FilterBanks.Triangular(512, 16000, frequencies, mapper: Scale.HerzToMel);
        var flat = new float[24 * 257];
        for (int filter = 0; filter < 24; filter++)
            bank[filter].CopyTo(flat.AsSpan(filter * 257));
        float[] logged = new float[24];
        FilterBanks.ApplyAndLog10(bank, spectrum, logged);
        using var spec = Upload(spectrum);
        using var weights = Upload(flat);
        using var bands = new CudaBuffer<float>(24);
        CudaSpectral.ApplyFilterbank(spec, weights, bands, 257, 24, CudaSpectral.FilterbankLog.Log10, float.Epsilon);
        var gotBands = new float[24];
        bands.Download(gotBands);
        Near("mel log10", gotBands, logged, 1e-5);

        float[] signal = new float[400 + 160 * 4];
        for (int i = 0; i < signal.Length; i++)
            signal[i] = 0.2f * MathF.Sin(2f * MathF.PI * 3 * i / 400f) + 0.05f * ((i % 17) - 8);
        var extractor = new MfccExtractorFp32(new MfccOptions
        {
            SamplingRate = 16000,
            FrameSize = 400,
            HopSize = 160,
            FftSize = 512,
            FilterBankSize = 24,
            FeatureCount = 13
        });
        List<float[]> frames = extractor.ComputeFrom(signal);
        float[] expect = new float[frames.Count * 13];
        for (int frame = 0; frame < frames.Count; frame++)
            frames[frame].CopyTo(expect.AsSpan(frame * 13));
        using var audio = Upload(signal);
        using var mfcc = new CudaBuffer<float>(expect.Length);
        CudaSpectral.Mfcc(audio, mfcc, 400, 160, 512, 16000, 24, 13);
        var got = new float[expect.Length];
        mfcc.Download(got);
        Near("mfcc", got, expect, 1e-3);

        double[] audioD = ToDouble(signal);
        NearDouble("mfcc double", Mfcc(audioD, 400, 160, 512, 16000, 24, 13), HostMfcc(audioD, 400, 160, 512, 16000, 24, 13), 1e-6);
        Throws<ArgumentException>("mfcc short", () =>
        {
            using var tiny = new CudaBuffer<float>(10);
            using var output = new CudaBuffer<float>(13);
            CudaSpectral.Mfcc(tiny, output, 400, 160, 512, 16000);
        });
    }

    static void NarrowDsp()
    {
        float[] signal = { 1, 2, 3, 4 };
        float[] kernel = { 1, 0, -1 };
        float[] fir = Direct<float>(signal, kernel);
        MatchHalf("half fir", fir, Direct<Half>(ToHalf(signal), ToHalf(kernel)));
        MatchBFloat("bf16 fir", fir, Direct<BFloat16>(ToBFloat(signal), ToBFloat(kernel)));

        float[] dct = Run(signal, 4, CudaDct.Dct2);
        MatchHalf("half dct", dct, Run(ToHalf(signal), 4, CudaDct.Dct2<Half>));
        MatchBFloat("bf16 dct", dct, Run(ToBFloat(signal), 4, CudaDct.Dct2<BFloat16>));

        float[] frame = new float[32];
        for (int i = 0; i < frame.Length; i++)
            frame[i] = 0.25f * (i % 5);
        float[] cepstrum = Mfcc(frame, 32, 16, 64, 8000, 8, 4);
        MatchHalf("half mfcc", cepstrum, Mfcc(ToHalf(frame), 32, 16, 64, 8000, 8, 4));
        MatchBFloat("bf16 mfcc", cepstrum, Mfcc(ToBFloat(frame), 32, 16, 64, 8000, 8, 4));
    }

    static void Resampling()
    {
        float[] samples = new float[256];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = MathF.Sin(2f * MathF.PI * 3 * i / samples.Length) + 0.25f * MathF.Cos(2f * MathF.PI * 7 * i / samples.Length);

        var source = SignalFp32.FromCopy(samples, 8000);
        var resampler = new Resampler();
        CompareResample("interpolate 2", InterpolateFloat(samples, 2), resampler.Interpolate(source, 2).Samples.ToArray(), 2e-4);
        CompareResample("interpolate 3", InterpolateFloat(samples, 3), resampler.Interpolate(source, 3).Samples.ToArray(), 2e-4);
        CompareResample("interpolate 1", InterpolateFloat(samples, 1), resampler.Interpolate(source, 1).Samples.ToArray(), 0);
        CompareResample("decimate 2", DecimateFloat(samples, 2), resampler.Decimate(source, 2).Samples.ToArray(), 2e-4);
        CompareResample("resample up", ResampleFloat(samples, 8000, 16000), resampler.Resample(source, 16000).Samples.ToArray(), 2e-4);
        CompareResample("resample down", ResampleFloat(samples, 8000, 4000), resampler.Resample(source, 4000).Samples.ToArray(), 2e-4);
        CompareResample("resample same", ResampleFloat(samples, 8000, 8000), resampler.Resample(source, 8000).Samples.ToArray(), 0);
        CompareResample("updown 3/2", UpDownFloat(samples, 3, 2, 8000), resampler.ResampleUpDown(source, 3, 2).Samples.ToArray(), 2e-4);
        CompareResample("updown 2/3", UpDownFloat(samples, 2, 3, 8000), resampler.ResampleUpDown(source, 2, 3).Samples.ToArray(), 2e-4);
        CompareResample("updown 21/22", UpDownFloat(samples, 21, 22, 8000), resampler.ResampleUpDown(source, 21, 22).Samples.ToArray(), 2e-4);

        float[] taps = { 0.25f, 0.5f, 0.25f };
        var shortFilter = new FirFilterFp32(taps);
        CompareResample("interpolate short", InterpolateFloat(samples, 2, taps), resampler.Interpolate(source, 2, shortFilter).Samples.ToArray(), 2e-4);

        Throws<ArgumentOutOfRangeException>("interpolate factor", () =>
        {
            using var input = Upload(samples);
            using var output = new CudaBuffer<float>(8);
            CudaResampler.Interpolate(input, output, 0);
        });
        Throws<ArgumentException>("interpolate short output", () =>
        {
            using var input = Upload(samples);
            using var output = new CudaBuffer<float>(8);
            CudaResampler.Interpolate(input, output, 2);
        });

        CompareResample("double interpolate", ToFloat(InterpolateDouble(ToDouble(samples), 2)), resampler.Interpolate(source, 2).Samples.ToArray(), 2e-4);
        CompareResample("double decimate", ToFloat(DecimateDouble(ToDouble(samples), 2)), resampler.Decimate(source, 2).Samples.ToArray(), 2e-4);
        CompareResample("double resample", ToFloat(ResampleDouble(ToDouble(samples), 8000, 16000)), resampler.Resample(source, 16000).Samples.ToArray(), 2e-4);
        CompareResample("double updown", ToFloat(UpDownDouble(ToDouble(samples), 3, 2, 8000)), resampler.ResampleUpDown(source, 3, 2).Samples.ToArray(), 2e-4);

        float[] narrow = new float[32];
        for (int i = 0; i < narrow.Length; i++)
            narrow[i] = 0.25f * ((i % 5) - 2);
        float[] wide = InterpolateFloat(narrow, 2);
        MatchHalf("half interpolate", wide, AsFloat(InterpolateHalf(ToHalf(narrow), 2)));
        MatchBFloat("bf16 interpolate", wide, AsFloat(InterpolateBFloat(ToBFloat(narrow), 2)));
        MatchHalf("half resample", ResampleFloat(narrow, 8000, 16000), AsFloat(ResampleHalf(ToHalf(narrow), 8000, 16000)));
        MatchBFloat("bf16 resample", ResampleFloat(narrow, 8000, 16000), AsFloat(ResampleBFloat(ToBFloat(narrow), 8000, 16000)));
    }

    static void CompareResample(string label, float[] got, float[] expect, double limit)
    {
        if (got.Length != expect.Length)
        {
            _checked++;
            Fail(label + " length " + got.Length.ToString() + " expect " + expect.Length.ToString());
            return;
        }

        if (limit == 0)
            Exact(label, got, expect);
        else
            Near(label, got, expect, limit);
    }

    static float[] InterpolateFloat(float[] samples, int factor, float[]? taps = null)
    {
        int length = CudaResampler.InterpolateLength(samples.Length, factor, taps?.Length ?? 0);
        using var input = Upload(samples);
        using var kernel = taps is null ? null : Upload(taps);
        using var output = new CudaBuffer<float>(length);
        CudaResampler.Interpolate(input, output, factor, kernel);
        return AsFloat(Download(output));
    }

    static float[] DecimateFloat(float[] samples, int factor)
    {
        int length = CudaResampler.DecimateLength(samples.Length, factor);
        using var input = Upload(samples);
        using var output = new CudaBuffer<float>(length);
        CudaResampler.Decimate(input, output, factor);
        return AsFloat(Download(output));
    }

    static float[] ResampleFloat(float[] samples, float rate, float next)
    {
        int length = CudaResampler.ResampleLength(samples.Length, rate, next);
        using var input = Upload(samples);
        using var output = new CudaBuffer<float>(length);
        CudaResampler.Resample(input, output, rate, next);
        return AsFloat(Download(output));
    }

    static float[] UpDownFloat(float[] samples, int up, int down, float rate)
    {
        int length = CudaResampler.ResampleUpDownLength(samples.Length, up, down, rate);
        using var input = Upload(samples);
        using var output = new CudaBuffer<float>(length);
        CudaResampler.ResampleUpDown(input, output, up, down, rate);
        return AsFloat(Download(output));
    }

    static double[] InterpolateDouble(double[] samples, int factor)
    {
        int length = CudaResampler.InterpolateLength(samples.Length, factor);
        using var input = Upload(samples);
        using var output = new CudaBuffer<double>(length);
        CudaResampler.Interpolate(input, output, factor);
        return DownloadDouble(output);
    }

    static double[] DecimateDouble(double[] samples, int factor)
    {
        int length = CudaResampler.DecimateLength(samples.Length, factor);
        using var input = Upload(samples);
        using var output = new CudaBuffer<double>(length);
        CudaResampler.Decimate(input, output, factor);
        return DownloadDouble(output);
    }

    static double[] ResampleDouble(double[] samples, float rate, float next)
    {
        int length = CudaResampler.ResampleLength(samples.Length, rate, next);
        using var input = Upload(samples);
        using var output = new CudaBuffer<double>(length);
        CudaResampler.Resample(input, output, rate, next);
        return DownloadDouble(output);
    }

    static double[] UpDownDouble(double[] samples, int up, int down, float rate)
    {
        int length = CudaResampler.ResampleUpDownLength(samples.Length, up, down, rate);
        using var input = Upload(samples);
        using var output = new CudaBuffer<double>(length);
        CudaResampler.ResampleUpDown(input, output, up, down, rate);
        return DownloadDouble(output);
    }

    static Half[] InterpolateHalf(Half[] samples, int factor)
    {
        int length = CudaResampler.InterpolateLength(samples.Length, factor);
        using var input = Upload(samples);
        using var output = new CudaBuffer<Half>(length);
        CudaResampler.Interpolate(input, output, factor);
        return Download(output);
    }

    static BFloat16[] InterpolateBFloat(BFloat16[] samples, int factor)
    {
        int length = CudaResampler.InterpolateLength(samples.Length, factor);
        using var input = Upload(samples);
        using var output = new CudaBuffer<BFloat16>(length);
        CudaResampler.Interpolate(input, output, factor);
        return Download(output);
    }

    static Half[] ResampleHalf(Half[] samples, float rate, float next)
    {
        int length = CudaResampler.ResampleLength(samples.Length, rate, next);
        using var input = Upload(samples);
        using var output = new CudaBuffer<Half>(length);
        CudaResampler.Resample(input, output, rate, next);
        return Download(output);
    }

    static BFloat16[] ResampleBFloat(BFloat16[] samples, float rate, float next)
    {
        int length = CudaResampler.ResampleLength(samples.Length, rate, next);
        using var input = Upload(samples);
        using var output = new CudaBuffer<BFloat16>(length);
        CudaResampler.Resample(input, output, rate, next);
        return Download(output);
    }

    static float[] ToFloat(double[] values)
    {
        var output = new float[values.Length];
        for (int i = 0; i < values.Length; i++)
            output[i] = (float)values[i];
        return output;
    }

    static void CrossSpectrum()
    {
        float[] x = new float[1024];
        float[] y = new float[1024];
        for (int i = 0; i < x.Length; i++)
        {
            float chirp = MathF.Sin(2f * MathF.PI * (0.01f * i + 0.00015f * i * i));
            float spread = ((i * 1103515245) & 255) / 128f - 1f;
            x[i] = 0.55f * chirp + 0.45f * spread;
            y[i] = 0.4f * x[i] + 0.2f * MathF.Sin(2f * MathF.PI * 5 * i / x.Length) + 0.15f * (((i * 37) % 19) - 9) / 9f;
        }

        CompareCross("hann", x, y, WindowType.Hann, 256, 128, 512, 16000, 2e-4);
        CompareCross("rect", x, y, WindowType.Rectangular, 128, 64, 0, 0, 2e-4);
        float[] longerX = new float[x.Length * 2];
        float[] longerY = new float[y.Length * 2];
        x.CopyTo(longerX, 0);
        x.CopyTo(longerX, x.Length);
        y.CopyTo(longerY, 0);
        y.CopyTo(longerY, y.Length);
        CompareCross("chunk", longerX, longerY, WindowType.Hann, 64, 32, 128, 8000, 2e-4);

        int quietBins = 64 / 2 + 1;
        float[] zeros = new float[quietBins];
        var quiet = Cross<float>(new float[20], new float[20], WindowType.Hann, 64, 32, 64, 8000);
        Exact("cpsd short real", quiet.Real, zeros);
        Exact("cpsd short imag", quiet.Imag, zeros);
        Exact("coherence short", Coherence<float>(new float[20], new float[20], WindowType.Hann, 64, 32, 64, 8000), zeros);

        Throws<ArgumentException>("cpsd length", () =>
        {
            using var left = Upload(new float[64]);
            using var right = Upload(new float[32]);
            using var real = new CudaBuffer<float>(33);
            using var imag = new CudaBuffer<float>(33);
            CudaSpectral.Cpsd(left, right, real, imag, 32, 16, WindowType.Hann, 64);
        });

        CompareCrossDouble(ToDouble(x), ToDouble(y));

        float[] narrowX = new float[64];
        float[] narrowY = new float[64];
        for (int i = 0; i < narrowX.Length; i++)
        {
            narrowX[i] = 0.25f * (i % 5);
            narrowY[i] = 0.25f * ((i + 1) % 5);
        }

        var wide = Cross<float>(narrowX, narrowY, WindowType.Hann, 32, 16, 64, 8000);
        var half = Cross<Half>(ToHalf(narrowX), ToHalf(narrowY), WindowType.Hann, 32, 16, 64, 8000);
        var bf = Cross<BFloat16>(ToBFloat(narrowX), ToBFloat(narrowY), WindowType.Hann, 32, 16, 64, 8000);
        MatchHalf("half cpsd real", wide.Real, half.Real);
        MatchHalf("half cpsd imag", wide.Imag, half.Imag);
        MatchBFloat("bf16 cpsd real", wide.Real, bf.Real);
        MatchBFloat("bf16 cpsd imag", wide.Imag, bf.Imag);
        MatchHalf("half coherence", Coherence<float>(narrowX, narrowY, WindowType.Hann, 32, 16, 64, 8000), Coherence<Half>(ToHalf(narrowX), ToHalf(narrowY), WindowType.Hann, 32, 16, 64, 8000));
        MatchBFloat("bf16 coherence", Coherence<float>(narrowX, narrowY, WindowType.Hann, 32, 16, 64, 8000), Coherence<BFloat16>(ToBFloat(narrowX), ToBFloat(narrowY), WindowType.Hann, 32, 16, 64, 8000));
        var wideTf = Transfer<float>(narrowX, narrowY, WindowType.Hann, 32, 16, 64, 8000);
        MatchHalf("half tf real", wideTf.Real, Transfer<Half>(ToHalf(narrowX), ToHalf(narrowY), WindowType.Hann, 32, 16, 64, 8000).Real);
        MatchBFloat("bf16 tf imag", wideTf.Imag, Transfer<BFloat16>(ToBFloat(narrowX), ToBFloat(narrowY), WindowType.Hann, 32, 16, 64, 8000).Imag);
    }

    static void CompareCross(string label, float[] x, float[] y, WindowType window, int windowSize, int hop, int fftSize, int samplingRate, double limit)
    {
        var expect = Operation.Cpsd<float>(x, y, windowSize, hop, window, fftSize, samplingRate);
        var got = Cross<float>(x, y, window, windowSize, hop, fftSize, samplingRate);
        Near(label + " cpsd re", got.Real, Split(expect, real: true), limit);
        Near(label + " cpsd im", got.Imag, Split(expect, real: false), limit);
        Near(label + " coherence", Coherence<float>(x, y, window, windowSize, hop, fftSize, samplingRate), Operation.Mscohere<float>(x, y, windowSize, hop, window, fftSize, samplingRate), limit);
        var response = Operation.TfEstimate<float>(x, y, windowSize, hop, window, fftSize, samplingRate);
        var estimated = Transfer<float>(x, y, window, windowSize, hop, fftSize, samplingRate);
        Near(label + " tf re", estimated.Real, Split(response, real: true), limit);
        Near(label + " tf im", estimated.Imag, Split(response, real: false), limit);
    }

    static void CompareCrossDouble(double[] x, double[] y)
    {
        const int windowSize = 256;
        const int hop = 128;
        const int fftSize = 512;
        const int samplingRate = 16000;
        int bins = fftSize / 2 + 1;
        using var left = Upload(x);
        using var right = Upload(y);
        using var real = new CudaBuffer<double>(bins);
        using var imag = new CudaBuffer<double>(bins);
        using var coherence = new CudaBuffer<double>(bins);
        CudaSpectral.Cpsd(left, right, real, imag, windowSize, hop, WindowType.Hann, fftSize, samplingRate);
        var expect = Operation.Cpsd<double>(x, y, windowSize, hop, WindowType.Hann, fftSize, samplingRate);
        NearDouble("cpsd double re", DownloadDouble(real), Split(expect, true), 1e-8);
        NearDouble("cpsd double im", DownloadDouble(imag), Split(expect, false), 1e-8);
        CudaSpectral.Mscohere(left, right, coherence, windowSize, hop, WindowType.Hann, fftSize, samplingRate);
        NearDouble("coherence double", DownloadDouble(coherence), Operation.Mscohere<double>(x, y, windowSize, hop, WindowType.Hann, fftSize, samplingRate), 1e-8);
        CudaSpectral.TfEstimate(left, right, real, imag, windowSize, hop, WindowType.Hann, fftSize, samplingRate);
        var response = Operation.TfEstimate<double>(x, y, windowSize, hop, WindowType.Hann, fftSize, samplingRate);
        NearDouble("tf double re", DownloadDouble(real), Split(response, true), 1e-8);
        NearDouble("tf double im", DownloadDouble(imag), Split(response, false), 1e-8);
    }

    static (float[] Real, float[] Imag) Cross<T>(T[] x, T[] y, WindowType window, int windowSize, int hop, int fftSize, int samplingRate) where T : unmanaged
    {
        int resolved = fftSize == 0 ? Math.Max(2, windowSize.NextPowerOf2) : fftSize;
        int bins = resolved / 2 + 1;
        using var left = Upload(x);
        using var right = Upload(y);
        using var real = new CudaBuffer<T>(bins);
        using var imag = new CudaBuffer<T>(bins);
        CudaSpectral.Cpsd(left, right, real, imag, windowSize, hop, window, fftSize, samplingRate);
        return (AsFloat(Download(real)), AsFloat(Download(imag)));
    }

    static float[] Coherence<T>(T[] x, T[] y, WindowType window, int windowSize, int hop, int fftSize, int samplingRate) where T : unmanaged
    {
        int resolved = fftSize == 0 ? Math.Max(2, windowSize.NextPowerOf2) : fftSize;
        int bins = resolved / 2 + 1;
        using var left = Upload(x);
        using var right = Upload(y);
        using var destination = new CudaBuffer<T>(bins);
        CudaSpectral.Mscohere(left, right, destination, windowSize, hop, window, fftSize, samplingRate);
        return AsFloat(Download(destination));
    }

    static (float[] Real, float[] Imag) Transfer<T>(T[] x, T[] y, WindowType window, int windowSize, int hop, int fftSize, int samplingRate) where T : unmanaged
    {
        int resolved = fftSize == 0 ? Math.Max(2, windowSize.NextPowerOf2) : fftSize;
        int bins = resolved / 2 + 1;
        using var left = Upload(x);
        using var right = Upload(y);
        using var real = new CudaBuffer<T>(bins);
        using var imag = new CudaBuffer<T>(bins);
        CudaSpectral.TfEstimate(left, right, real, imag, windowSize, hop, window, fftSize, samplingRate);
        return (AsFloat(Download(real)), AsFloat(Download(imag)));
    }

    static float[] Split(Vorcyc.Mathematics.Numerics.Complex<float>[] values, bool real)
    {
        var output = new float[values.Length];
        for (int i = 0; i < values.Length; i++)
            output[i] = real ? values[i].Real : values[i].Imaginary;
        return output;
    }

    static double[] Split(Vorcyc.Mathematics.Numerics.Complex<double>[] values, bool real)
    {
        var output = new double[values.Length];
        for (int i = 0; i < values.Length; i++)
            output[i] = real ? values[i].Real : values[i].Imaginary;
        return output;
    }

    static double[] DownloadDouble(CudaBuffer<double> buffer)
    {
        var values = new double[buffer.Length];
        buffer.Download(values);
        return values;
    }

    static float[] Direct<T>(T[] signal, T[] kernel) where T : unmanaged
    {
        using var left = Upload(signal);
        using var right = Upload(kernel);
        using var output = new CudaBuffer<T>(signal.Length + kernel.Length - 1);
        CudaFir.Direct(left, right, output);
        var got = new T[output.Length];
        output.Download(got);
        return AsFloat(got);
    }

    static double[] DirectDouble(double[] signal, double[] kernel)
    {
        using var left = Upload(signal);
        using var right = Upload(kernel);
        using var output = new CudaBuffer<double>(signal.Length + kernel.Length - 1);
        CudaFir.Direct(left, right, output);
        var got = new double[output.Length];
        output.Download(got);
        return got;
    }

    static float[] Apply(CudaBlockConvolver<float> convolver, float[] signal)
    {
        using var input = Upload(signal);
        using var output = new CudaBuffer<float>(signal.Length + convolver.KernelLength - 1);
        convolver.Apply(input, output);
        var got = new float[output.Length];
        output.Download(got);
        return got;
    }

    static double[] Apply(CudaBlockConvolver<double> convolver, double[] signal)
    {
        using var input = Upload(signal);
        using var output = new CudaBuffer<double>(signal.Length + convolver.KernelLength - 1);
        convolver.Apply(input, output);
        var got = new double[output.Length];
        output.Download(got);
        return got;
    }

    static float[] ProcessBlock(CudaBlockConvolver<float> convolver, float[] signal)
    {
        using var input = Upload(signal);
        using var output = new CudaBuffer<float>(signal.Length);
        convolver.Process(input, output);
        var got = new float[signal.Length];
        output.Download(got);
        return got;
    }

    static float[] Run(float[] input, int n, Action<CudaBuffer<float>, CudaBuffer<float>, int> transform)
    {
        using var source = Upload(input);
        using var destination = new CudaBuffer<float>(input.Length);
        transform(source, destination, n);
        var got = new float[input.Length];
        destination.Download(got);
        return got;
    }

    static double[] Run(double[] input, int n, Action<CudaBuffer<double>, CudaBuffer<double>, int> transform)
    {
        using var source = Upload(input);
        using var destination = new CudaBuffer<double>(input.Length);
        transform(source, destination, n);
        var got = new double[input.Length];
        destination.Download(got);
        return got;
    }

    static float[] Run<T>(T[] input, int n, Action<CudaBuffer<T>, CudaBuffer<T>, int> transform) where T : unmanaged
    {
        using var source = Upload(input);
        using var destination = new CudaBuffer<T>(input.Length);
        transform(source, destination, n);
        var got = new T[input.Length];
        destination.Download(got);
        return AsFloat(got);
    }

    static float[] RunMdct(float[] input, int n, bool inverse, Action<CudaBuffer<float>, CudaBuffer<float>, int> transform)
    {
        int outputLength = inverse ? input.Length * 2 : input.Length / 2;
        using var source = Upload(input);
        using var destination = new CudaBuffer<float>(outputLength);
        transform(source, destination, n);
        var got = new float[outputLength];
        destination.Download(got);
        return got;
    }

    static double[] RunMdct(double[] input, int n, bool inverse, Action<CudaBuffer<double>, CudaBuffer<double>, int> transform)
    {
        int outputLength = inverse ? input.Length * 2 : input.Length / 2;
        using var source = Upload(input);
        using var destination = new CudaBuffer<double>(outputLength);
        transform(source, destination, n);
        var got = new double[outputLength];
        destination.Download(got);
        return got;
    }

    static float[] HostDct<TDct>(TDct dct, float[] input, int rows, Action<TDct, float[], float[]> call)
    {
        int n = input.Length / rows;
        var output = new float[input.Length];
        var row = new float[n];
        var transformed = new float[n];
        for (int r = 0; r < rows; r++)
        {
            input.AsSpan(r * n, n).CopyTo(row);
            call(dct, row, transformed);
            transformed.CopyTo(output.AsSpan(r * n, n));
        }

        return output;
    }

    static float[] HostMdct(MdctFp32 mdct, float[] input, bool inverse, bool normalized)
    {
        int n = mdct.Size;
        int rows = inverse ? input.Length / n : input.Length / (2 * n);
        int outRow = inverse ? n * 2 : n;
        var output = new float[rows * outRow];
        var row = new float[inverse ? n : n * 2];
        var transformed = new float[outRow];
        for (int r = 0; r < rows; r++)
        {
            input.AsSpan(r * row.Length, row.Length).CopyTo(row);
            if (!inverse && !normalized)
                mdct.Direct(row, transformed);
            else if (!inverse)
                mdct.DirectNorm(row, transformed);
            else if (!normalized)
                mdct.Inverse(row, transformed);
            else
                mdct.InverseNorm(row, transformed);
            transformed.CopyTo(output.AsSpan(r * outRow, outRow));
        }

        return output;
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

    static double[] HostMdctDouble(double[] input, int n, bool inverse)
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
            double[] transformed = HostDct4(temp, n, normalize: false);
            transformed.CopyTo(output.AsSpan(row * n, n));
        }

        return output;
    }

    static double[] HostMfcc(double[] signal, int frameSize, int hop, int fftSize, int samplingRate, int filters, int coefficients)
    {
        int frames = (signal.Length - frameSize) / hop + 1;
        int bins = fftSize / 2 + 1;
        var frequencies = FilterBanks.MelBands(filters, samplingRate);
        float[][] bank = FilterBanks.Triangular(fftSize, samplingRate, frequencies, mapper: Scale.HerzToMel);
        float[] window = WindowBuilder.OfType(WindowType.Hamming, frameSize);
        var fft = new RealFft<double>(fftSize);
        var block = new double[fftSize];
        var real = new double[bins];
        var imag = new double[bins];
        var mel = new double[filters];
        var output = new double[frames * coefficients];
        for (int frame = 0; frame < frames; frame++)
        {
            Array.Clear(block);
            for (int sample = 0; sample < frameSize; sample++)
                block[sample] = signal[frame * hop + sample] * window[sample];
            fft.Direct(block, real, imag);
            for (int filter = 0; filter < filters; filter++)
            {
                double energy = 0;
                for (int bin = 0; bin < bins; bin++)
                    energy += bank[filter][bin] * (real[bin] * real[bin] + imag[bin] * imag[bin]);
                mel[filter] = Math.Log10(Math.Max(energy, float.Epsilon));
            }

            double[] cepstrum = HostDct2(mel, filters, inverse: false, normalize: true);
            cepstrum.AsSpan(0, coefficients).CopyTo(output.AsSpan(frame * coefficients, coefficients));
        }

        return output;
    }

    static double[] Mfcc(double[] signal, int frameSize, int hop, int fftSize, int samplingRate, int filters, int coefficients)
    {
        int frames = CudaSpectral.MfccFrames(signal.Length, frameSize, hop);
        using var input = Upload(signal);
        using var output = new CudaBuffer<double>(frames * coefficients);
        CudaSpectral.Mfcc(input, output, frameSize, hop, fftSize, samplingRate, filters, coefficients);
        var got = new double[output.Length];
        output.Download(got);
        return got;
    }

    static float[] Mfcc<T>(T[] signal, int frameSize, int hop, int fftSize, int samplingRate, int filters, int coefficients) where T : unmanaged
    {
        int frames = CudaSpectral.MfccFrames(signal.Length, frameSize, hop);
        using var input = Upload(signal);
        using var output = new CudaBuffer<T>(frames * coefficients);
        CudaSpectral.Mfcc(input, output, frameSize, hop, fftSize, samplingRate, filters, coefficients);
        var got = new T[output.Length];
        output.Download(got);
        return AsFloat(got);
    }

    static void MatchHalf(string label, float[] wide, float[] narrowBits)
    {
        _checked++;
        var rounded = new Half[wide.Length];
        for (int i = 0; i < wide.Length; i++)
            rounded[i] = (Half)wide[i];
        for (int i = 0; i < wide.Length; i++)
        {
            ushort expect = BitConverter.HalfToUInt16Bits(rounded[i]);
            ushort got = BitConverter.HalfToUInt16Bits((Half)narrowBits[i]);
            if (expect != got)
            {
                Fail(label + " [" + i.ToString() + "] got " + narrowBits[i].ToString() + " expect " + ((float)rounded[i]).ToString());
                return;
            }
        }
    }

    static void MatchBFloat(string label, float[] wide, float[] narrowBits)
    {
        _checked++;
        for (int i = 0; i < wide.Length; i++)
        {
            float expect = BFloat16.FromSingle(wide[i]).ToSingle();
            if (BitConverter.SingleToUInt32Bits(expect) != BitConverter.SingleToUInt32Bits(narrowBits[i]))
            {
                Fail(label + " [" + i.ToString() + "] got " + narrowBits[i].ToString() + " expect " + expect.ToString());
                return;
            }
        }
    }

    static float[] AsFloat<T>(T[] values) where T : unmanaged
    {
        if (values is float[] single)
            return single;
        var output = new float[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] is Half half)
                output[i] = (float)half;
            else if (values[i] is BFloat16 bf)
                output[i] = bf.ToSingle();
            else
                output[i] = (float)(double)(object)values[i]!;
        }

        return output;
    }

    static Half[] ToHalf(float[] values)
    {
        var output = new Half[values.Length];
        for (int i = 0; i < values.Length; i++)
            output[i] = (Half)values[i];
        return output;
    }

    static BFloat16[] ToBFloat(float[] values)
    {
        var output = new BFloat16[values.Length];
        for (int i = 0; i < values.Length; i++)
            output[i] = BFloat16.FromSingle(values[i]);
        return output;
    }

    static double[] ToDouble(float[] values)
    {
        var output = new double[values.Length];
        for (int i = 0; i < values.Length; i++)
            output[i] = values[i];
        return output;
    }

    static float[] Concat(float[] left, float[] right)
    {
        var output = new float[left.Length + right.Length];
        left.CopyTo(output, 0);
        right.CopyTo(output, left.Length);
        return output;
    }

    static CudaBuffer<T> Upload<T>(T[] values) where T : unmanaged
    {
        var buffer = new CudaBuffer<T>(values.Length);
        buffer.Upload(values);
        return buffer;
    }

    static void ExactDouble(string label, double[] got, double[] expect)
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

    static void NearDouble(string label, double[] got, double[] expect, double relLimit)
    {
        _checked++;
        double num = 0, den = 0, max = 0;
        int at = 0;
        for (int i = 0; i < got.Length; i++)
        {
            double delta = got[i] - expect[i];
            double abs = Math.Abs(delta);
            if (abs > max)
            {
                max = abs;
                at = i;
            }

            num += delta * delta;
            den += expect[i] * expect[i];
        }

        double rel = den == 0 ? Math.Sqrt(num) : Math.Sqrt(num / den);
        if (rel > _worst)
            _worst = rel;
        if (rel > relLimit)
            Fail(label + " rel=" + rel.ToString("E3") + " maxAbs=" + max.ToString("E3") + " at " + at.ToString()
                + " got=" + got[at].ToString() + " expect=" + expect[at].ToString());
    }
}
