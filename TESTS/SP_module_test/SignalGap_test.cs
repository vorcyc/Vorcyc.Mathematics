using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace SP_module_test;

internal static class SignalGap_test
{
    public static void Go()
    {
        foreach (int length in new[] { 1, 2, 3, 8, 15, 16 })
        {
            var sourceRe = new double[length];
            var sourceIm = new double[length];
            for (int i = 0; i < length; i++)
            {
                sourceRe[i] = Math.Sin(0.3 * i) + 0.2 * i;
                sourceIm[i] = Math.Cos(0.17 * i);
            }

            var expectedRe = new double[length];
            var expectedIm = new double[length];
            for (int k = 0; k < length; k++)
            {
                for (int t = 0; t < length; t++)
                {
                    double angle = -2 * Math.PI * k * t / Math.Max(length, 1);
                    expectedRe[k] += sourceRe[t] * Math.Cos(angle) - sourceIm[t] * Math.Sin(angle);
                    expectedIm[k] += sourceRe[t] * Math.Sin(angle) + sourceIm[t] * Math.Cos(angle);
                }
            }

            var actualRe = (double[])sourceRe.Clone();
            var actualIm = (double[])sourceIm.Clone();
            ArbitraryFftFp64.Direct(actualRe, actualIm);
            double forwardError = 0;
            for (int k = 0; k < length; k++)
                forwardError = Math.Max(forwardError, Math.Max(Math.Abs(actualRe[k] - expectedRe[k]), Math.Abs(actualIm[k] - expectedIm[k])));
            if (forwardError > 1e-9)
                throw new InvalidOperationException($"arbitrary fft length {length} error {forwardError}");

            ArbitraryFftFp64.Inverse(actualRe, actualIm);
            double roundTrip = 0;
            for (int i = 0; i < length; i++)
                roundTrip = Math.Max(roundTrip, Math.Max(Math.Abs(actualRe[i] - sourceRe[i]), Math.Abs(actualIm[i] - sourceIm[i])));
            if (roundTrip > 1e-9)
                throw new InvalidOperationException($"arbitrary ifft length {length} error {roundTrip}");

            var floatRe = new float[length];
            var floatIm = new float[length];
            var genericReCheck = new float[length];
            var genericImCheck = new float[length];
            for (int i = 0; i < length; i++)
            {
                floatRe[i] = (float)sourceRe[i];
                floatIm[i] = (float)sourceIm[i];
                genericReCheck[i] = floatRe[i];
                genericImCheck[i] = floatIm[i];
            }

            ArbitraryFftFp32.Direct(floatRe, floatIm);
            ArbitraryFft<float>.Direct(genericReCheck, genericImCheck);
            if (Math.Abs(floatRe[0] - genericReCheck[0]) > 1e-4f)
                throw new InvalidOperationException($"float fft dispatch length {length}");
        }

        float[] re = [1f, 2f, 3f];
        float[] im = [0f, 0f, 0f];
        ArbitraryFftFp32.Direct(re, im);
        if (Math.Abs(re[0] - 6f) > 1e-4f)
            throw new InvalidOperationException($"arbitrary fft {re[0]}");
        ArbitraryFftFp32.Inverse(re, im);
        if (Math.Abs(re[1] - 2f) > 1e-4f)
            throw new InvalidOperationException($"arbitrary ifft {re[1]}");

        float[] genericRe = [1f, 2f, 3f];
        float[] genericIm = [0f, 0f, 0f];
        ArbitraryFft<float>.Direct(genericRe, genericIm);
        float[] namedRe = [1f, 2f, 3f];
        float[] namedIm = [0f, 0f, 0f];
        ArbitraryFftFp32.Direct(namedRe, namedIm);
        if (Math.Abs(genericRe[0] - namedRe[0]) > 1e-5f)
            throw new InvalidOperationException("float fft dispatch");

        double[] wideRe = [1d, 2d, 3d];
        double[] wideIm = [0d, 0d, 0d];
        ArbitraryFftFp64.Direct(wideRe, wideIm);
        double[] wideGenericRe = [1d, 2d, 3d];
        double[] wideGenericIm = [0d, 0d, 0d];
        ArbitraryFft<double>.Direct(wideGenericRe, wideGenericIm);
        if (Math.Abs(wideRe[0] - wideGenericRe[0]) > 1e-12)
            throw new InvalidOperationException("double fft dispatch");

        try
        {
            ArbitraryFft<Half>.Direct([Half.One], [Half.Zero]);
            throw new InvalidOperationException("half fft should fail");
        }
        catch (NotSupportedException ex) when (ex.Message.Contains("Half"))
        {
        }

        double[] dstInput = [1, 0.5, -0.25, 0.75, 0.1];
        var dst = ArbitraryFft<double>.Dst(dstInput);
        for (int k = 0; k < dstInput.Length; k++)
        {
            double expected = 0;
            for (int i = 0; i < dstInput.Length; i++)
                expected += dstInput[i] * Math.Sin(Math.PI * (i + 1) * (k + 1) / (dstInput.Length + 1));
            if (Math.Abs(dst[k] - expected) > 1e-9)
                throw new InvalidOperationException($"dst {k} {dst[k]} vs {expected}");
        }

        var restored = ArbitraryFft<double>.Idst(dst);
        for (int i = 0; i < dstInput.Length; i++)
        {
            if (Math.Abs(restored[i] - dstInput[i]) > 1e-8)
                throw new InvalidOperationException($"dst roundtrip {restored[i]}");
        }

        double[,] dctInput = { { 1, 2, 0.5 }, { 3, 4, -1 }, { 0.25, 1.5, 2 } };
        var dct = ArbitraryFft<double>.Dct2(dctInput);
        int rows = dctInput.GetLength(0);
        int cols = dctInput.GetLength(1);
        var rowTransformed = new double[rows, cols];
        for (int row = 0; row < rows; row++)
        {
            for (int k = 0; k < cols; k++)
            {
                double sum = 0;
                for (int i = 0; i < cols; i++)
                    sum += dctInput[row, i] * Math.Cos(Math.PI * (i + 0.5) * k / cols);
                rowTransformed[row, k] = sum;
            }
        }

        for (int k = 0; k < rows; k++)
        {
            for (int col = 0; col < cols; col++)
            {
                double sum = 0;
                for (int i = 0; i < rows; i++)
                    sum += rowTransformed[i, col] * Math.Cos(Math.PI * (i + 0.5) * k / rows);
                if (Math.Abs(dct[k, col] - sum) > 1e-9)
                    throw new InvalidOperationException($"dct2 {dct[k, col]} vs {sum}");
            }
        }

        var image = new double[,] { { 1, 2 }, { 3, 4 } };
        var kernel = new double[,] { { 1, 0 }, { 0, 1 } };
        var conv = SignalGap.Conv2(image, kernel);
        if (conv.GetLength(0) != 3)
            throw new InvalidOperationException("conv2");
        var filtered = SignalGap.Filter2(image, new double[,] { { 1 } });
        if (Math.Abs(filtered[0, 0] - 1) > 1e-12)
            throw new InvalidOperationException("filter2");
        var correlation = SignalGap.Xcorr2(image, kernel);
        if (correlation.Length == 0)
            throw new InvalidOperationException("xcorr2");

        double[] spectrum = [1, 2, 3, 4];
        SignalGap.FftShift(spectrum);
        if (spectrum[0] != 3)
            throw new InvalidOperationException("fftshift");
        SignalGap.IfftShift(spectrum);
        if (spectrum[0] != 1)
            throw new InvalidOperationException("ifftshift");

        var smooth = SignalGap.SavitzkyGolay<double>([1, 2, 3, 4, 5, 6, 7], 2, 5);
        if (smooth.Length != 7)
            throw new InvalidOperationException("savgol");
        var median = SignalGap.MovingMedian<double>([1, 100, 2, 3, 4], 3);
        if (median[1] > 10)
            throw new InvalidOperationException("moving median");
        var mad = SignalGap.MovingMad<double>([1, 2, 3, 4, 5], 3);
        if (mad.Length != 5)
            throw new InvalidOperationException("moving mad");
        var hampel = SignalGap.Hampel<double>([1, 1, 1, 20, 1, 1, 1], 3);
        if (hampel[3] > 5)
            throw new InvalidOperationException($"hampel {hampel[3]}");

        var tukey = WindowBuilder.OfType(WindowType.Tukey, 8);
        var nuttall = WindowBuilder.OfType(WindowType.Nuttall, 8);
        if (tukey.Length != 8 || nuttall.Length != 8)
            throw new InvalidOperationException("windows");
        if ((int)WindowType.Tukey <= (int)WindowType.BlackmanHarris)
            throw new InvalidOperationException("window enum order");

        float[] haarLow = [0.70710677f, 0.70710677f];
        float[] haarHigh = [0.70710677f, -0.70710677f];
        float[] packetSignal = [1, 2, 3, 4, 5, 6, 7, 8];
        var packet = SignalGap.WaveletPacket<float>(packetSignal, haarLow, haarHigh, 1);
        if (packet.Length != 2)
            throw new InvalidOperationException("wavelet packet");
        var packetLevels = SignalGap.WaveletPacketLevels(packetSignal, haarLow, haarHigh, 2);
        if (packetLevels.Length != 3 || packetLevels[0][0].Length != packetSignal.Length)
            throw new InvalidOperationException("wavelet packet levels");
        var packetRestored = SignalGap.InverseWaveletPacket(packet, haarLow, haarHigh);
        double packetError = 0;
        for (int i = 0; i < packetSignal.Length; i++)
            packetError = Math.Max(packetError, Math.Abs(packetRestored[i] - packetSignal[i]));
        if (packetError > 1e-4)
            throw new InvalidOperationException($"wavelet packet reconstruction {packetError}");

        float[] stationarySignal = [1, 2, 3, 4];
        var stationary = SignalGap.StationaryWavelet<float>(stationarySignal, haarLow, haarHigh, 1);
        if (stationary.Approximation.Length != 1)
            throw new InvalidOperationException("stationary wavelet");
        var stationaryRestored = SignalGap.InverseStationaryWavelet(stationary.Approximation, stationary.Detail, haarLow, haarHigh);
        double stationaryError = 0;
        for (int i = 0; i < stationarySignal.Length; i++)
            stationaryError = Math.Max(stationaryError, Math.Abs(stationaryRestored[i] - stationarySignal[i]));
        if (stationaryError > 1e-4)
            throw new InvalidOperationException($"stationary reconstruction {stationaryError}");

        double[] haarLow64 = [0.7071067811865476, 0.7071067811865476];
        double[] haarHigh64 = [0.7071067811865476, -0.7071067811865476];
        var wavelet2 = SignalGap.Wavelet2D(image, haarLow64, haarHigh64);
        if (wavelet2.Approximation.Length == 0)
            throw new InvalidOperationException("wavelet2d");
        var wavelet2Restored = SignalGap.InverseWavelet2D(wavelet2.Approximation, wavelet2.Horizontal, wavelet2.Vertical, wavelet2.Diagonal, haarLow64, haarHigh64);
        double wavelet2Error = 0;
        for (int row = 0; row < image.GetLength(0); row++)
            for (int col = 0; col < image.GetLength(1); col++)
                wavelet2Error = Math.Max(wavelet2Error, Math.Abs(wavelet2Restored[row, col] - image[row, col]));
        if (wavelet2Error > 1e-8)
            throw new InvalidOperationException($"wavelet2d reconstruction {wavelet2Error}");

        double[] cwtSignal = [0, 1, 0, -1, 0, 1, 0, -1];
        var cwt = SignalGap.AnalyticCwt<double>(cwtSignal, [1d, 2d], "mexicanhat");
        var complexCwt = SignalGap.AnalyticCwtComplex<double>(cwtSignal, [1d, 2d], "mexicanhat");
        if (Math.Abs(cwt[0, 0] - complexCwt.Real[0, 0]) > 1e-12)
            throw new InvalidOperationException("analytic cwt real part");
        var inverse = SignalGap.InverseCwt(complexCwt.Real, complexCwt.Imag, [1d, 2d]);
        if (inverse.Length != 8 || double.IsNaN(inverse[0]) || double.IsInfinity(inverse[0]))
            throw new InvalidOperationException("inverse cwt");
        var zeroInverse = SignalGap.InverseCwt(new double[2, 8], [1d, 2d]);
        if (Math.Abs(zeroInverse[3]) > 1e-12)
            throw new InvalidOperationException($"inverse cwt zero {zeroInverse[3]}");

        var wigner = SignalGap.WignerVille<double>([1, 0, -1, 0]);
        if (wigner.GetLength(0) != 4 || double.IsNaN(wigner[0, 0]))
            throw new InvalidOperationException("wigner");
        var reassigned = SignalGap.ReassignedSpectrum(wigner);
        if (reassigned.Length != wigner.Length)
            throw new InvalidOperationException("reassigned");
        var spectrumReal = new double[4, 4];
        var spectrumImag = new double[4, 4];
        spectrumReal[1, 1] = 2;
        spectrumImag[1, 2] = -1;
        var complexReassigned = SignalGap.ReassignedSpectrum(spectrumReal, spectrumImag);
        double sourceMass = 0, reassignedMass = 0;
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                sourceMass += Math.Sqrt(spectrumReal[row, col] * spectrumReal[row, col] + spectrumImag[row, col] * spectrumImag[row, col]);
                reassignedMass += Math.Abs(complexReassigned[row, col]);
            }
        }

        if (Math.Abs(sourceMass - reassignedMass) > 1e-8)
            throw new InvalidOperationException($"complex reassignment mass {reassignedMass} vs {sourceMass}");
        var squeezed = SignalGap.Synchrosqueeze(cwt, [1d, 2d], 4);
        if (squeezed.GetLength(0) != 4)
            throw new InvalidOperationException("synchrosqueeze");
        var complexSqueezed = SignalGap.Synchrosqueeze(complexCwt.Real, complexCwt.Imag, [1d, 2d], 4);
        if (complexSqueezed.GetLength(1) != cwtSignal.Length)
            throw new InvalidOperationException("complex synchrosqueeze");

        var poles = SignalGap.AnalogBesselPrototype(2);
        if (poles.Length != 2)
            throw new InvalidOperationException("analog bessel");
        var fir = SignalGap.LeastSquaresFir<double>(8, [0, 0.2, 0.3, 0.5], [1, 1, 0, 0]);
        if (fir.Length != 9)
            throw new InvalidOperationException("firls");
        var constrained = SignalGap.ConstrainedLeastSquaresFir<double>(8, [0, 0.2, 0.3, 0.5], [1, 1, 0, 0], 1.05);
        if (constrained.Length != 9)
            throw new InvalidOperationException("fircls");
        double peak = 0;
        for (int sample = 0; sample <= 128; sample++)
        {
            double frequency = 0.5 * sample / 128.0;
            if (frequency > 0.2)
                continue;
            double amplitude = 0;
            for (int i = 0; i < constrained.Length; i++)
                amplitude += constrained[i] * Math.Cos(2 * Math.PI * frequency * (i - 4));
            peak = Math.Max(peak, Math.Abs(amplitude));
        }

        if (peak > 1.05 + 1e-3)
            throw new InvalidOperationException($"constrained fir peak {peak}");
        for (int i = 0; i < constrained.Length / 2; i++)
        {
            if (Math.Abs(constrained[i] - constrained[constrained.Length - 1 - i]) > 1e-8)
                throw new InvalidOperationException("constrained fir symmetry");
        }
        if (SignalGap.KaiserOrder(60, 0.1) < 1)
            throw new InvalidOperationException("kaiser order");
        var peaked = SignalGap.NormalizePassbandPeak([1f, 0f], [1f], 0f, 0.2f);
        if (Math.Abs(peaked[0] - 1f) > 1e-4f)
            throw new InvalidOperationException("passband peak");

        var reflection = SignalGap.PolynomialToReflection<double>([1, -0.5, 0.2]);
        var polynomial = SignalGap.ReflectionToPolynomial(reflection);
        if (Math.Abs(polynomial[1] + 0.5) > 1e-6)
            throw new InvalidOperationException($"poly2rc {polynomial[1]}");

        var convImage = new double[,] { { 1, 2, 3 }, { 4, 5, 6 } };
        var convKernel = new double[,] { { 1, -1 }, { 2, 0.5 } };
        var reference = SignalGap.Conv2(convImage, convKernel);
        var convolved = (double[,])SignalGap.ConvN<double>(convImage, convKernel);
        if (convolved.GetLength(0) != reference.GetLength(0) || convolved.GetLength(1) != reference.GetLength(1))
            throw new InvalidOperationException("convn shape");
        for (int row = 0; row < reference.GetLength(0); row++)
            for (int column = 0; column < reference.GetLength(1); column++)
                if (Math.Abs(convolved[row, column] - reference[row, column]) > 1e-12)
                    throw new InvalidOperationException($"convn {convolved[row, column]} vs {reference[row, column]}");
        var volume = new double[,,] { { { 1, 0 }, { 0, 0 } }, { { 0, 0 }, { 2, 0 } } };
        var impulse = new double[,,] { { { 1 } } };
        var volumeResult = (double[,,])SignalGap.ConvN<double>(volume, impulse);
        if (Math.Abs(volumeResult[1, 1, 0] - 2) > 1e-12)
            throw new InvalidOperationException("convn rank 3");

        var even = new Vorcyc.Mathematics.SignalProcessing.Filters.ChebyshevI.LowPassFilterFp64(0.2, 4, 1).Tf;
        double evenDc = GainAt(even.Numerator, even.Denominator, 0);
        double evenPeak = 0;
        for (int step = 0; step <= 16; step++)
            evenPeak = Math.Max(evenPeak, GainAt(even.Numerator, even.Denominator, 0.2 * step / 20.0));
        double floor = Math.Pow(10, -1.0 / 20);
        if (Math.Abs(evenDc - floor) > 0.02 || Math.Abs(evenPeak - 1) > 0.03)
            throw new InvalidOperationException($"even Chebyshev DC {evenDc}, peak {evenPeak}");
        var odd = new Vorcyc.Mathematics.SignalProcessing.Filters.ChebyshevI.LowPassFilterFp64(0.2, 3, 1).Tf;
        if (Math.Abs(GainAt(odd.Numerator, odd.Denominator, 0) - 1) > 0.02)
            throw new InvalidOperationException("odd Chebyshev DC");

        int toneLength = 256;
        var tone = new double[toneLength];
        for (int i = 0; i < toneLength; i++)
        {
            double envelope = Math.Exp(-(i - 128) * (i - 128) / 90.0);
            tone[i] = envelope * Math.Cos(2 * Math.PI * 0.08 * i);
        }
        var scales = new double[16];
        for (int s = 0; s < scales.Length; s++)
            scales[s] = 3 * Math.Pow(2, s / 5.0);
        var coefficients = SignalGap.AnalyticCwtComplex(tone, scales, "morlet");
        var reconstructed = SignalGap.InverseCwtWavelet(coefficients.Real, coefficients.Imag, scales, "morlet");
        double dot = 0, toneEnergy = 0, reconstructedEnergy = 0;
        for (int i = 64; i < 192; i++)
        {
            dot += tone[i] * reconstructed[i];
            toneEnergy += tone[i] * tone[i];
            reconstructedEnergy += reconstructed[i] * reconstructed[i];
        }
        double shapeCorrelation = dot / Math.Sqrt(toneEnergy * reconstructedEnergy);
        if (shapeCorrelation < 0.85)
            throw new InvalidOperationException($"morlet shape {shapeCorrelation}");

        AlgorithmGapClosures();

        var dft = SignalGap.DftMatrix<double>(4);
        if (Math.Abs(dft.Real[0, 0] - 1) > 1e-12)
            throw new InvalidOperationException("dft matrix");
        var dctMatrix = SignalGap.DctMatrix<double>(4);
        if (dctMatrix.GetLength(0) != 4)
            throw new InvalidOperationException("dct matrix");

        Console.WriteLine("SignalGap_test: PASS");
    }

    static void AlgorithmGapClosures()
    {
        double[] signal = [1, 2, 3, 4];
        double[] kernel = [1, 1];
        var full = (double[])SignalGap.ConvN<double>(signal, kernel, "full");
        var same = (double[])SignalGap.ConvN<double>(signal, kernel, "same");
        var valid = (double[])SignalGap.ConvN<double>(signal, kernel, "valid");
        if (same.Length != 4 || Math.Abs(same[1] - full[1]) > 1e-12 || valid.Length != 3 || Math.Abs(valid[0] - full[1]) > 1e-12)
            throw new InvalidOperationException("conv shape");

        var wide = new double[4200];
        var shortKernel = new double[16];
        for (int i = 0; i < wide.Length; i++)
            wide[i] = Math.Sin(0.01 * i);
        for (int i = 0; i < shortKernel.Length; i++)
            shortKernel[i] = 1.0 / shortKernel.Length;
        var fftConv = (double[])SignalGap.ConvN<double>(wide, shortKernel);
        double direct = 0;
        for (int k = 0; k < shortKernel.Length; k++)
            direct += wide[40 - k] * shortKernel[k];
        if (Math.Abs(fftConv[40] - direct) > 1e-6)
            throw new InvalidOperationException($"conv fft {fftConv[40] - direct}");

        int pulseLength = 96;
        var pulse = new double[pulseLength];
        for (int i = 0; i < pulseLength; i++)
            pulse[i] = Math.Exp(-(i - 48) * (i - 48) / 40.0) * Math.Cos(2 * Math.PI * 0.06 * i);
        var morseScales = new double[8];
        for (int s = 0; s < morseScales.Length; s++)
            morseScales[s] = 4 * Math.Pow(2, s / 4.0);
        var morse = SignalGap.AnalyticCwtComplex(pulse, morseScales, "morse");
        var morseBack = SignalGap.InverseCwtWavelet(morse.Real, morse.Imag, morseScales, "morse");
        double morseDot = 0, morseLeft = 0, morseRight = 0;
        for (int i = 32; i < 64; i++)
        {
            morseDot += pulse[i] * morseBack[i];
            morseLeft += pulse[i] * pulse[i];
            morseRight += morseBack[i] * morseBack[i];
        }
        double morseShape = morseDot / Math.Sqrt(morseLeft * morseRight);
        if (morseShape < 0.5)
            throw new InvalidOperationException($"morse shape {morseShape}");
        double[] frequencies = [0.04, 0.06, 0.08];
        var frequencyCwt = SignalGap.AnalyticCwtFrequencies(pulse, frequencies, 1.0, "morse");
        var frequencyBack = SignalGap.InverseCwtFrequencies(frequencyCwt.Real, frequencyCwt.Imag, frequencies, 1.0, "morse");
        double frequencyDot = 0, frequencyLeft = 0, frequencyRight = 0;
        for (int i = 32; i < 64; i++)
        {
            frequencyDot += pulse[i] * frequencyBack[i];
            frequencyLeft += pulse[i] * pulse[i];
            frequencyRight += frequencyBack[i] * frequencyBack[i];
        }
        double frequencyShape = frequencyDot / Math.Sqrt(frequencyLeft * frequencyRight);
        if (frequencyShape < 0.35)
            throw new InvalidOperationException($"frequency inverse {frequencyShape}");

        var mellin = new MellinTransformFp32(32, 64);
        var mellinInput = new float[32];
        for (int i = 0; i < mellinInput.Length; i++)
            mellinInput[i] = MathF.Sin(i * 0.15f) + 1.2f;
        var mellinReal = new float[64];
        var mellinImag = new float[64];
        mellin.Direct(mellinInput, mellinReal, mellinImag);
        var mellinBack = new float[32];
        var mellinUnused = new float[32];
        mellin.Inverse(mellinReal, mellinImag, mellinBack, mellinUnused);
        float mellinError = 0;
        for (int i = 4; i < 28; i++)
            mellinError = Math.Max(mellinError, Math.Abs(mellinBack[i] - mellinInput[i]));
        if (mellinError > 0.2f)
            throw new InvalidOperationException($"mellin {mellinError}");

        int samples = 48;
        int tone = 3;
        var locations = new double[samples];
        var toneReal = new double[samples];
        var toneImag = new double[samples];
        for (int i = 0; i < samples; i++)
        {
            locations[i] = 2 * Math.PI * (i + 0.37) / samples;
            toneReal[i] = Math.Cos(tone * locations[i]);
            toneImag[i] = Math.Sin(tone * locations[i]);
        }
        var nufft = NonuniformFft.Type1(locations, toneReal, toneImag, 16);
        int peak = 0;
        double peakValue = 0;
        for (int bin = 0; bin < nufft.Real.Length; bin++)
        {
            double magnitude = Math.Sqrt(nufft.Real[bin] * nufft.Real[bin] + nufft.Imag[bin] * nufft.Imag[bin]);
            if (magnitude > peakValue)
            {
                peakValue = magnitude;
                peak = bin;
            }
        }
        if (peak != tone)
            throw new InvalidOperationException($"nufft peak {peak}");

        var peaks = SignalGap.FindPeaks<double>([0, 1, 0.2, 3, 0], 0.5, 2);
        if (peaks.Indices.Length != 2 || peaks.Indices[0] != 1 || peaks.Indices[1] != 3)
            throw new InvalidOperationException("peaks");

        var coherent = new double[128];
        for (int i = 0; i < coherent.Length; i++)
            coherent[i] = Math.Sin(2 * Math.PI * 0.125 * i);
        var coherence = SignalGap.MagnitudeSquaredCoherence(coherent, coherent, 64);
        if (coherence.Coherence[8] < 0.98)
            throw new InvalidOperationException($"coherence {coherence.Coherence[8]}");

        var damped = new double[80];
        for (int n = 0; n < damped.Length; n++)
            damped[n] = Math.Exp(-0.05 * n) * Math.Cos(0.3 * n);
        var prony = SignalGap.Prony(damped, 2);
        double radius = Math.Exp(-0.05);
        bool poleFound = prony.Poles.Any(pole => Math.Abs(pole.Magnitude - radius) < 0.05 && Math.Abs(Math.Abs(pole.Phase) - 0.3) < 0.05);
        if (!poleFound)
            throw new InvalidOperationException("prony");

        var responseFrequencies = new double[24];
        var responseReal = new double[24];
        var responseImag = new double[24];
        for (int i = 0; i < responseFrequencies.Length; i++)
        {
            double cycles = i / 48.0;
            responseFrequencies[i] = cycles;
            double angle = -2 * Math.PI * cycles;
            double denominatorReal = 1 - 0.8 * Math.Cos(angle);
            double denominatorImag = -0.8 * Math.Sin(angle);
            double denominator = denominatorReal * denominatorReal + denominatorImag * denominatorImag;
            responseReal[i] = 0.5 * denominatorReal / denominator;
            responseImag[i] = -0.5 * denominatorImag / denominator;
        }
        var rational = SignalGap.InvFreqz(responseFrequencies, responseReal, responseImag, 0, 1);
        if (Math.Abs(rational.Numerator[0] - 0.5) > 0.05 || Math.Abs(rational.Denominator[1] + 0.8) > 0.05)
            throw new InvalidOperationException($"invfreqz {rational.Numerator[0]}, {rational.Denominator[1]}");

        int irregularCount = 48;
        int bins = 16;
        int mode = 3;
        var irregular = new double[irregularCount];
        var coefficientReal = new double[bins];
        var coefficientImag = new double[bins];
        coefficientReal[mode] = 1;
        for (int i = 0; i < irregularCount; i++)
            irregular[i] = 2 * Math.PI * (i + 0.37) / (irregularCount + 3);
        var type2 = NonuniformFft.Type2(irregular, coefficientReal, coefficientImag);
        for (int i = 0; i < irregularCount; i += 7)
        {
            double expectedReal = Math.Cos(mode * irregular[i]);
            double expectedImag = Math.Sin(mode * irregular[i]);
            if (Math.Abs(type2.Real[i] - expectedReal) > 1e-5 || Math.Abs(type2.Imag[i] - expectedImag) > 1e-5)
                throw new InvalidOperationException("nufft type2");
        }

        var type3 = NonuniformFft.Type3([1.2], [1.0], [0.0], [2.4]);
        double type3Angle = -2.4 * 1.2;
        if (Math.Abs(type3.Real[0] - Math.Cos(type3Angle)) > 1e-3 || Math.Abs(type3.Imag[0] - Math.Sin(type3Angle)) > 1e-3)
            throw new InvalidOperationException("nufft type3");

        int planeCount = 36;
        var planeX = new double[planeCount];
        var planeY = new double[planeCount];
        var planeReal = new double[planeCount];
        var planeImag = new double[planeCount];
        for (int i = 0; i < planeCount; i++)
        {
            planeX[i] = 2 * Math.PI * ((i * 3 % 17) + 0.2) / 19;
            planeY[i] = 2 * Math.PI * ((i * 5 % 13) + 0.4) / 15;
            double angle = 2 * planeX[i] + planeY[i];
            planeReal[i] = Math.Cos(angle);
            planeImag[i] = Math.Sin(angle);
        }
        var plane = NonuniformFft.Type1Plane(planeX, planeY, planeReal, planeImag, 8, 8);
        double planePeak = 0;
        int peakX = 0, peakY = 0;
        for (int x = 0; x < 8; x++)
        {
            for (int y = 0; y < 8; y++)
            {
                double magnitude = Math.Sqrt(plane.Real[x, y] * plane.Real[x, y] + plane.Imag[x, y] * plane.Imag[x, y]);
                if (magnitude > planePeak)
                {
                    planePeak = magnitude;
                    peakX = x;
                    peakY = y;
                }
            }
        }
        if (peakX != 2 || peakY != 1)
            throw new InvalidOperationException($"nufft plane {peakX},{peakY}");

        var identity = Matrix<double>.Eye(2);
        var control = new Matrix<double>(2, 1);
        var measurementNoise = Matrix<double>.Eye(2);
        measurementNoise[0, 0] = 0.01;
        measurementNoise[1, 1] = 0.01;
        var processNoise = new Matrix<double>(2, 2);
        var covariance = Matrix<double>.Eye(2);
        double[] measurement = [1, -2];
        var standard = new StandardKalmanFilter<double>(identity, control, identity, processNoise, measurementNoise, [0, 0], covariance);
        standard.Predict([0]);
        var standardState = standard.Update(measurement);
        if (Math.Abs(standardState[0] - measurement[0] / 1.01) > 1e-8 || Math.Abs(standardState[1] - measurement[1] / 1.01) > 1e-8)
            throw new InvalidOperationException("standard kalman");

        var extended = new ExtendedKalmanFilter<double>(processNoise, measurementNoise, [0, 0], Matrix<double>.Eye(2));
        extended.Predict([0], (state, _) => (double[])state.Clone(), (_, _) => Matrix<double>.Eye(2));
        var extendedState = extended.Update(measurement, state => (double[])state.Clone(), _ => Matrix<double>.Eye(2));
        if (Math.Abs(extendedState[0] - standardState[0]) > 1e-8 || Math.Abs(extendedState[1] - standardState[1]) > 1e-8)
            throw new InvalidOperationException("extended kalman");

        var unscented = new UnscentedKalmanFilter<double>(processNoise, measurementNoise, [0, 0], Matrix<double>.Eye(2));
        unscented.Predict([0], (state, _) => (double[])state.Clone());
        var unscentedState = unscented.Update(measurement, state => (double[])state.Clone());
        if (Math.Abs(unscentedState[0] - standardState[0]) > 1e-4 || Math.Abs(unscentedState[1] - standardState[1]) > 1e-4)
            throw new InvalidOperationException($"unscented kalman {unscentedState[0]}, {unscentedState[1]}");

        var particles = new ParticleFilter<double>(800, [0], [1.5], [0], [0.15], seed: 1);
        particles.Predict(state => (double[])state.Clone());
        particles.Update([1.5], state => (double[])state.Clone());
        if (Math.Abs(particles.Mean()[0] - 1.5) > 0.45)
            throw new InvalidOperationException($"particle {particles.Mean()[0]}");

        int length = 256;
        var tones = new double[length];
        const double first = 0.12;
        const double second = 0.31;
        for (int i = 0; i < length; i++)
            tones[i] = Math.Sin(2 * Math.PI * first * i) + 0.8 * Math.Sin(2 * Math.PI * second * i);
        var music = SignalGap.Music<double>(tones, 2, 32, 1024);
        if (music.Length != 2 || Math.Abs(music[0] - first) > 0.01 || Math.Abs(music[1] - second) > 0.01)
            throw new InvalidOperationException($"music {string.Join(", ", music)}");
        var poles = SignalGap.Esprit<double>(tones, 2, 32);
        bool nearFirst = false, nearSecond = false;
        foreach (Complex<double> pole in poles)
        {
            double frequency = Math.Abs(pole.Phase) / (2 * Math.PI);
            if (Math.Abs(frequency - first) < 0.015)
                nearFirst = true;
            if (Math.Abs(frequency - second) < 0.015)
                nearSecond = true;
        }
        if (!nearFirst || !nearSecond)
        {
            var seen = string.Join(", ", poles.Select(pole => (Math.Abs(pole.Phase) / (2 * Math.PI)).ToString("G6")));
            throw new InvalidOperationException($"esprit [{seen}]");
        }

        var smoothProcess = Matrix<double>.Eye(2);
        smoothProcess[0, 0] = 0.05;
        smoothProcess[1, 1] = 0.05;
        var smoothNoise = Matrix<double>.Eye(2);
        var causal = new StandardKalmanFilter<double>(identity, control, identity, smoothProcess, smoothNoise, [0, 0], Matrix<double>.Eye(2));
        causal.Predict([0]);
        var causalState = causal.Update([0, 0]);
        var smoothed = new RauchTungStriebelSmoother<double>(identity, control, identity, smoothProcess, smoothNoise, [0, 0], Matrix<double>.Eye(2))
            .Smooth([[0], [0]], [[0, 0], [2, 2]]);
        if (Math.Abs(smoothed[0][0] - 2) >= Math.Abs(causalState[0] - 2) || smoothed[0][0] <= causalState[0])
            throw new InvalidOperationException($"rts {smoothed[0][0]} vs {causalState[0]}");

        var information = new InformationFilter<double>(identity, control, identity, processNoise, measurementNoise, [0, 0], Matrix<double>.Eye(2));
        information.Predict([0]);
        var informationState = information.Update(measurement);
        if (Math.Abs(informationState[0] - standardState[0]) > 1e-6 || Math.Abs(informationState[1] - standardState[1]) > 1e-6)
            throw new InvalidOperationException($"information {informationState[0]}, {informationState[1]}");

        var planeCoefficientReal = new double[8, 8];
        var planeCoefficientImag = new double[8, 8];
        planeCoefficientReal[2, 1] = 1;
        var type2Plane = NonuniformFft.Type2Plane(planeX, planeY, planeCoefficientReal, planeCoefficientImag);
        for (int i = 0; i < planeCount; i++)
        {
            double angle = 2 * planeX[i] + planeY[i];
            if (Math.Abs(type2Plane.Real[i] - Math.Cos(angle)) > 1e-4 || Math.Abs(type2Plane.Imag[i] - Math.Sin(angle)) > 1e-4)
                throw new InvalidOperationException($"nufft type2 plane {type2Plane.Real[i]}, {type2Plane.Imag[i]}");
        }

        var type3Plane = NonuniformFft.Type3Plane([1.2], [0.7], [1.0], [0.0], [2.4], [1.3]);
        double type3PlaneAngle = -(2.4 * 1.2 + 1.3 * 0.7);
        if (Math.Abs(type3Plane.Real[0] - Math.Cos(type3PlaneAngle)) > 1e-2 || Math.Abs(type3Plane.Imag[0] - Math.Sin(type3PlaneAngle)) > 1e-2)
            throw new InvalidOperationException($"nufft type3 plane {type3Plane.Real[0]}, {type3Plane.Imag[0]}");

        const int volumeSide = 6;
        int volumeCount = volumeSide * volumeSide * volumeSide;
        var volumeX = new double[volumeCount];
        var volumeY = new double[volumeCount];
        var volumeZ = new double[volumeCount];
        var volumeReal = new double[volumeCount];
        var volumeImag = new double[volumeCount];
        int volumeCursor = 0;
        for (int ix = 0; ix < volumeSide; ix++)
            for (int iy = 0; iy < volumeSide; iy++)
                for (int iz = 0; iz < volumeSide; iz++)
                {
                    double px = 2 * Math.PI * (ix + 0.3) / volumeSide;
                    double py = 2 * Math.PI * (iy + 0.3) / volumeSide;
                    double pz = 2 * Math.PI * (iz + 0.3) / volumeSide;
                    volumeX[volumeCursor] = px;
                    volumeY[volumeCursor] = py;
                    volumeZ[volumeCursor] = pz;
                    volumeReal[volumeCursor] = Math.Cos(px + 2 * py);
                    volumeImag[volumeCursor] = Math.Sin(px + 2 * py);
                    volumeCursor++;
                }

        var type1Volume = NonuniformFft.Type1Volume(volumeX, volumeY, volumeZ, volumeReal, volumeImag, 8, 8, 8);
        int volumePeakX = 0, volumePeakY = 0, volumePeakZ = 0;
        double volumePeak = 0;
        for (int binX = 0; binX < 8; binX++)
            for (int binY = 0; binY < 8; binY++)
                for (int binZ = 0; binZ < 8; binZ++)
                {
                    double magnitude = Math.Sqrt(type1Volume.Real[binX, binY, binZ] * type1Volume.Real[binX, binY, binZ] + type1Volume.Imag[binX, binY, binZ] * type1Volume.Imag[binX, binY, binZ]);
                    if (magnitude > volumePeak)
                    {
                        volumePeak = magnitude;
                        volumePeakX = binX;
                        volumePeakY = binY;
                        volumePeakZ = binZ;
                    }
                }
        if (volumePeakX != 1 || volumePeakY != 2 || volumePeakZ != 0)
            throw new InvalidOperationException($"nufft type1 volume {volumePeakX}, {volumePeakY}, {volumePeakZ}");

        var volumeCoefficientReal = new double[8, 8, 8];
        var volumeCoefficientImag = new double[8, 8, 8];
        volumeCoefficientReal[1, 2, 0] = 1;
        var type2Volume = NonuniformFft.Type2Volume(volumeX, volumeY, volumeZ, volumeCoefficientReal, volumeCoefficientImag);
        for (int sample = 0; sample < volumeCount; sample++)
        {
            double angle = volumeX[sample] + 2 * volumeY[sample];
            if (Math.Abs(type2Volume.Real[sample] - Math.Cos(angle)) > 1e-4 || Math.Abs(type2Volume.Imag[sample] - Math.Sin(angle)) > 1e-4)
                throw new InvalidOperationException($"nufft type2 volume {type2Volume.Real[sample]}, {type2Volume.Imag[sample]}");
        }

        var type3Volume = NonuniformFft.Type3Volume([1.1], [0.7], [0.4], [1.0], [0.0], [1.3], [0.6], [2.2]);
        double type3VolumeAngle = -(1.3 * 1.1 + 0.6 * 0.7 + 2.2 * 0.4);
        if (Math.Abs(type3Volume.Real[0] - Math.Cos(type3VolumeAngle)) > 1e-2 || Math.Abs(type3Volume.Imag[0] - Math.Sin(type3VolumeAngle)) > 1e-2)
            throw new InvalidOperationException($"nufft type3 volume {type3Volume.Real[0]}, {type3Volume.Imag[0]}");
    }

    static double GainAt(double[] numerator, double[] denominator, double cycles)
    {
        double angle = -2 * Math.PI * cycles;
        double cosine = Math.Cos(angle);
        double sine = Math.Sin(angle);
        double powerReal = 1, powerImag = 0;
        double numReal = 0, numImag = 0, denReal = 0, denImag = 0;
        int count = Math.Max(numerator.Length, denominator.Length);
        for (int k = 0; k < count; k++)
        {
            if (k < numerator.Length)
            {
                numReal += numerator[k] * powerReal;
                numImag += numerator[k] * powerImag;
            }
            if (k < denominator.Length)
            {
                denReal += denominator[k] * powerReal;
                denImag += denominator[k] * powerImag;
            }
            double nextReal = powerReal * cosine - powerImag * sine;
            powerImag = powerReal * sine + powerImag * cosine;
            powerReal = nextReal;
        }

        return Math.Sqrt(numReal * numReal + numImag * numImag) / Math.Sqrt(denReal * denReal + denImag * denImag);
    }
}
