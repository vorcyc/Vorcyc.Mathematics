using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.Statistics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>
/// Frequency-domain characteristics interface.
/// </summary>
public interface IFrequencyDomainCharacteristicsFp32
{
    /// <summary>
    /// Gets one-sided magnitudes. DC is not forced to zero.
    /// </summary>
    float[] Magnitudes { get; }

    /// <summary>
    /// Gets the magnitude-weighted mean frequency in hertz, or 0 when the magnitudes sum to almost nothing.
    /// </summary>
    float Centroid { get; }

    /// <summary>
    /// Gets the frequency of the peak magnitude, skipping DC when more than one bin exists.
    /// </summary>
    float Frequency { get; }

    /// <summary>
    /// Gets one-sided phases of the spectrum.
    /// </summary>
    float[] Phases { get; }

    /// <summary>
    /// Gets successive phase differences multiplied by the sampling rate.
    /// </summary>
    float[] AngularVelocities { get; }

    /// <summary>
    /// Onesided magnitudes for bins <c>0 … retainedLength-1</c> (typically <c>N/2+1</c>).
    /// Does not zero DC.
    /// </summary>
    internal static float[] GetMagnitudes(ComplexFp32[] fftResult, int retainedLength)
    {
        int n = Math.Min(retainedLength, fftResult.Length);
        float[] magnitudes = new float[n];
        for (int i = 0; i < n; i++)
            magnitudes[i] = fftResult[i].Magnitude;
        return magnitudes;
    }

    /// <param name="fftLength">Full FFT length N (not onesided bin count).</param>
    internal static float GetCentroid(float[] magnitudes, float samplingRate, int fftLength, ComputingContext? context = null)
    {
        if (fftLength < 1) fftLength = Math.Max(1, magnitudes.Length);
        var binWidth = samplingRate / fftLength;
        int n = magnitudes.Length;
        var mode = ComputingContextExecution.ResolveKernelMode(context, n, true, key: DispatchKeys.FreqCentroid);

        float numerator;
        float denominator;
        if (mode == CpuExecutionMode.Normal)
        {
            numerator = 0f;
            denominator = 0f;
            for (var i = 0; i < n; i++)
            {
                numerator += i * binWidth * magnitudes[i];
                denominator += magnitudes[i];
            }
        }
        else if (ComputingContextExecution.UseParallelIndexed(context, n, 4))
        {
            int workers = ComputingContextExecution.ParallelWorkerCount(context);
            int chunks = Math.Max(1, Math.Min(workers, n));
            var numParts = new float[chunks];
            var denParts = new float[chunks];
            ComputingContextExecution.ForEach(context, 0, chunks, c =>
            {
                int start = c * n / chunks;
                int end = (c + 1) * n / chunks;
                float num = 0f, den = 0f;
                for (int i = start; i < end; i++)
                {
                    num += i * binWidth * magnitudes[i];
                    den += magnitudes[i];
                }
                numParts[c] = num;
                denParts[c] = den;
            }, n / chunks);
            numerator = 0f;
            denominator = 0f;
            for (int c = 0; c < chunks; c++)
            {
                numerator += numParts[c];
                denominator += denParts[c];
            }
        }
        else
        {
            int width = Vector<float>.Count;
            var numVec = Vector<float>.Zero;
            var denVec = Vector<float>.Zero;
            int i = 0;
            var freqs = new float[width];
            for (; i <= n - width; i += width)
            {
                for (int k = 0; k < width; k++)
                    freqs[k] = (i + k) * binWidth;
                var mag = new Vector<float>(magnitudes, i);
                numVec += new Vector<float>(freqs) * mag;
                denVec += mag;
            }
            numerator = Vector.Dot(numVec, Vector<float>.One);
            denominator = Vector.Dot(denVec, Vector<float>.One);
            for (; i < n; i++)
            {
                numerator += i * binWidth * magnitudes[i];
                denominator += magnitudes[i];
            }
        }

        return denominator > 1e-30f ? numerator / denominator : 0f;
    }

