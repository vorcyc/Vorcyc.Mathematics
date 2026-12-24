using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Framework.Utilities;
using Vorcyc.Mathematics.Statistics;
namespace Vorcyc.Mathematics.SignalProcessing.Signals;
/// <summary>
/// Defines an interface for accessing key time-domain characteristics of a signal, such as period, amplitude, power,
/// energy, root mean square (RMS), zero-crossing rate, and entropy. Provides methods and properties to analyze the
/// statistical and structural features of a signal in the time domain.
/// </summary>
/// <remarks>This interface is intended for use with signal processing applications that require extraction of
/// fundamental time-domain features. Implementations should ensure that property values are computed according to
/// standard definitions for each characteristic. All properties are read-only and represent precomputed or
/// on-demand-calculated metrics for the underlying signal data. Thread safety and performance considerations depend on
/// the specific implementation.</remarks>
public interface ITimeDomainCharacteristicsFp32
{
    /// <summary>
    /// Gets the period of the signal. For discrete sampled signals, this can be viewed as the reciprocal
    /// of the sampling rate or the reciprocal of the fundamental frequency, depending on the specific definition.
    /// Used to describe the periodicity of the signal in the time domain.
    /// </summary>
    float Period { get; }
    /// <summary>
    /// Gets the amplitude of the signal, defined as the difference between the maximum and minimum sample values.
    /// Reflects the overall amplitude range of the signal in the time domain.
    /// </summary>
    float Amplitude { get; }
    /// <summary>
    /// Gets the total power of the signal, calculated as the sum of squares of all samples.
    /// Suitable for evaluating the overall energy intensity of the signal (unnormalized).
    /// </summary>
    float TotalPower { get; }
    /// <summary>
    /// Gets the average power of the signal, calculated as the sum of squared samples divided by the number of samples.
    /// Represents the average energy intensity per sample.
    /// </summary>
    float AveragePower { get; }
    /// <summary>
    /// Gets the total energy of the signal, calculated identically to total power (sum of squared samples).
    /// For finite-length time series, total energy is equivalent to total power.
    /// </summary>
    float TotalEnergy { get; }
    /// <summary>
    /// Gets the average energy of the signal, calculated as the mean of squared sample values (sum of squares / number of samples).
    /// </summary>
    float AverageEnergy { get; }
    /// <summary>
    /// Gets the Root Mean Square (RMS), defined as the square root of the average energy.
    /// Commonly used to measure the effective amplitude of a signal.
    /// </summary>
    float Rms { get; }
    /// <summary>
    /// Gets the Zero-Crossing Rate (ZCR), representing the frequency of sign changes between adjacent samples.
    /// The value ranges from [0, 1]; a higher value indicates more frequent zero crossings.
    /// </summary>
    float ZeroCrossingRate { get; }
    /// <summary>
    /// Gets the normalized Shannon entropy of the signal, used to measure the complexity or randomness of the amplitude distribution.
    /// The value ranges from [0, 1]; a higher value indicates a more uniform distribution and greater randomness.
    /// </summary>
    float Entropy { get; }
    /// <summary>
    /// Calculates the Shannon entropy of the data using the specified number of bins.
    /// </summary>
    /// <param name="binCount">The number of bins used to partition the data for entropy calculation; must be greater than 0.</param>
    /// <returns>A floating-point value representing the calculated entropy. Returns 0 when the data is empty or all values fall into a single bin.</returns>
    float GetEntropy(int binCount = 32);

