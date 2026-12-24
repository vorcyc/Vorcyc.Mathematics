using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Cuda;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

static partial class CudaExtensionTest
{
    static void SpectraAndFeatures()
    {
        float[] signal = SpectrumSignal(256);
        ComparePmtm("pmtm", signal, 0);
        ComparePmtm("pmtm rate", signal, 8000);
        CompareAr("yule", signal, 0, 0);
        CompareAr("yule rate", signal, 0, 16000);
        CompareAr("burg", signal, 1, 0);
        CompareAr("burg rate", signal, 1, 8000);
        CompareAr("cov", signal, 2, 0);
        CompareAr("cov rate", signal, 2, 8000);
        CompareLomb("lomb", signal, false, false);
        CompareLomb("lomb mean", signal, true, false);
        CompareLomb("lomb norm", signal, false, true);
        CompareLomb("lomb both", signal, true, true);

        double[] wide = ToDouble(signal);
        ComparePmtmDouble(wide, 0);
        ComparePmtmDouble(wide, 8000);
        CompareArDouble(wide, 0, 0);
        CompareArDouble(wide, 1, 8000);
        CompareArDouble(wide, 2, 0);
        CompareLombDouble(wide, true, true);

        CompareCepstra(signal);
        CompareCepstraDouble(wide);
        CompareHartley(signal);
        CompareHartleyDouble(wide);
        CompareGoertzel(signal);
        CompareGoertzelDouble(wide);
        CompareDct1(signal);
        CompareDct1Double(wide);

        CompareFeatures(signal);
        CompareNarrow(signal);

        Throws<ArgumentOutOfRangeException>("ar order", () =>
        {
            using var input = Upload(signal);
            using var output = new CudaBuffer<float>(33);
            CudaSpectral.Pyulear(input, output, 0, 64);
        });
        Throws<ArgumentException>("feature short", () =>
        {
            using var input = Upload(new float[8]);
            using var output = new CudaBuffer<float>(16);
            CudaFeatures.Lpc(input, output, 32, 16, 4);
        });
        Throws<ArgumentException>("spectrum short", () =>
        {
            using var input = Upload(signal);
            using var output = new CudaBuffer<float>(2);
            CudaSpectral.Pyulear(input, output, 8, 64);
        });
        Throws<ArgumentOutOfRangeException>("dct1 length", () =>
        {
            using var input = Upload(new float[513]);
            using var output = new CudaBuffer<float>(513);
            CudaDct.Dct1(input, output, 513);
        });
    }

    static float[] SpectrumSignal(int n)
    {
        var x = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            x[i] = MathF.Sin(2f * MathF.PI * 5f * t) + 0.35f * MathF.Sin(2f * MathF.PI * 17f * t) + 0.15f * MathF.Cos(2f * MathF.PI * 3f * i / 29f);
        }