    /// <summary>Dominant tone frequency; skips DC bin when looking for a peak.</summary>
    internal static float GetFrequency(float[] magnitudes, float samplingRate, float resolution, ComputingContext? context = null)
    {
        if (magnitudes.Length == 0) return 0f;
        int start = magnitudes.Length > 1 ? 1 : 0;
        int maxIndex = start;
        float maxVal = magnitudes[start];
        int n = magnitudes.Length;
        if (ComputingContextExecution.UseParallelIndexed(context, n, 2) && n - start > 1)
        {
            int workers = ComputingContextExecution.ParallelWorkerCount(context);
            int span = n - start;
            int chunks = Math.Max(1, Math.Min(workers, span));
            var idx = new int[chunks];
            var val = new float[chunks];
            ComputingContextExecution.ForEach(context, 0, chunks, c =>
            {
                int a = start + c * span / chunks;
                int b = start + (c + 1) * span / chunks;
                int best = a;
                float bestVal = magnitudes[a];
                for (int i = a + 1; i < b; i++)
                {
                    if (magnitudes[i] > bestVal)
                    {
                        bestVal = magnitudes[i];
                        best = i;
                    }
                }
                idx[c] = best;
                val[c] = bestVal;
            }, span / chunks);
            for (int c = 0; c < chunks; c++)
            {
                if (val[c] > maxVal || (val[c] == maxVal && idx[c] < maxIndex))
                {
                    maxVal = val[c];
                    maxIndex = idx[c];
                }
            }
        }
        else
        {
            for (int i = start + 1; i < n; i++)
            {
                if (magnitudes[i] > maxVal)
                {
                    maxVal = magnitudes[i];
                    maxIndex = i;
                }
            }
        }

        float frequency = maxIndex * resolution;
        if (frequency > samplingRate / 2)
            frequency = samplingRate - frequency;
        return frequency;
    }

    internal static float[] GetPhases(ComplexFp32[] fftResult, int retainedLength)
    {
        int n = Math.Min(retainedLength, fftResult.Length);
        float[] phases = new float[n];
        for (int i = 0; i < n; i++)
            phases[i] = fftResult[i].Phase;
        return phases;
    }

    internal static float[] GetAngularVelocities(float[] phases, float samplingRate, ComputingContext? context = null)
    {
        if (phases.Length < 2)
            return [];
        int n = phases.Length - 1;
        float[] angularVelocity = new float[n];
        var mode = ComputingContextExecution.ResolveKernelMode(context, n, true);
        if (mode != CpuExecutionMode.Normal && !ComputingContextExecution.UseParallelIndexed(context, n, 2)
            && n >= Vector<float>.Count)
        {
            int width = Vector<float>.Count;
            var scale = new Vector<float>(samplingRate);
            int i = 0;
            for (; i <= n - width; i += width)
            {
                var next = new Vector<float>(phases, i + 1);
                var cur = new Vector<float>(phases, i);
                ((next - cur) * scale).CopyTo(angularVelocity, i);
            }
            for (; i < n; i++)
                angularVelocity[i] = (phases[i + 1] - phases[i]) * samplingRate;
            return angularVelocity;
        }

        ComputingContextExecution.ForEach(context, 0, n, i =>
            angularVelocity[i] = (phases[i + 1] - phases[i]) * samplingRate, 2);
        return angularVelocity;
    }

    /// <summary>
    /// Onesided power spectral density from magnitudes |X[k]|.
    /// <c>P = |X|² / (fs·N)</c>, with onesided ×2 on interior bins (not DC / Nyquist).
    /// </summary>
    /// <param name="fftLength">Full FFT length N.</param>
    internal static float[] GetPowerSpectralDensity(float[] magnitudes, float samplingRate, int fftLength, ComputingContext? context = null)
    {
        if (fftLength < 1) fftLength = Math.Max(1, (magnitudes.Length - 1) * 2);
        float inv = 1f / (Math.Max(1e-30f, samplingRate) * fftLength);
        float[] psd = new float[magnitudes.Length];
        int last = magnitudes.Length - 1;
        int n = magnitudes.Length;
        var mode = ComputingContextExecution.ResolveKernelMode(context, n, true);
        if (mode != CpuExecutionMode.Normal && !ComputingContextExecution.UseParallelIndexed(context, n, 2)
            && n >= Vector<float>.Count)
        {
            int width = Vector<float>.Count;
            var scale = new Vector<float>(inv);
            var two = new Vector<float>(2f);
            int i = 0;
            if (n > 0)
            {
                psd[0] = magnitudes[0] * magnitudes[0] * inv;
                i = 1;
            }
            int interiorEnd = Math.Max(i, last);
            for (; i + width <= interiorEnd; i += width)
            {
                var mag = new Vector<float>(magnitudes, i);
                (mag * mag * scale * two).CopyTo(psd, i);
            }
            for (; i < n; i++)
            {
                float p = magnitudes[i] * magnitudes[i] * inv;
                if (i > 0 && i < last)
                    p *= 2f;
                psd[i] = p;
            }
            return psd;
        }

        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            float p = magnitudes[i] * magnitudes[i] * inv;
            if (i > 0 && i < last)
                p *= 2f;
            psd[i] = p;
        }, 4);
        return psd;
    }
}