    #region Amplitude
    /// <summary>
    /// Gets the amplitude of the signal (difference between the maximum and minimum values).
    /// </summary>
    /// <remarks>This is the baseline version, used to verify the correctness of other optimized versions.</remarks>
    internal static float GetAmplitude_Normal(Span<float> samples)
    {
        var max = samples.Max();
        var min = samples.Min();
        return max - min;
    }
    /// <summary>
    /// Gets the amplitude of the signal (difference between the maximum and minimum values).
    /// </summary>
    internal static float GetAmplitude_Simd(Span<float> samples)
    {
        var (max, min) = ExtremeValueFinder.FindExtremeValue(samples);
        return max - min;
    }
    #endregion
    #region Power
    /// <summary>
    /// Gets the total power of the signal (sum of squared samples).
    /// </summary>
    /// <remarks>This is the baseline version, used to verify the correctness of other optimized versions.</remarks>
    internal static float GetTotalPower_Normal(ReadOnlySpan<float> samples)
    {
        float sumOfSquares = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            sumOfSquares += samples[i] * samples[i];
        }
        return sumOfSquares;
    }
    /// <summary>
    /// Gets the average power of the signal (mean of squared samples).
    /// </summary>
    /// <param name="samples"></param>
    /// <returns></returns>
    /// <remarks>This is the baseline version, used to verify the correctness of other optimized versions.</remarks>
    internal static float GetAveragePower_Normal(ReadOnlySpan<float> samples) => GetTotalPower_Normal(samples) / samples.Length;
    /// <summary>
    /// Gets the total power of the signal (sum of squared samples) using SIMD optimization.
    /// </summary>
    internal static float GetTotalPower_Simd(ReadOnlySpan<float> samples)
    {
        float sumOfSquares = 0;
        int vectorSize = Vector<float>.Count;
        int i = 0;
        // 浣跨敤SIMD杩涜骞惰璁＄畻
        for (; i <= samples.Length - vectorSize; i += vectorSize)
        {
            var vector = new Vector<float>(samples.Slice(i, vectorSize));
            sumOfSquares += Vector.Dot(vector, vector);
        }
        // 澶勭悊鍓╀綑鐨勫厓绱?
        for (; i < samples.Length; i++)
        {
            sumOfSquares += samples[i] * samples[i];
        }
        return sumOfSquares;
    }
    internal static float GetAveragePower_Simd(ReadOnlySpan<float> samples) => GetTotalPower_Simd(samples) / samples.Length;
    #endregion
    #region Energy
    /// <summary>
    /// Gets the total energy of the signal (sum of squared samples).
    /// </summary>
    /// <remarks>This is the baseline version, used to verify the correctness of other optimized versions.</remarks>
    internal static float GetTotalEnergy_Normal(ReadOnlySpan<float> samples)
    {
        float sum = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            sum += samples[i] * samples[i];
        }
        return sum;
    }
    /// <summary>
    /// Gets the average energy of the signal (mean of squared samples).
    /// </summary>
    /// <remarks>This is the baseline version, used to verify the correctness of other optimized versions.</remarks>
    internal static float GetAverageEnergy_Normal(ReadOnlySpan<float> samples) => GetTotalEnergy_Normal(samples) / samples.Length;
    /// <summary>
    /// Gets the total energy of the signal (sum of squared samples) using SIMD optimization.
    /// </summary>
    internal static float GetTotalEnergy_Simd(ReadOnlySpan<float> samples)
    {
        float sum = 0f;
        int vectorSize = Vector<float>.Count; // 鑾峰彇SIMD鍚戦噺鐨勫ぇ灏?
        int i = 0;
        // 浣跨敤SIMD杩涜骞惰璁＄畻
        for (; i <= samples.Length - vectorSize; i += vectorSize)
        {
            var vector = new Vector<float>(samples.Slice(i, vectorSize));
            sum += Vector.Dot(vector, vector); // 璁＄畻鍚戦噺鐨勭偣绉苟绱姞鍒皊um
        }
        // 澶勭悊鍓╀綑鐨勫厓绱?
        for (; i < samples.Length; i++)
        {
            sum += samples[i] * samples[i];
        }
        return sum;
    }
    /// <summary>
    /// Gets the average energy of the signal (mean of squared samples) using SIMD optimization.
    /// </summary>
    internal static float GetAverageEnergy_Simd(ReadOnlySpan<float> samples) => GetTotalEnergy_Simd(samples) / samples.Length;
    #endregion
    #region RMS (Root Mean Square)
    /// <summary>
    /// Baseline implementation for calculating the Root Mean Square (RMS).
    /// Defined as the square root of the average energy: RMS = sqrt(Avg(x虏)).
    /// Used to verify the correctness of other optimized versions.
    /// </summary>
    /// <param name="samples">A read-only span of samples.</param>
    /// <returns>The RMS value of the input samples.</returns>
    /// <remarks>This is the baseline version, used to verify the correctness of other optimized versions.</remarks>
    internal static float GetRms_Normal(ReadOnlySpan<float> samples) => MathF.Sqrt(GetAverageEnergy_Normal(samples));
    /// <summary>
    /// SIMD-optimized Root Mean Square (RMS) calculation.
    /// Accelerates the average energy computation via vectorization, then takes the square root to obtain the RMS.
    /// Offers higher performance on large-scale data.
    /// </summary>
    /// <param name="samples">A read-only span of samples.</param>
    /// <returns>The RMS value of the input samples.</returns>
    internal static float GetRms_Simd(ReadOnlySpan<float> samples) => MathF.Sqrt(GetAverageEnergy_Simd(samples));
    #endregion
    #region Zero Crossing Rate
    /// <summary>
    /// Calculates the Zero-Crossing Rate (ZCR) of the signal.
    /// The ZCR is the proportion of adjacent sample pairs where a sign change occurs relative to the total number of adjacent pairs.
    /// This implementation adds a small positive bias (1e-4f) to each sample to effectively avoid false crossings
    /// caused by floating-point precision issues or noise near zero, improving robustness and stability
    /// in real audio signals, especially in low-energy segments.
    /// </summary>
    /// <param name="samples">A read-only span of samples.</param>
    /// <returns>The normalized zero-crossing rate in the range [0, 1]; a higher value indicates more frequent zero crossings.</returns>
    /// <remarks>
    /// The normalization denominator is (samples.Length - 1), i.e., the number of adjacent sample pairs.
    /// This method is commonly used in voiced/unvoiced speech classification, voice activity detection (VAD),
    /// and audio event classification.
    /// This is the baseline version, used to verify the correctness of other optimized versions.
    /// </remarks>
    internal static float GetZeroCrossingRate_Normal(ReadOnlySpan<float> samples)
    {
        if (samples.Length <= 1)
            return 0f; // 鏍锋湰涓嶈冻浠ュ舰鎴愮浉閭诲锛岀洿鎺ヨ繑鍥?0
        const float disbalance = 1e-4f; // 寰皬姝ｅ亸缃紝闃叉闆堕檮杩戝櫔澹板鑷磋櫄鍋囪繃闆?
        // 鍙栫涓€涓牱鏈苟鍔犱笂鍋忕疆浣滀负鍓嶄竴鏍锋湰
        var prevSample = samples[0] + disbalance;
        var rate = 0;
        for (var i = 1; i < samples.Length; i++)
        {
            var sample = samples[i] + disbalance;
            // 绗﹀彿鍙樺寲鍒欒涓轰竴娆¤繃闆?
            if ((sample >= 0) != (prevSample >= 0))
            {
                rate++;
            }
            prevSample = sample;
        }
        // 闄や互鐩搁偦鏍锋湰瀵规暟閲忚繘琛屽綊涓€鍖?
        return (float)rate / (samples.Length - 1);
    }
    /// <summary>
    /// SIMD zero-crossing rate. Short inputs and machines without hardware vectors use the scalar kernel.
    /// </summary>
    internal static float GetZeroCrossingRate_Simd(ReadOnlySpan<float> samples)
    {
        int len = samples.Length;
        if (len <= 1)
            return 0f;
        if (len < Vector<float>.Count || !Vector.IsHardwareAccelerated)
            return GetZeroCrossingRate_Normal(samples);
        return (float)CountZeroCrossings_Simd(samples) / (len - 1);
    }

    /// <summary>
    /// Parallel zero-crossing rate. Each chunk counts crossings with the SIMD kernel; boundaries between chunks are merged afterward.
    /// </summary>
    internal static float GetZeroCrossingRate_Parallel(ReadOnlySpan<float> samples, ComputingContext? context)
    {
        int len = samples.Length;
        if (len <= 1)
            return 0f;

        var data = samples.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        int chunk = (len + workers - 1) / workers;
        var partials = new int[workers];

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= len)
                return;
            int end = Math.Min(start + chunk, len);
            partials[worker] = CountZeroCrossings_Simd(data.AsSpan(start, end - start));
        });

        int transitions = 0;
        for (int w = 0; w < partials.Length; w++)
            transitions += partials[w];

        const float disbalance = 1e-4f;
        for (int w = 0; w < workers - 1; w++)
        {
            int boundary = (w + 1) * chunk;
            if (boundary <= 0 || boundary >= len)
                continue;
            float left = data[boundary - 1] + disbalance;
            float right = data[boundary] + disbalance;
            if ((left >= 0) != (right >= 0))
                transitions++;
        }

        return (float)transitions / (len - 1);
    }

    private static int CountZeroCrossings_Simd(ReadOnlySpan<float> samples)
    {
        int len = samples.Length;
        if (len <= 1)
            return 0;
        const float disbalance = 1e-4f;
        if (len < Vector<float>.Count || !Vector.IsHardwareAccelerated)
        {
            int rateScalar = 0;
            float prev = samples[0] + disbalance;
            for (int idx = 1; idx < len; idx++)
            {
                float cur = samples[idx] + disbalance;
                if ((cur >= 0) != (prev >= 0))
                    rateScalar++;
                prev = cur;
            }
            return rateScalar;
        }

        int transitions = 0;
        int vectorSize = Vector<float>.Count;
        Vector<float> bias = new(disbalance);
        float prevScalar = samples[0] + disbalance;
        ref float baseRef = ref MemoryMarshal.GetReference(samples);
        int i = 0;
        for (; i <= len - vectorSize; i += vectorSize)
        {
            ref float blockStart = ref Unsafe.Add(ref baseRef, i);
            Vector<float> v = Unsafe.ReadUnaligned<Vector<float>>(ref Unsafe.As<float, byte>(ref blockStart));
            v += bias;
            int maskNeg;
            if (Avx.IsSupported && vectorSize == 8)
                maskNeg = Avx.MoveMask(v.AsVector256());
            else
                maskNeg = Sse.MoveMask(v.AsVector128());

            int maskBits = (1 << vectorSize) - 1;
            int nonNegativeMask = (~maskNeg) & maskBits;
            int diffMask = nonNegativeMask ^ (nonNegativeMask << 1);
            int validMask = maskBits ^ 1;
            transitions += BitOperations.PopCount((uint)(diffMask & validMask));

            float head = samples[i] + disbalance;
            if ((head >= 0) != (prevScalar >= 0))
                transitions++;
            prevScalar = samples[i + vectorSize - 1] + disbalance;
        }

        for (; i < len; i++)
        {
            float cur = samples[i] + disbalance;
            if ((cur >= 0) != (prevScalar >= 0))
                transitions++;
            prevScalar = cur;
        }

        return transitions;
    }
    #endregion
    #region Entropy
    /// <summary>
    /// Calculates the normalized Shannon entropy of the signal, used to measure the complexity or randomness of the amplitude distribution.
    /// Estimates the probability distribution by uniformly binning the absolute sample values, computes the entropy,
    /// and normalizes it to the [0, 1] range.
    /// </summary>
    /// <param name="samples">A read-only span of samples.</param>
    /// <param name="binCount">The number of histogram bins; defaults to 32. Recommended range is 8鈥?4.</param>
    /// <returns>The normalized Shannon entropy (0 to 1).
    /// 0 indicates complete certainty (e.g., silence or a pure tone); 1 indicates maximum randomness (e.g., white noise).</returns>
    internal static float GetEntropy_Normal(ReadOnlySpan<float> samples, int binCount = 32)
    {
        int len = samples.Length;
        if (len == 0) return 0f;
        // 闄愬埗 binCount 鍚堢悊鑼冨洿锛岃嚦灏?2 涓?bin 鎵嶆湁鎰忎箟
        if (len < binCount) binCount = len;
        if (binCount < 2) return 0f; // 鍗曚釜 bin 鎴栨洿灏戯紝鐔典负 0
        // 璁＄畻缁濆鍊肩殑鏈€灏忓拰鏈€澶у€?
        float min = MathF.Abs(samples[0]);
        float max = min;
        for (int i = 1; i < len; i++)
        {
            float absVal = MathF.Abs(samples[i]);
            if (absVal < min) min = absVal;
            if (absVal > max) max = absVal;
        }
        // 鑻ヤ俊鍙峰箙搴﹀嚑涔庢亽瀹氾紝鐔典负 0
        if (max - min < 1e-8f) return 0f;
        float binLength = (max - min) / binCount;
        var bins = new int[binCount];
        // 缁熻钀藉叆姣忎釜 bin 鐨勬牱鏈暟锛屾敞鎰忚竟鐣?clamp
        for (int i = 0; i < len; i++)
        {
            float value = MathF.Abs(samples[i]);
            int idx = (int)((value - min) / binLength);
            if (idx < 0) idx = 0;
            if (idx >= binCount) idx = binCount - 1;
            bins[idx]++;
        }
        // 璁＄畻棣欏啘鐔碉紙绱姞璐熷€硷級
        float entropy = 0f;
        float invLen = 1f / len;
        for (int i = 0; i < binCount; i++)
        {
            float p = bins[i] * invLen;
            if (p > 1e-8f)
            {
                entropy += p * MathF.Log2(p);  // p*log2(p) 鈮?0
            }
        }
        // 鍙栬礋骞跺綊涓€鍖栧埌 [0, 1]
        float maxPossibleEntropy = MathF.Log2(binCount);
        return -entropy / maxPossibleEntropy;
    }
    /// <summary>
    /// SIMD-optimized normalized Shannon entropy calculation.
    /// Accelerates the min/max search of absolute values via vectorization; builds a histogram and computes
    /// the entropy, normalized to the [0, 1] range.
    /// </summary>
    /// <param name="samples">A read-only span of samples.</param>
    /// <param name="binCount">The number of histogram bins; defaults to 32. Recommended range is 8鈥?4.</param>
    internal static float GetEntropy_Simd(ReadOnlySpan<float> samples, int binCount = 32)
    {
        int len = samples.Length;
        if (len == 0)
        {
            return 0f;
        }
        if (len < binCount)
        {
            binCount = len;
        }
        if (binCount < 2)
        {
            return 0f;
        }
        var (min, max) = AbsMinMax_Simd(samples);
        if (max - min < 1e-8f)
        {
            return 0f;
        }
        // 2) 鏋勫缓鐩存柟鍥撅紙鏍囬噺鍐欏叆鏇寸ǔ濡ワ級锛屽噺灏戦噸澶嶅紑閿€
        float binLength = (max - min) / binCount;
        float invBinLength = 1f / binLength;
        var bins = new int[binCount];
        // 浣跨敤棰勮绠楃殑鍊掓暟涓?clamp锛岄伩鍏嶉櫎娉曚笌瓒婄晫
        for (int idxSample = 0; idxSample < len; idxSample++)
        {
            float value = MathF.Abs(samples[idxSample]);
            int idx = (int)((value - min) * invBinLength);
            if (idx < 0) idx = 0;
            if (idx >= binCount) idx = binCount - 1;
            bins[idx]++;
        }
        // 3) 璁＄畻鐔靛苟褰掍竴鍖栧埌 [0, 1]
        float entropy = 0f;
        float invLen = 1f / len;
        for (int b = 0; b < binCount; b++)
        {
            float p = bins[b] * invLen;
            if (p > 1e-8f)
            {
                entropy += p * MathF.Log2(p); // 绱姞璐熷€?
            }
        }
        return -entropy / MathF.Log2(binCount);
    }

    /// <summary>
    /// Parallel normalized Shannon entropy. Chunks take absolute min/max with the SIMD kernel,
    /// build independent histograms, and merge bin counts before the scalar log.
    /// </summary>
    internal static float GetEntropy_Parallel(ReadOnlySpan<float> samples, int binCount, ComputingContext? context)
    {
        int len = samples.Length;
        if (len == 0)
            return 0f;
        if (len < binCount)
            binCount = len;
        if (binCount < 2)
            return 0f;

        var data = samples.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        int chunk = (len + workers - 1) / workers;
        var mins = new float[workers];
        var maxs = new float[workers];
        Array.Fill(mins, float.PositiveInfinity);
        Array.Fill(maxs, float.NegativeInfinity);

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= len)
                return;
            int end = Math.Min(start + chunk, len);
            (mins[worker], maxs[worker]) = AbsMinMax_Simd(data.AsSpan(start, end - start));
        });

        float min = float.PositiveInfinity;
        float max = float.NegativeInfinity;
        for (int w = 0; w < workers; w++)
        {
            if (mins[w] < min) min = mins[w];
            if (maxs[w] > max) max = maxs[w];
        }
        if (max - min < 1e-8f)
            return 0f;

        float invBinLength = binCount / (max - min);
        var histograms = new int[workers][];
        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= len)
                return;
            int end = Math.Min(start + chunk, len);
            var local = new int[binCount];
            var slice = data.AsSpan(start, end - start);
            for (int i = 0; i < slice.Length; i++)
            {
                float value = MathF.Abs(slice[i]);
                int idx = (int)((value - min) * invBinLength);
                if (idx < 0) idx = 0;
                if (idx >= binCount) idx = binCount - 1;
                local[idx]++;
            }
            histograms[worker] = local;
        });

        var bins = new int[binCount];
        for (int w = 0; w < workers; w++)
        {
            var local = histograms[w];
            if (local is null)
                continue;
            for (int b = 0; b < binCount; b++)
                bins[b] += local[b];
        }

        float entropy = 0f;
        float invLen = 1f / len;
        for (int b = 0; b < binCount; b++)
        {
            float p = bins[b] * invLen;
            if (p > 1e-8f)
                entropy += p * MathF.Log2(p);
        }
        return -entropy / MathF.Log2(binCount);
    }

    private static (float min, float max) AbsMinMax_Simd(ReadOnlySpan<float> samples)
    {
        int len = samples.Length;
        int vsz = Vector<float>.Count;
        int i = 0;
        var vmin = new Vector<float>(float.PositiveInfinity);
        var vmax = new Vector<float>(float.NegativeInfinity);
        for (; i <= len - vsz; i += vsz)
        {
            var v = Vector.Abs(new Vector<float>(samples.Slice(i, vsz)));
            vmin = Vector.Min(vmin, v);
            vmax = Vector.Max(vmax, v);
        }
        float min = float.PositiveInfinity;
        float max = float.NegativeInfinity;
        for (int k = 0; k < vsz; k++)
        {
            float a = vmin[k];
            float b = vmax[k];
            if (a < min) min = a;
            if (b > max) max = b;
        }
        for (; i < len; i++)
        {
            float a = MathF.Abs(samples[i]);
            if (a < min) min = a;
            if (a > max) max = a;
        }
        return (min, max);
    }

    internal static void EntropyResultCompareTest()
    {
        int i = 0;
        while (i++ < 100)
        {
            var consoleColor = (ConsoleColor)System.Random.Shared.Next(0, 15);
            var samples = new float[System.Random.Shared.Next(10000, 100000)];
            samples.FillWithRandomNumber();
            ITimeDomainCharacteristicsFp32.GetEntropy_Normal(samples).PrintLine(consoleColor);
            ITimeDomainCharacteristicsFp32.GetEntropy_Simd(samples).PrintLine(consoleColor);
        }
    }
    #endregion
}