        return x;
    }

    static void ComparePmtm(string label, float[] signal, int samplingRate)
    {
        float[] expect = Operation.Pmtm<float>(signal, 4.0, 0, 64, 32, 128, samplingRate);
        using var input = Upload(signal);
        using var output = new CudaBuffer<float>(expect.Length);
        CudaSpectral.Pmtm(input, output, 4.0, 0, 64, 32, 128, samplingRate);
        var got = new float[expect.Length];
        output.Download(got);
        Near(label, got, expect, Limit(signal.Length));
    }

    static void ComparePmtmDouble(double[] signal, int samplingRate)
    {
        double[] expect = Operation.Pmtm<double>(signal, 4.0, 0, 64, 32, 128, samplingRate);
        using var input = Upload(signal);
        using var output = new CudaBuffer<double>(expect.Length);
        CudaSpectral.Pmtm(input, output, 4.0, 0, 64, 32, 128, samplingRate);
        var got = new double[expect.Length];
        output.Download(got);
        NearDouble("pmtm double " + samplingRate.ToString(), got, expect, 1e-8);
    }

    static void CompareAr(string label, float[] signal, int method, int samplingRate)
    {
        float[] expect = method switch
        {
            1 => Operation.Pburg<float>(signal, 8, 64, samplingRate),
            2 => Operation.Pcov<float>(signal, 8, 64, samplingRate),
            _ => Operation.Pyulear<float>(signal, 8, 64, samplingRate)
        };
        using var input = Upload(signal);
        using var output = new CudaBuffer<float>(expect.Length);
        if (method == 1)
            CudaSpectral.Pburg(input, output, 8, 64, samplingRate);
        else if (method == 2)
            CudaSpectral.Pcov(input, output, 8, 64, samplingRate);
        else
            CudaSpectral.Pyulear(input, output, 8, 64, samplingRate);
        var got = new float[expect.Length];
        output.Download(got);
        Near(label, got, expect, Limit(signal.Length));
    }

    static void CompareArDouble(double[] signal, int method, int samplingRate)
    {
        double[] expect = method switch
        {
            1 => Operation.Pburg<double>(signal, 8, 64, samplingRate),
            2 => Operation.Pcov<double>(signal, 8, 64, samplingRate),
            _ => Operation.Pyulear<double>(signal, 8, 64, samplingRate)
        };
        using var input = Upload(signal);
        using var output = new CudaBuffer<double>(expect.Length);
        if (method == 1)
            CudaSpectral.Pburg(input, output, 8, 64, samplingRate);
        else if (method == 2)
            CudaSpectral.Pcov(input, output, 8, 64, samplingRate);
        else
            CudaSpectral.Pyulear(input, output, 8, 64, samplingRate);
        var got = new double[expect.Length];
        output.Download(got);
        NearDouble("ar double " + method.ToString(), got, expect, 1e-8);
    }

    static void CompareLomb(string label, float[] signal, bool subtractMean, bool normalize)
    {
        var times = new float[signal.Length];
        var freqs = new float[24];
        for (int i = 0; i < times.Length; i++)
            times[i] = i * 0.01f;
        for (int i = 0; i < freqs.Length; i++)
            freqs[i] = 0.2f + i * 0.15f;
        float[] expect = Operation.LombScargle<float>(times, signal, freqs, subtractMean, normalize);
        using var timeBuffer = Upload(times);
        using var sampleBuffer = Upload(signal);
        using var freqBuffer = Upload(freqs);
        using var output = new CudaBuffer<float>(freqs.Length);
        CudaSpectral.LombScargle(timeBuffer, sampleBuffer, freqBuffer, output, subtractMean, normalize);
        var got = new float[freqs.Length];
        output.Download(got);
        Near(label, got, expect, Limit(signal.Length));
    }

    static void CompareLombDouble(double[] signal, bool subtractMean, bool normalize)
    {
        var times = new double[signal.Length];
        var freqs = new double[24];
        for (int i = 0; i < times.Length; i++)
            times[i] = i * 0.01;
        for (int i = 0; i < freqs.Length; i++)
            freqs[i] = 0.2 + i * 0.15;
        double[] expect = Operation.LombScargle<double>(times, signal, freqs, subtractMean, normalize);
        using var timeBuffer = Upload(times);
        using var sampleBuffer = Upload(signal);
        using var freqBuffer = Upload(freqs);
        using var output = new CudaBuffer<double>(freqs.Length);
        CudaSpectral.LombScargle(timeBuffer, sampleBuffer, freqBuffer, output, subtractMean, normalize);
        var got = new double[freqs.Length];
        output.Download(got);
        NearDouble("lomb double", got, expect, 1e-8);
    }

    static void CompareCepstra(float[] source)
    {
        float[] signal = new float[64];
        source.AsSpan(0, 64).CopyTo(signal);
        var transform = new CepstralTransformFp32(32, 64);
        var expect = new float[32];
        float delay = transform.ComplexCepstrum(signal, expect, true);
        using var input = Upload(signal);
        using var output = new CudaBuffer<float>(32);
        float gotDelay = CudaSpectral.ComplexCepstrum(input, output, true);
        var got = new float[32];
        output.Download(got);
        Near("complex cepstrum", got, expect, Limit(64));
        Close("complex delay", gotDelay, delay, 1e-4, 1e-4);

        var inverseExpect = new float[64];
        transform.InverseComplexCepstrum(expect, inverseExpect, true, delay);
        using var inverseOut = new CudaBuffer<float>(64);
        CudaSpectral.InverseComplexCepstrum(output, inverseOut, true, gotDelay);
        var inverseGot = new float[64];
        inverseOut.Download(inverseGot);
        Near("inverse cepstrum", inverseGot, inverseExpect, Limit(64));

        var powerExpect = new float[32];
        transform.PowerCepstrum(signal, powerExpect, true);
        using var powerOut = new CudaBuffer<float>(32);
        CudaSpectral.PowerCepstrum(input, powerOut, true);
        var powerGot = new float[32];
        powerOut.Download(powerGot);
        Near("power cepstrum", powerGot, powerExpect, Limit(64));

        var phaseExpect = new float[32];
        transform.PhaseCepstrum(signal, phaseExpect, true);
        using var phaseOut = new CudaBuffer<float>(32);
        CudaSpectral.PhaseCepstrum(input, phaseOut, true);
        var phaseGot = new float[32];
        phaseOut.Download(phaseGot);
        Near("phase cepstrum", phaseGot, phaseExpect, Limit(64));

        var rawExpect = new float[32];
        transform.ComplexCepstrum(signal, rawExpect, false);
        using var rawOut = new CudaBuffer<float>(32);
        CudaSpectral.ComplexCepstrum(input, rawOut, false);
        var rawGot = new float[32];
        rawOut.Download(rawGot);
        Near("complex cepstrum raw", rawGot, rawExpect, Limit(64));
    }

    static void CompareCepstraDouble(double[] source)
    {
        var signal = new double[64];
        source.AsSpan(0, 64).CopyTo(signal);
        using var input = Upload(signal);
        using var output = new CudaBuffer<double>(32);
        CudaSpectral.ComplexCepstrum(input, output, true);
        var got = new double[32];
        output.Download(got);
        NearDouble("complex cepstrum double", got, ReferenceComplexCepstrum(signal), 1e-8);
    }

    static void CompareHartley(float[] source)
    {
        float[] signal = new float[64];
        source.AsSpan(0, 64).CopyTo(signal);
        var transform = new HartleyTransformFp32(32);
        float[] row = new float[32];
        signal.AsSpan(0, 32).CopyTo(row);
        var expect = (float[])row.Clone();
        transform.Direct(expect);
        using var input = Upload(row);
        using var output = new CudaBuffer<float>(32);
        CudaSpectral.Hartley(input, output, 32);
        var got = new float[32];
        output.Download(got);
        Near("hartley", got, expect, Limit(32));

        var inverse = (float[])expect.Clone();
        transform.InverseNorm(inverse);
        using var restored = new CudaBuffer<float>(32);
        CudaSpectral.HartleyInverseNorm(output, restored, 32);
        var gotInverse = new float[32];
        restored.Download(gotInverse);
        Near("hartley inverse norm", gotInverse, inverse, Limit(32));

        var rows = new float[64];
        signal.CopyTo(rows, 0);
        var rowExpect = new float[64];
        for (int r = 0; r < 2; r++)
        {
            var piece = new float[32];
            rows.AsSpan(r * 32, 32).CopyTo(piece);
            transform.Direct(piece);
            piece.CopyTo(rowExpect, r * 32);
        }

        using var rowInput = Upload(rows);
        using var rowOutput = new CudaBuffer<float>(64);
        CudaSpectral.Hartley(rowInput, rowOutput, 32);
        var rowGot = new float[64];
        rowOutput.Download(rowGot);
        Near("hartley rows", rowGot, rowExpect, Limit(64));
    }

    static void CompareHartleyDouble(double[] source)
    {
        var row = new float[32];
        for (int i = 0; i < 32; i++)
            row[i] = (float)source[i];
        var wide = ToDouble(row);
        using var input = Upload(wide);
        using var output = new CudaBuffer<double>(32);
        CudaSpectral.Hartley(input, output, 32);
        var got = new double[32];
        output.Download(got);
        NearDouble("hartley double", got, ReferenceHartley(wide), 1e-8);
    }

    static void CompareGoertzel(float[] signal)
    {
        var goertzel = new GoertzelFp32(64);
        var expectReal = new float[33];
        var expectImag = new float[33];
        for (int k = 0; k < 33; k++)
        {
            var bin = goertzel.Direct(signal.AsSpan(0, 64), k);
            expectReal[k] = bin.Real;
            expectImag[k] = bin.Imaginary;
        }

        using var input = Upload(signal.AsSpan(0, 64).ToArray());
        using var real = new CudaBuffer<float>(33);
        using var imag = new CudaBuffer<float>(33);
        CudaSpectral.Goertzel(input, real, imag, 64);
        var gotReal = new float[33];
        var gotImag = new float[33];
        real.Download(gotReal);
        imag.Download(gotImag);
        Near("goertzel real", gotReal, expectReal, Limit(64));
        Near("goertzel imag", gotImag, expectImag, Limit(64));

        float[] shorter = signal.AsSpan(0, 40).ToArray();
        var shortExpect = goertzel.Direct(shorter, 5);
        using var shortInput = Upload(shorter);
        using var shortReal = new CudaBuffer<float>(6);
        using var shortImag = new CudaBuffer<float>(6);
        CudaSpectral.Goertzel(shortInput, shortReal, shortImag, 64);
        var shortGot = new float[6];
        var shortGotImag = new float[6];
        shortReal.Download(shortGot);
        shortImag.Download(shortGotImag);
        Near("goertzel short", new[] { shortGot[5] }, new[] { shortExpect.Real }, Limit(64));
        Near("goertzel short imag", new[] { shortGotImag[5] }, new[] { shortExpect.Imaginary }, Limit(64));
    }

    static void CompareGoertzelDouble(double[] signal)
    {
        using var input = Upload(signal.AsSpan(0, 64).ToArray());
        using var real = new CudaBuffer<double>(8);
        using var imag = new CudaBuffer<double>(8);
        CudaSpectral.Goertzel(input, real, imag, 64);
        var gotReal = new double[8];
        var gotImag = new double[8];
        real.Download(gotReal);
        imag.Download(gotImag);
        var expectRealWide = new double[8];
        var expectImagWide = new double[8];
        double[] goertzelInput = signal.AsSpan(0, 64).ToArray();
        for (int k = 0; k < 8; k++)
            ReferenceGoertzel(goertzelInput, 64, k, out expectRealWide[k], out expectImagWide[k]);
        NearDouble("goertzel double real", gotReal, expectRealWide, 1e-8);
        NearDouble("goertzel double imag", gotImag, expectImagWide, 1e-8);
    }

    static void CompareDct1(float[] source)
    {
        float[] signal = new float[16];
        source.AsSpan(0, 16).CopyTo(signal);
        var dct = new Vorcyc.Mathematics.SignalProcessing.Transforms.Dct1Fp32(16);
        CheckDct1("dct1", signal, dct.Direct);
        CheckDct1("dct1 norm", signal, dct.DirectNorm);
        CheckDct1("idct1", signal, dct.Inverse);
        CheckDct1("idct1 norm", signal, dct.InverseNorm);

        float[] rows = new float[32];
        source.AsSpan(0, 32).CopyTo(rows);
        var expect = new float[32];
        for (int r = 0; r < 2; r++)
        {
            var piece = new float[16];
            rows.AsSpan(r * 16, 16).CopyTo(piece);
            var dest = new float[16];
            dct.Direct(piece, dest);
            dest.CopyTo(expect, r * 16);
        }

        using var input = Upload(rows);
        using var output = new CudaBuffer<float>(32);
        CudaDct.Dct1(input, output, 16);
        var got = new float[32];
        output.Download(got);
        Near("dct1 rows", got, expect, Limit(32));
    }

    static void CheckDct1(string label, float[] signal, Action<float[], float[], ComputingContext?> run)
    {
        var expect = new float[signal.Length];
        run(signal, expect, null);
        using var input = Upload(signal);
        using var output = new CudaBuffer<float>(signal.Length);
        if (label == "dct1")
            CudaDct.Dct1(input, output, signal.Length);
        else if (label == "dct1 norm")
            CudaDct.Dct1Norm(input, output, signal.Length);
        else if (label == "idct1")
            CudaDct.Idct1(input, output, signal.Length);
        else
            CudaDct.Idct1Norm(input, output, signal.Length);
        var got = new float[signal.Length];
        output.Download(got);
        Near(label, got, expect, Limit(signal.Length));
    }

    static void CompareDct1Double(double[] source)
    {
        float[] signal = new float[16];
        for (int i = 0; i < 16; i++)
            signal[i] = (float)source[i];
        using var input = Upload(ToDouble(signal));
        using var output = new CudaBuffer<double>(16);
        CudaDct.Dct1Norm(input, output, 16);
        var got = new double[16];
        output.Download(got);
        NearDouble("dct1 double", got, ReferenceDct1Norm(ToDouble(signal)), 1e-8);
    }

    static void CompareFeatures(float[] signal)
    {
        float[] audio = SpectrumSignal(400);
        float[] expectLpc = ReferenceLpc(audio, 64, 32, 8, 0f);
        using var input = Upload(audio);
        using var output = new CudaBuffer<float>(expectLpc.Length);
        CudaFeatures.Lpc(input, output, 64, 32, 8);
        var got = new float[expectLpc.Length];
        output.Download(got);
        Near("lpc", got, expectLpc, Limit(audio.Length));

        float[] expectPre = ReferenceLpc(audio, 64, 32, 8, 0.97f);
        using var preOut = new CudaBuffer<float>(expectPre.Length);
        CudaFeatures.Lpc(input, preOut, 64, 32, 8, WindowType.Rectangular, 0.97f);
        var gotPre = new float[expectPre.Length];
        preOut.Download(gotPre);
        Near("lpc preemphasis", gotPre, expectPre, Limit(audio.Length));

        CompareLpcc(audio, input, 0);
        CompareLpcc(audio, input, 22);

        var chroma = new ChromaExtractorFp32(new ChromaOptions
        {
            SamplingRate = 8000,
            FrameSize = 64,
            HopSize = 32,
            FeatureCount = 12,
            Window = WindowType.Hann,
            FftSize = 128
        });
        float[] expectChroma = FlattenFeatures(chroma.ComputeFrom(audio));
        using var chromaOut = new CudaBuffer<float>(expectChroma.Length);
        CudaFeatures.Chroma(input, chromaOut, 64, 32, 128, 8000);
        var gotChroma = new float[expectChroma.Length];
        chromaOut.Download(gotChroma);
        Near("chroma", gotChroma, expectChroma, Limit(audio.Length));

        CompareFilterbank(audio, input);
        CompareLongFeatures(audio);

        double[] wide = ToDouble(audio);
        using var wideInput = Upload(wide);
        using var wideOut = new CudaBuffer<double>(expectLpc.Length);
        CudaFeatures.Lpc(wideInput, wideOut, 64, 32, 8);
        var gotWide = new double[expectLpc.Length];
        wideOut.Download(gotWide);
        NearDouble("lpc double", gotWide, ReferenceLpcDouble(audio), 1e-8);
    }

    static void CompareLpcc(float[] audio, CudaBuffer<float> input, int lifter)
    {
        float[] expect = ReferenceLpcc(audio, 64, 32, 13, 8, lifter);
        using var output = new CudaBuffer<float>(expect.Length);
        CudaFeatures.Lpcc(input, output, 64, 32, 13, 8, lifter);
        var got = new float[expect.Length];
        output.Download(got);
        NearFinite("lpcc " + lifter.ToString(), got, expect, Limit(audio.Length));
    }

    static void Dft(double[] re, double[] im, bool inverse)
    {
        int n = re.Length;
        var outRe = new double[n];
        var outIm = new double[n];
        double sign = inverse ? 1.0 : -1.0;
        for (int k = 0; k < n; k++)
        {
            double sumRe = 0.0;
            double sumIm = 0.0;
            for (int t = 0; t < n; t++)
            {
                double angle = sign * 2.0 * Math.PI * k * t / n;
                double cosine = Math.Cos(angle);
                double sine = Math.Sin(angle);
                sumRe += re[t] * cosine - im[t] * sine;
                sumIm += re[t] * sine + im[t] * cosine;
            }

            outRe[k] = inverse ? sumRe / n : sumRe;
            outIm[k] = inverse ? sumIm / n : sumIm;
        }

        outRe.CopyTo(re, 0);
        outIm.CopyTo(im, 0);
    }

    static double[] ReferenceComplexCepstrum(double[] signal)
    {
        int n = 64;
        var re = new double[n];
        var im = new double[n];
        signal.AsSpan(0, n).CopyTo(re);
        Dft(re, im, inverse: false);
        var unwrapped = new double[n];
        double offset = 0.0;
        double prev = Math.Atan2(im[0], re[0]);
        for (int i = 1; i < n; i++)
        {
            double phase = Math.Atan2(im[i], re[i]);
            double delta = phase - prev;
            if (delta > Math.PI)
                offset -= 2.0 * Math.PI;
            else if (delta < -Math.PI)
                offset += 2.0 * Math.PI;
            unwrapped[i] = phase + offset;
            prev = phase;
        }

        int mid = n / 2;
        double delay = Math.Round(unwrapped[mid] / Math.PI, MidpointRounding.ToEven);
        for (int i = 0; i < n; i++)
        {
            unwrapped[i] -= Math.PI * delay * i / mid;
            double mag = Math.Sqrt(re[i] * re[i] + im[i] * im[i]);
            re[i] = Math.Log(mag + double.Epsilon);
            im[i] = unwrapped[i];
        }

        Dft(re, im, inverse: true);
        var cepstrum = new double[32];
        re.AsSpan(0, 32).CopyTo(cepstrum);
        return cepstrum;
    }

    static double[] ReferenceHartley(double[] row)
    {
        int n = row.Length;
        var re = new double[n];
        var im = new double[n];
        row.CopyTo(re, 0);
        Dft(re, im, inverse: false);
        var result = new double[n];
        for (int i = 0; i < n; i++)
            result[i] = re[i] - im[i];
        return result;
    }

    static void ReferenceGoertzel(double[] input, int fftSize, int bin, out double real, out double imag)
    {
        double coeff = 2.0 * Math.Cos(2.0 * Math.PI * bin / fftSize);
        double s1 = 0.0;
        double s2 = 0.0;
        for (int i = 0; i < fftSize; i++)
        {
            double sample = i < input.Length ? input[i] : 0.0;
            double s = sample + s1 * coeff - s2;
            s2 = s1;
            s1 = s;
        }

        double angle = 2.0 * Math.PI * bin / fftSize;
        real = Math.Cos(angle) * s1 - s2;
        imag = Math.Sin(angle) * s1;
    }

    static double[] ReferenceDct1Norm(double[] input)
    {
        int n = input.Length;
        double sqrt2 = Math.Sqrt(2.0);
        double norm0 = 0.5 * Math.Sqrt(1.0 / (n - 1));
        double norm = norm0 * sqrt2;
        var output = new double[n];
        for (int k = 0; k < n; k++)
        {
            double sum = (k & 1) == 0
                ? (input[0] + input[n - 1]) * sqrt2
                : (input[0] - input[n - 1]) * sqrt2;
            for (int j = 1; j < n - 1; j++)
                sum += input[j] * 2.0 * Math.Cos(Math.PI * j * k / (n - 1));
            if (k > 0 && k < n - 1)
                sum *= norm;
            output[k] = sum;
        }

        output[0] *= norm0;
        output[n - 1] *= norm0;
        return output;
    }

    static void NearFinite(string label, float[] got, float[] expect, double relLimit)
    {
        if (got.Length != expect.Length)
        {
            Fail(label + " length " + got.Length.ToString() + " expect " + expect.Length.ToString());
            return;
        }

        var finiteGot = new List<float>();
        var finiteExpect = new List<float>();
        for (int i = 0; i < got.Length; i++)
        {
            bool gotNan = float.IsNaN(got[i]);
            bool expectNan = float.IsNaN(expect[i]);
            if (gotNan != expectNan || float.IsInfinity(got[i]) != float.IsInfinity(expect[i])
                || (float.IsInfinity(got[i]) && got[i] != expect[i]))
            {
                Fail(label + " [" + i.ToString() + "] got " + got[i].ToString() + " expect " + expect[i].ToString());
                return;
            }

            if (!gotNan && !float.IsInfinity(got[i]))
            {
                finiteGot.Add(got[i]);
                finiteExpect.Add(expect[i]);
            }
        }

        Near(label, finiteGot.ToArray(), finiteExpect.ToArray(), relLimit);
    }

    static float[] ReferenceLpc(float[] signal, int frameSize, int hop, int order, float preEmphasis)
    {
        int frames = CudaFeatures.Frames(signal.Length, frameSize, hop);
        var result = new float[frames * (order + 1)];
        for (int frame = 0; frame < frames; frame++)
        {
            var samples = PreparedFrame(signal, frameSize, hop, frame, preEmphasis);
            LevinsonFloat(samples, order, out float[] coeff, out float err);
            result[frame * (order + 1)] = err;
            for (int k = 1; k <= order; k++)
                result[frame * (order + 1) + k] = coeff[k];
        }

        return result;
    }

    static float[] ReferenceLpcc(float[] signal, int frameSize, int hop, int featureCount, int order, int lifterSize)
    {
        int frames = CudaFeatures.Frames(signal.Length, frameSize, hop);
        var result = new float[frames * featureCount];
        int plen = order + 1;
        for (int frame = 0; frame < frames; frame++)
        {
            var samples = PreparedFrame(signal, frameSize, hop, frame, 0f);
            LevinsonFloat(samples, order, out float[] coeff, out float gain);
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

            cep.CopyTo(result, frame * featureCount);
        }

        return result;
    }

    static float[] PreparedFrame(float[] signal, int frameSize, int hop, int frame, float preEmphasis)
    {
        int start = frame * hop;
        var samples = new float[frameSize];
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

            samples[s] = sample;
        }

        return samples;
    }

    static void LevinsonFloat(float[] frame, int order, out float[] coeff, out float err)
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
            for (int n = 0; n <= step / 2; n++)
            {
                float left = coeff[n];
                float right = coeff[step - n];
                coeff[n] = left + lambda * right;
                coeff[step - n] = right + lambda * left;
            }

            err *= 1f - lambda * lambda;
        }
    }

    static double[] ReferenceLpcDouble(float[] audio)
    {
        int frameSize = 64;
        int hop = 32;
        int order = 8;
        int frames = CudaFeatures.Frames(audio.Length, frameSize, hop);
        var result = new double[frames * (order + 1)];
        for (int frame = 0; frame < frames; frame++)
        {
            int start = frame * hop;
            var lags = new double[order + 1];
            for (int lag = 0; lag <= order; lag++)
            {
                double sum = 0;
                for (int n = lag; n < frameSize; n++)
                    sum += (double)audio[start + n] * audio[start + n - lag];
                lags[lag] = sum;
            }

            var coeff = new double[order + 1];
            coeff[0] = 1;
            double err = lags[0];
            for (int step = 1; step <= order; step++)
            {
                double lambda = 0;
                for (int j = 0; j < step; j++)
                    lambda -= coeff[j] * lags[step - j];
                lambda /= err;
                for (int n = 0; n <= step / 2; n++)
                {
                    double left = coeff[n];
                    double right = coeff[step - n];
                    coeff[n] = left + lambda * right;
                    coeff[step - n] = right + lambda * left;
                }

                err *= 1.0 - lambda * lambda;
            }

            result[frame * (order + 1)] = err;
            for (int k = 1; k <= order; k++)
                result[frame * (order + 1) + k] = coeff[k];
        }

        return result;
    }

    static void CompareFilterbank(float[] audio, CudaBuffer<float> input)
    {
        int frameSize = 64;
        int hop = 32;
        int fftSize = 128;
        int bins = fftSize / 2 + 1;
        int filters = 6;
        var weights = new float[filters * bins];
        for (int f = 0; f < filters; f++)
        {
            for (int b = 0; b < bins; b++)
                weights[f * bins + b] = (b >= f * 4 && b < f * 4 + 8) ? 0.25f : 0f;
        }

        float[] window = WindowBuilder.OfType(WindowType.Hann, frameSize);
        foreach (var spectrum in new[] { FilterbankSpectrum.Power, FilterbankSpectrum.Magnitude, FilterbankSpectrum.PowerNormalized, FilterbankSpectrum.MagnitudeNormalized })
        {
            foreach (var nonlinearity in new[] { FilterbankNonlinearity.None, FilterbankNonlinearity.Natural, FilterbankNonlinearity.Log10, FilterbankNonlinearity.Decibel, FilterbankNonlinearity.CubeRoot })
            {
                float[] expect = HostFilterbank(audio, frameSize, hop, fftSize, window, weights, filters, spectrum, nonlinearity, 0f);
                using var weightBuffer = Upload(weights);
                using var output = new CudaBuffer<float>(expect.Length);
                CudaFeatures.FilterbankFeatures(input, output, frameSize, hop, fftSize, window, false, weightBuffer, filters, spectrum, nonlinearity);
                var got = new float[expect.Length];
                output.Download(got);
                Near("filterbank " + spectrum.ToString() + " " + nonlinearity.ToString(), got, expect, Limit(audio.Length));
            }
        }

        float[] expectPre = HostFilterbank(audio, frameSize, hop, fftSize, window, weights, filters, FilterbankSpectrum.Power, FilterbankNonlinearity.Log10, 0.97f);
        using var preWeights = Upload(weights);
        using var preOut = new CudaBuffer<float>(expectPre.Length);
        CudaFeatures.FilterbankFeatures(input, preOut, frameSize, hop, fftSize, window, false, preWeights, filters, FilterbankSpectrum.Power, FilterbankNonlinearity.Log10, double.NaN, 0.97f);
        var gotPre = new float[expectPre.Length];
        preOut.Download(gotPre);
        Near("filterbank preemphasis", gotPre, expectPre, Limit(audio.Length));
    }

    static void CompareLongFeatures(float[] audio)
    {
        float[] longer = SpectrumSignal(64 + 40 * 8);
        float[] expect = ReferenceLpc(longer, 64, 8, 6, 0f);
        using var input = Upload(longer);
        using var output = new CudaBuffer<float>(expect.Length);
        CudaFeatures.Lpc(input, output, 64, 8, 6);
        var got = new float[expect.Length];
        output.Download(got);
        Near("lpc chunks", got, expect, Limit(longer.Length));
        _ = audio;
    }

    static float[] HostFilterbank(
        float[] signal,
        int frameSize,
        int hop,
        int fftSize,
        float[] window,
        float[] weights,
        int filters,
        FilterbankSpectrum spectrum,
        FilterbankNonlinearity nonlinearity,
        float preEmphasis)
    {
        int frames = CudaFeatures.Frames(signal.Length, frameSize, hop);
        int bins = fftSize / 2 + 1;
        var output = new float[frames * filters];
        var fft = new Vorcyc.Mathematics.SignalProcessing.Fourier.RealFftFp32(fftSize);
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

                block[s] = sample * window[s];
            }

            var real = new float[bins];
            var imag = new float[bins];
            fft.Direct(block, real, imag);
            var mapped = new float[bins];
            for (int b = 0; b < bins; b++)
            {
                float power = real[b] * real[b] + imag[b] * imag[b];
                mapped[b] = spectrum switch
                {
                    FilterbankSpectrum.Magnitude => MathF.Sqrt(power),
                    FilterbankSpectrum.PowerNormalized => power / fftSize,
                    FilterbankSpectrum.MagnitudeNormalized => MathF.Sqrt(power) / fftSize,
                    _ => power
                };
            }

            for (int f = 0; f < filters; f++)
            {
                float energy = 0f;
                for (int b = 0; b < bins; b++)
                    energy += weights[f * bins + b] * mapped[b];
                output[frame * filters + f] = nonlinearity switch
                {
                    FilterbankNonlinearity.Natural => MathF.Log(MathF.Max(energy, float.Epsilon)),
                    FilterbankNonlinearity.Log10 => MathF.Log10(MathF.Max(energy, float.Epsilon)),
                    FilterbankNonlinearity.Decibel => 10f * MathF.Log10(MathF.Max(energy, 1e-10f) + float.Epsilon),
                    FilterbankNonlinearity.CubeRoot => MathF.Pow(energy, 0.33f),
                    _ => energy
                };
            }
        }

        return output;
    }

    static void CompareNarrow(float[] source)
    {
        float[] signal = new float[64];
        source.AsSpan(0, 64).CopyTo(signal);
        float[] expect = Operation.Pyulear<float>(signal, 6, 32, 0);
        using var input = Upload(signal);
        using var output = new CudaBuffer<float>(expect.Length);
        CudaSpectral.Pyulear(input, output, 6, 32);
        var wide = new float[expect.Length];
        output.Download(wide);

        Half[] halfSignal = ToHalf(signal);
        float[] halfWideSignal = new float[halfSignal.Length];
        for (int i = 0; i < halfSignal.Length; i++)
            halfWideSignal[i] = (float)halfSignal[i];
        using var halfReferenceInput = Upload(halfWideSignal);
        using var halfReferenceOutput = new CudaBuffer<float>(expect.Length);
        CudaSpectral.Pyulear(halfReferenceInput, halfReferenceOutput, 6, 32);
        var halfReference = new float[expect.Length];
        halfReferenceOutput.Download(halfReference);

        using var halfInput = Upload(halfSignal);
        using var halfOutput = new CudaBuffer<Half>(expect.Length);
        CudaSpectral.Pyulear(halfInput, halfOutput, 6, 32);
        var halfGot = new Half[expect.Length];
        halfOutput.Download(halfGot);
        MatchHalf("half pyulear", halfReference, AsFloat(halfGot));

        BFloat16[] bfSignal = ToBFloat(signal);
        float[] bfWideSignal = new float[bfSignal.Length];
        for (int i = 0; i < bfSignal.Length; i++)
            bfWideSignal[i] = bfSignal[i].ToSingle();
        using var bfReferenceInput = Upload(bfWideSignal);
        using var bfReferenceOutput = new CudaBuffer<float>(expect.Length);
        CudaSpectral.Pyulear(bfReferenceInput, bfReferenceOutput, 6, 32);
        var bfReference = new float[expect.Length];
        bfReferenceOutput.Download(bfReference);

        using var bfInput = Upload(bfSignal);
        using var bfOutput = new CudaBuffer<BFloat16>(expect.Length);
        CudaSpectral.Pyulear(bfInput, bfOutput, 6, 32);
        var bfGot = new BFloat16[expect.Length];
        bfOutput.Download(bfGot);
        MatchBFloat("bf16 pyulear", bfReference, AsFloat(bfGot));

        float[] audio = SpectrumSignal(160);
        var extractor = new LpcExtractorFp32(new LpcOptions
        {
            SamplingRate = 8000,
            FrameSize = 32,
            HopSize = 16,
            LpcOrder = 4,
            Window = WindowType.Rectangular
        });
        int frames = CudaFeatures.Frames(audio.Length, 32, 16);
        using var featureInput = Upload(audio);
        using var featureOutput = new CudaBuffer<float>(frames * 5);
        CudaFeatures.Lpc(featureInput, featureOutput, 32, 16, 4);
        var featureWide = new float[frames * 5];
        featureOutput.Download(featureWide);

        Half[] halfAudio = ToHalf(audio);
        float[] halfWideAudio = new float[halfAudio.Length];
        for (int i = 0; i < halfAudio.Length; i++)
            halfWideAudio[i] = (float)halfAudio[i];
        using var halfFeatureReferenceInput = Upload(halfWideAudio);
        using var halfFeatureReference = new CudaBuffer<float>(frames * 5);
        CudaFeatures.Lpc(halfFeatureReferenceInput, halfFeatureReference, 32, 16, 4);
        var halfFeatureWide = new float[frames * 5];
        halfFeatureReference.Download(halfFeatureWide);

        using var halfFeature = Upload(halfAudio);
        using var halfFeatureOut = new CudaBuffer<Half>(frames * 5);
        CudaFeatures.Lpc(halfFeature, halfFeatureOut, 32, 16, 4);
        var halfFeatures = new Half[frames * 5];
        halfFeatureOut.Download(halfFeatures);
        MatchHalf("half lpc", halfFeatureWide, AsFloat(halfFeatures));

        BFloat16[] bfAudio = ToBFloat(audio);
        float[] bfWideAudio = new float[bfAudio.Length];
        for (int i = 0; i < bfAudio.Length; i++)
            bfWideAudio[i] = bfAudio[i].ToSingle();
        using var bfFeatureReferenceInput = Upload(bfWideAudio);
        using var bfFeatureReference = new CudaBuffer<float>(frames * 5);
        CudaFeatures.Lpc(bfFeatureReferenceInput, bfFeatureReference, 32, 16, 4);
        var bfFeatureWide = new float[frames * 5];
        bfFeatureReference.Download(bfFeatureWide);

        using var bfFeature = Upload(bfAudio);
        using var bfFeatureOut = new CudaBuffer<BFloat16>(frames * 5);
        CudaFeatures.Lpc(bfFeature, bfFeatureOut, 32, 16, 4);
        var bfFeatures = new BFloat16[frames * 5];
        bfFeatureOut.Download(bfFeatures);
        MatchBFloat("bf16 lpc", bfFeatureWide, AsFloat(bfFeatures));
        _ = extractor;
    }

    static float[] FlattenFeatures(List<float[]> vectors)
    {
        if (vectors.Count == 0)
            return Array.Empty<float>();
        int width = vectors[0].Length;
        var output = new float[vectors.Count * width];
        for (int i = 0; i < vectors.Count; i++)
            vectors[i].CopyTo(output, i * width);
        return output;
    }
}
