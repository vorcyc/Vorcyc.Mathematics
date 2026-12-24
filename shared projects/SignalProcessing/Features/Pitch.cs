using Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Features;

/// <summary>
/// Provides methods for pitch estimation and tracking.
/// </summary>
public static class Pitch
{
    #region time-domain methods

    /// <summary>
    /// Estimates pitch from <paramref name="samples"/> using autocorrelation method.
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="samplingRate">Sampling rate</param>
    /// <param name="startPos">Index of the first sample in array for processing</param>
    /// <param name="endPos">Index of the last sample in array for processing</param>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    public static float FromAutoCorrelation(float[] samples,
                                            int samplingRate,
                                            int startPos = 0,
                                            int endPos = -1,
                                            float low = 80/*Hz*/,
                                            float high = 400/*Hz*/)
        => FromAutoCorrelation(samples.AsSpan(), samplingRate, startPos, endPos, low, high);

    /// <summary>
    /// Estimates pitch from the FFT autocorrelation of the span. endPos of -1 means the end of the span. The search lags run from samplingRate / high to samplingRate / low. The result is samplingRate / peakIndex when the peak index is greater than 1, otherwise 0.
    /// </summary>
    /// <param name="samples">Samples to analyze.</param>
    /// <param name="samplingRate">Sampling rate in hertz.</param>
    /// <param name="startPos">Index of the first sample. The default is 0.</param>
    /// <param name="endPos">Exclusive end index. The default -1 means the end of the span.</param>
    /// <param name="low">Lowest expected pitch in hertz. The default is 80.</param>
    /// <param name="high">Highest expected pitch in hertz. The default is 400.</param>
    /// <returns>The estimated pitch in hertz, or 0 when no peak is found.</returns>
    public static float FromAutoCorrelation(ReadOnlySpan<float> samples,
                                            int samplingRate,
                                            int startPos = 0,
                                            int endPos = -1,
                                            float low = 80/*Hz*/,
                                            float high = 400/*Hz*/)
    {
        if (endPos == -1)
        {
            endPos = samples.Length;
        }

        var pitch1 = (int)(1.0 * samplingRate / high);    // 2,5 ms = 400Hz
        var pitch2 = (int)(1.0 * samplingRate / low);     // 12,5 ms = 80Hz

        var blockLength = endPos - startPos;
        var block = new float[blockLength];
        samples.Slice(startPos, blockLength).CopyTo(block);

        var fftSize = (2 * block.Length - 1).NextPowerOf2;

        var cc = new float[fftSize];
        new ConvolverFp32(fftSize).CrossCorrelate(block, block, cc);

        var start = pitch1 + block.Length - 1;
        var end = Math.Min(start + pitch2, cc.Length);

        var max = start < cc.Length ? cc[start] : 0;

        var peakIndex = start;
        for (var k = start; k < end; k++)
        {
            if (cc[k] > max)
            {
                max = cc[k];
                peakIndex = k - block.Length + 1;
            }
        }

        return max > 1.0f ? (float)samplingRate / peakIndex : 0;
    }

    /// <summary>
    /// Estimates pitch from <paramref name="signal"/> using autocorrelation method.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="startPos">Index of the first sample in signal for processing</param>
    /// <param name="endPos">Index of the last sample in signal for processing</param>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    public static float FromAutoCorrelation(SignalFp32 signal,
                                            int startPos = 0,
                                            int endPos = -1,
                                            float low = 80,
                                            float high = 400)
    {
        return FromAutoCorrelation(signal.Samples, (int)signal.SamplingRate, startPos, endPos, low, high);
    }

    /// <summary>
    /// Estimates pitch from <paramref name="samples"/> based on zero crossing rate and Schmitt trigger.
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="samplingRate">Sampling rate</param>
    /// <param name="startPos">Index of the first sample in array for processing</param>
    /// <param name="endPos">Index of the last sample in array for processing</param>
    /// <param name="lowSchmittThreshold">Lower threshold in Schmitt trigger</param>
    /// <param name="highSchmittThreshold">Upper threshold in Schmitt trigger</param>
    public static float FromZeroCrossingsSchmitt(float[] samples,
                                                 int samplingRate,
                                                 int startPos = 0,
                                                 int endPos = -1,
                                                 float lowSchmittThreshold = -1e10f,
                                                 float highSchmittThreshold = 1e10f)
        => FromZeroCrossingsSchmitt(samples.AsSpan(), samplingRate, startPos, endPos, lowSchmittThreshold, highSchmittThreshold);

    /// <summary>
    /// Estimates pitch from a Schmitt-trigger zero crossing. The default thresholds of about plus or minus 1e10 are replaced by 0.75 times the largest positive sample and 0.75 times the smallest negative sample. The result is crossings times samplingRate / 2 / span between the first and last crossing, or 0 when there is no crossing.
    /// </summary>
    /// <param name="samples">Samples to analyze.</param>
    /// <param name="samplingRate">Sampling rate in hertz.</param>
    /// <param name="startPos">Index of the first sample. The default is 0.</param>
    /// <param name="endPos">Exclusive end index. The default -1 means the end of the span.</param>
    /// <param name="lowSchmittThreshold">Lower trigger level. The sentinel near -1e10 selects 0.75 times the minimum sample.</param>
    /// <param name="highSchmittThreshold">Upper trigger level. The sentinel near 1e10 selects 0.75 times the maximum sample.</param>
    /// <returns>The estimated pitch in hertz, or 0 when no crossing is counted.</returns>
    public static float FromZeroCrossingsSchmitt(ReadOnlySpan<float> samples,
                                                 int samplingRate,
                                                 int startPos = 0,
                                                 int endPos = -1,
                                                 float lowSchmittThreshold = -1e10f,
                                                 float highSchmittThreshold = 1e10f)
    {
        if (endPos == -1)
        {
            endPos = samples.Length;
        }

        var maxPositive = 0.0f;
        var minNegative = 0.0f;

        for (var i = startPos; i < endPos; i++)
        {
            if (samples[i] > 0 && samples[i] > maxPositive) maxPositive = samples[i];
            if (samples[i] < 0 && samples[i] < minNegative) minNegative = samples[i];
        }

        var highThreshold = highSchmittThreshold < 1e9f ? highSchmittThreshold : 0.75f * maxPositive;
        var lowThreshold = lowSchmittThreshold > -1e9f ? lowSchmittThreshold : 0.75f * minNegative;

        var zcr = 0;
        var firstCrossed = endPos;
        var lastCrossed = startPos;

        // Schmitt trigger:

        var isCurrentHigh = false;

        var j = startPos;
        for (; j < endPos - 1; j++)
        {
            if (samples[j] < highThreshold && samples[j + 1] >= highThreshold && !isCurrentHigh)
            {
                isCurrentHigh = true;
                firstCrossed = j;
                break;
            }
            if (samples[j] > lowThreshold && samples[j + 1] <= lowThreshold && isCurrentHigh)
            {
                isCurrentHigh = false;
                firstCrossed = j;
                break;
            }
        }

        for (; j < endPos - 1; j++)
        {
            if (samples[j] < highThreshold && samples[j + 1] >= highThreshold && !isCurrentHigh)
            {
                zcr++;
                isCurrentHigh = true;
                lastCrossed = j;
            }
            if (samples[j] > lowThreshold && samples[j + 1] <= lowThreshold && isCurrentHigh)
            {
                zcr++;
                isCurrentHigh = false;
                lastCrossed = j;
            }
        }

        return zcr > 0 && lastCrossed > firstCrossed ? (float)zcr * samplingRate / 2 / (lastCrossed - firstCrossed) : 0;
    }

    /// <summary>
    /// Estimates pitch from <paramref name="signal"/> based on zero crossing rate and Schmitt trigger.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="startPos">Index of the first sample in array for processing</param>
    /// <param name="endPos">Index of the last sample in array for processing</param>
    /// <param name="lowSchmittThreshold">Lower threshold in Schmitt trigger</param>
    /// <param name="highSchmittThreshold">Upper threshold in Schmitt trigger</param>
    public static float FromZeroCrossingsSchmitt(SignalFp32 signal,
                                                 int startPos = 0,
                                                 int endPos = -1,
                                                 float lowSchmittThreshold = -1e10f,
                                                 float highSchmittThreshold = 1e10f)
    {
        return FromZeroCrossingsSchmitt(signal.Samples,
                                        (int)signal.SamplingRate,
                                        startPos,
                                        endPos,
                                        lowSchmittThreshold,
                                        highSchmittThreshold);
    }

    /// <summary>
    /// <para>Estimates pitch from <paramref name="samples"/> using YIN algorithm:</para>
    /// <para>
    /// De Cheveigne, A., Kawahara, H. YIN, a fundamental frequency estimator for speech and music. 
    /// The Journal of the Acoustical Society of America, 111(4). - 2002.
    /// </para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="samplingRate">Sampling rate</param>
    /// <param name="startPos">Index of the first sample in array for processing</param>
    /// <param name="endPos">Index of the last sample in array for processing</param>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    /// <param name="cmdfThreshold">CMDF threshold</param>
    public static float FromYin(float[] samples,
                                int samplingRate,
                                int startPos = 0,
                                int endPos = -1,
                                float low = 80/*Hz*/,
                                float high = 400/*Hz*/,
                                float cmdfThreshold = 0.2f)
        => FromYin(samples.AsSpan(), samplingRate, startPos, endPos, low, high, cmdfThreshold);

    /// <summary>
    /// Estimates pitch with the YIN cumulative mean normalized difference. endPos of -1 means the end of the span. The search looks for a lag whose difference is below cmdfThreshold and then walks to a local minimum, with parabolic interpolation. No accepted lag returns 0.
    /// </summary>
    /// <param name="samples">Samples to analyze.</param>
    /// <param name="samplingRate">Sampling rate in hertz.</param>
    /// <param name="startPos">Index of the first sample. The default is 0.</param>
    /// <param name="endPos">Exclusive end index. The default -1 means the end of the span.</param>
    /// <param name="low">Lowest expected pitch in hertz. The default is 80.</param>
    /// <param name="high">Highest expected pitch in hertz. The default is 400.</param>
    /// <param name="cmdfThreshold">Cumulative-mean difference threshold. The default is 0.2.</param>
    /// <returns>The estimated pitch in hertz, or 0 when no lag is accepted.</returns>
    public static float FromYin(ReadOnlySpan<float> samples,
                                int samplingRate,
                                int startPos = 0,
                                int endPos = -1,
                                float low = 80/*Hz*/,
                                float high = 400/*Hz*/,
                                float cmdfThreshold = 0.2f)
    {
        if (endPos == -1)
        {
            endPos = samples.Length;
        }

        var pitch1 = (int)(1.0 * samplingRate / high);    // 2,5 ms = 400Hz
        var pitch2 = (int)(1.0 * samplingRate / low);     // 12,5 ms = 80Hz

        var length = (endPos - startPos) / 2;

        // cumulative mean difference function (CMDF):

        var cmdf = new float[length];

        for (var i = 0; i < length; i++)
        {
            for (var j = 0; j < length; j++)
            {
                var diff = samples[j + startPos] - samples[i + j + startPos];
                cmdf[i] += diff * diff;
            }
        }

        cmdf[0] = 1;

        var sum = 0.0f;
        for (var i = 1; i < length; i++)
        {
            sum += cmdf[i];
            cmdf[i] *= i / sum;
        }

        // adjust t according to some threshold:

        var t = pitch1;     // focusing on range [pitch1 .. pitch2]

        for (; t < pitch2; t++)
        {
            if (cmdf[t] < cmdfThreshold)
            {
                while (t + 1 < pitch2 && cmdf[t + 1] < cmdf[t]) t++;
                break;
            }
        }

        // no pitch

        if (t == pitch2 || cmdf[t] >= cmdfThreshold)
        {
            return 0.0f;
        }

        // parabolic interpolation:

        var x1 = t < 1 ? t : t - 1;
        var x2 = t + 1 < length ? t + 1 : t;

        if (t == x1)
        {
            if (cmdf[t] > cmdf[x2])
            {
                t = x2;
            }
        }
        else if (t == x2)
        {
            if (cmdf[t] > cmdf[x1])
            {
                t = x1;
            }
        }
        else
        {
            t = (int)(t + (cmdf[x2] - cmdf[x1]) / (2 * cmdf[t] - cmdf[x2] - cmdf[x1]) / 2);
        }

        return samplingRate / t;
    }

    /// <summary>
    /// Estimates pitch from <paramref name="signal"/> using YIN algorithm.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="startPos">Index of the first sample in signal for processing</param>
    /// <param name="endPos">Index of the last sample in signal for processing</param>>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    /// <param name="cmdfThreshold">CMDF threshold</param>
    public static float FromYin(SignalFp32 signal,
                                int startPos = 0,
                                int endPos = -1,
                                float low = 80/*Hz*/,
                                float high = 400/*Hz*/,
                                float cmdfThreshold = 0.2f)
    {
        return FromYin(signal.Samples, (int)signal.SamplingRate, startPos, endPos, low, high, cmdfThreshold);
    }

    #endregion

    #region frequency-domain methods

    /// <summary>
    /// Estimates pitch from <paramref name="signal"/> using Harmonic Sum Spectrum (HSS) method.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="startPos">Index of the first sample in signal for processing</param>
    /// <param name="endPos">Index of the last sample in signal for processing</param>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    /// <param name="fftSize">FFT size</param>
    public static float FromHss(SignalFp32 signal,
                                int startPos = 0,
                                int endPos = -1,
                                float low = 80/*Hz*/,
                                float high = 400/*Hz*/,
                                int fftSize = 0)
    {
        endPos = ResolveEndPos(signal, endPos);
        var spectrum = ComputeWindowedPowerSpectrum(signal, startPos, endPos, fftSize);
        return FromHss(spectrum, (int)signal.SamplingRate, low, high);
    }

    /// <summary>
    /// Estimates pitch from <paramref name="spectrum"/> using Harmonic Sum Spectrum (HSS) method.
    /// </summary>
    /// <param name="spectrum">Spectrum</param>
    /// <param name="samplingRate">Sampling rate</param>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    public static float FromHss(float[] spectrum,
                                int samplingRate,
                                float low = 80/*Hz*/,
                                float high = 400/*Hz*/)
    {
        var sumSpectrum = spectrum.FastCopy();

        var fftSize = (spectrum.Length - 1) * 2;

        var startIdx = (int)(low * fftSize / samplingRate) + 1;
        var endIdx = (int)(high * fftSize / samplingRate) + 1;
        var decimations = Math.Min(spectrum.Length / endIdx, 10);

        var hssIndex = 0;
        var maxHss = 0.0f;

        for (var j = startIdx; j < endIdx; j++)
        {
            sumSpectrum[j] *= 1.5f;         // slightly emphasize 1st component

            for (var k = 2; k < decimations; k++)
            {
                sumSpectrum[j] += (spectrum[j * k - 1] + spectrum[j * k] + spectrum[j * k + 1]) / 3;
            }

            if (sumSpectrum[j] > maxHss)
            {
                maxHss = sumSpectrum[j];
                hssIndex = j;
            }
        }

        return (float)hssIndex * samplingRate / fftSize;
    }

    /// <summary>
    /// Estimates pitch from <paramref name="signal"/> using Harmonic Product Spectrum (HPS) method.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="startPos">Index of the first sample in signal for processing</param>
    /// <param name="endPos">Index of the last sample in signal for processing</param>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    /// <param name="fftSize">FFT size</param>
    public static float FromHps(SignalFp32 signal,
                                int startPos = 0,
                                int endPos = -1,
                                float low = 80/*Hz*/,
                                float high = 400/*Hz*/,
                                int fftSize = 0)
    {
        endPos = ResolveEndPos(signal, endPos);
        var spectrum = ComputeWindowedPowerSpectrum(signal, startPos, endPos, fftSize);
        return FromHps(spectrum, (int)signal.SamplingRate, low, high);
    }

    /// <summary>
    /// Estimates pitch from <paramref name="spectrum"/> using Harmonic Product Spectrum (HPS) method.
    /// </summary>
    /// <param name="spectrum">Spectrum</param>
    /// <param name="samplingRate">Sampling rate</param>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    public static float FromHps(float[] spectrum,
                                int samplingRate,
                                float low = 80/*Hz*/,
                                float high = 400/*Hz*/)
    {
        var sumSpectrum = spectrum.FastCopy();

        var fftSize = (spectrum.Length - 1) * 2;

        var startIdx = (int)(low * fftSize / samplingRate) + 1;
        var endIdx = (int)(high * fftSize / samplingRate) + 1;
        var decimations = Math.Min(spectrum.Length / endIdx, 10);

        var hpsIndex = 0;
        var maxHps = 0.0f;

        for (var j = startIdx; j < endIdx; j++)
        {
            for (var k = 2; k < decimations; k++)
            {
                sumSpectrum[j] *= (spectrum[j * k - 1] + spectrum[j * k] + spectrum[j * k + 1]) / 3;
            }

            if (sumSpectrum[j] > maxHps)
            {
                maxHps = sumSpectrum[j];
                hpsIndex = j;
            }
        }

        return (float)hpsIndex * samplingRate / fftSize;
    }

    /// <summary>
    /// Estimates pitch from <paramref name="signal"/> based on spectral peaks.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="startPos">Index of the first sample in signal for processing</param>
    /// <param name="endPos">Index of the last sample in signal for processing</param>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    /// <param name="fftSize">FFT size</param>
    public static float FromSpectralPeaks(SignalFp32 signal,
                                          int startPos = 0,
                                          int endPos = -1,
                                          float low = 80/*Hz*/,
                                          float high = 400/*Hz*/,
                                          int fftSize = 0)
    {
        endPos = ResolveEndPos(signal, endPos);
        var spectrum = ComputeWindowedPowerSpectrum(signal, startPos, endPos, fftSize);
        return FromSpectralPeaks(spectrum, (int)signal.SamplingRate, low, high);
    }

    /// <summary>
    /// Estimates pitch from <paramref name="spectrum"/> based on spectral peaks.
    /// </summary>
    /// <param name="spectrum">Spectrum</param>
    /// <param name="samplingRate">Sampling rate</param>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    public static float FromSpectralPeaks(float[] spectrum,
                                          int samplingRate,
                                          float low = 80/*Hz*/,
                                          float high = 400/*Hz*/)
    {
        var fftSize = (spectrum.Length - 1) * 2;

        var startIdx = (int)(low * fftSize / samplingRate) + 1;
        var endIdx = (int)(high * fftSize / samplingRate) + 1;

        for (var k = startIdx + 1; k < endIdx; k++)
        {
            if (spectrum[k] > spectrum[k - 1] && spectrum[k] > spectrum[k - 2] &&
                spectrum[k] > spectrum[k + 1] && spectrum[k] > spectrum[k + 2])
            {
                return (float)k * samplingRate / fftSize;
            }
        }

        return (float)startIdx * samplingRate / fftSize;
    }

    /// <summary>
    /// Estimates pitch from <paramref name="signal"/> based on its cepstrum.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="startPos">Index of the first sample in signal for processing</param>
    /// <param name="endPos">Index of the last sample in signal for processing</param>
    /// <param name="low">Lower frequency of expected pitch range</param>
    /// <param name="high">Upper frequency of expected pitch range</param>
    /// <param name="cepstrumSize">Size of cepstrum</param>
    /// <param name="fftSize">FFT size</param>
    public static float FromCepstrum(SignalFp32 signal,
                                     int startPos = 0,
                                     int endPos = -1,
                                     float low = 80/*Hz*/,
                                     float high = 400/*Hz*/,
                                     int cepstrumSize = 256,
                                     int fftSize = 1024)
    {
        endPos = ResolveEndPos(signal, endPos);
        var frame = CopyAnalysisFrame(signal, startPos, endPos);
        var samplingRate = signal.SamplingRate;
        var pitch1 = (int)(samplingRate / high);
        var pitch2 = Math.Min(cepstrumSize - 1, (int)(samplingRate / low));

        var cepstrum = new float[cepstrumSize];

        var cepstralTransform = new CepstralTransformFp32(cepstrumSize, fftSize);
        cepstralTransform.RealCepstrum(frame, cepstrum);

        var max = cepstrum[pitch1];
        var peakIndex = pitch1;
        for (var k = pitch1 + 1; k <= pitch2; k++)
        {
            if (cepstrum[k] > max)
            {
                max = cepstrum[k];
                peakIndex = k;
            }
        }

        return samplingRate / peakIndex;
    }

    private static int ResolveEndPos(SignalFp32 signal, int endPos)
        => endPos == -1 ? signal.Length : endPos;

    private static float[] CopyAnalysisFrame(SignalFp32 signal, int startPos, int endPos)
    {
        var length = endPos - startPos;
        var frame = new float[length];
        signal.Samples.Slice(startPos, length).CopyTo(frame);
        return frame;
    }

    private static float[] GetWindowedAnalysisFrame(SignalFp32 signal, int startPos, int endPos)
    {
        var frame = CopyAnalysisFrame(signal, startPos, endPos);
        frame.ApplyWindow(WindowType.Hann);
        return frame;
    }

    private static float[] ComputeWindowedPowerSpectrum(SignalFp32 signal, int startPos, int endPos, int fftSize)
    {
        var frame = GetWindowedAnalysisFrame(signal, startPos, endPos);
        var size = fftSize > 0 ? fftSize : frame.Length.NextPowerOf2;
        var fft = new RealFftFp32(size);
        var spectrum = new float[size / 2 + 1];

        if (frame.Length < size)
        {
            var padded = new float[size];
            frame.CopyTo(padded);
            fft.PowerSpectrum(padded, spectrum, false);
        }
        else
        {
            fft.PowerSpectrum(frame.AsSpan(0, size), spectrum, false);
        }

        return spectrum;
    }

    #endregion
}
