using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Matched filtering and linear-FM templates.</summary>
public static class MatchedFilter
{
    /// <summary>
    /// Builds a Hann-windowed linear frequency-modulated chirp.
    /// </summary>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="durationSeconds">Chirp duration in seconds.</param>
    /// <param name="startHz">Frequency at the start of the chirp, in hertz.</param>
    /// <param name="endHz">Frequency at the end of the chirp, in hertz.</param>
    /// <returns>Chirp samples. The length is at least 2.</returns>
    public static float[] MakeLfmChirp(float sampleRate, float durationSeconds, float startHz, float endHz)
        => MakeLfmChirp<float>(sampleRate, durationSeconds, startHz, endHz);

    /// <summary>
    /// Builds a Hann-windowed linear frequency-modulated chirp.
    /// The instantaneous frequency moves linearly from <paramref name="startHz"/> to <paramref name="endHz"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the chirp samples.</typeparam>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="durationSeconds">Chirp duration in seconds.</param>
    /// <param name="startHz">Frequency at the start of the chirp, in hertz.</param>
    /// <param name="endHz">Frequency at the end of the chirp, in hertz.</param>
    /// <returns>Chirp samples. The length is at least 2.</returns>
    public static T[] MakeLfmChirp<T>(T sampleRate, T durationSeconds, T startHz, T endHz)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = Math.Max(2, AnalysisSupport.ToInt(sampleRate * durationSeconds));
        var chirp = new T[n];
        T k = (endHz - startHz) / durationSeconds;
        for (int i = 0; i < n; i++)
        {
            T t = AnalysisSupport.Num<T>(i) / sampleRate;
            T phase = (T.Pi + T.Pi) * (startHz * t + AnalysisSupport.Num<T>(0.5) * k * t * t);
            chirp[i] = T.Cos(phase);
        }

        AnalysisSupport.ApplyWindow(chirp, WindowType.Hann);
        return chirp;
    }

    /// <summary>
    /// Computes the full correlation of a signal with a template.
    /// </summary>
    /// <param name="signal">Input signal.</param>
    /// <param name="template">Template to correlate with the signal.</param>
    /// <param name="context">Execution policy for the correlation. Null uses the ambient context.</param>
    /// <returns>Correlation sequence of length signal length plus template length minus one. An empty input returns an empty result.</returns>
    public static float[] Correlate(ReadOnlySpan<float> signal, ReadOnlySpan<float> template, ComputingContext? context = null)
        => Correlate<float>(signal, template, context);

    /// <summary>
    /// Computes the full correlation of a signal with a template.
    /// Float and double use the library cross-correlation. Other types use an FFT correlation, and a long signal uses overlap-save.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="signal">Input signal.</param>
    /// <param name="template">Template to correlate with the signal.</param>
    /// <param name="context">Execution policy for the correlation. Null uses the ambient context.</param>
    /// <returns>Correlation sequence of length signal length plus template length minus one. An empty input returns an empty result.</returns>
    public static T[] Correlate<T>(ReadOnlySpan<T> signal, ReadOnlySpan<T> template, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (signal.Length == 0 || template.Length == 0)
            return [];
        AnalysisSupport.RequireFft<T>();
        if (typeof(T) == typeof(float) || typeof(T) == typeof(double))
            return Operation.CrossCorrelate(signal.ToArray(), template.ToArray(), context);
        int outLen = signal.Length + template.Length - 1;
        if (outLen > (1 << 16) && signal.Length > template.Length * 4)
            return OverlapSave(signal, template, context);
        return CorrelateFull(signal, template, context);
    }

    /// <summary>
    /// Correlates a signal with a template and returns a sequence of the same length as the signal.
    /// The result is aligned so a match at the start of the signal appears at the origin.
    /// </summary>
    /// <param name="signal">Input signal.</param>
    /// <param name="template">Template to correlate with the signal.</param>
    /// <param name="context">Execution policy for the correlation. Null uses the ambient context.</param>
    /// <returns>Compressed sequence with the same length as <paramref name="signal"/>.</returns>
    public static float[] Compress(ReadOnlySpan<float> signal, ReadOnlySpan<float> template, ComputingContext? context = null)
        => Compress<float>(signal, template, context);

    /// <summary>
    /// Correlates a signal with a template and returns a sequence of the same length as the signal.
    /// The full correlation is shifted by the template length minus one, so a match at the start of the signal appears at the origin.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="signal">Input signal.</param>
    /// <param name="template">Template to correlate with the signal.</param>
    /// <param name="context">Execution policy for the correlation. Null uses the ambient context.</param>
    /// <returns>Compressed sequence with the same length as <paramref name="signal"/>.</returns>
    public static T[] Compress<T>(ReadOnlySpan<T> signal, ReadOnlySpan<T> template, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T[] full = Correlate(signal, template, context);
        var same = new T[signal.Length];
        int offset = Math.Max(0, template.Length - 1);
        for (int i = 0; i < same.Length && offset + i < full.Length; i++)
            same[i] = full[offset + i];
        return same;
    }

    static T[] CorrelateFull<T>(ReadOnlySpan<T> signal, ReadOnlySpan<T> template, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int outLen = signal.Length + template.Length - 1;
        int fftSize = Math.Max(2, outLen).NextPowerOf2;
        int bins = fftSize / 2 + 1;
        var a = new T[fftSize];
        var b = new T[fftSize];
        signal.CopyTo(a);
        for (int i = 0; i < template.Length; i++)
            b[i] = template[template.Length - 1 - i];

        var ar = new T[bins];
        var ai = new T[bins];
        var br = new T[bins];
        var bi = new T[bins];
        AnalysisSupport.RealDirect(a, ar, ai, context);
        AnalysisSupport.RealDirect(b, br, bi, context);
        for (int k = 0; k < bins; k++)
        {
            T re = ar[k] * br[k] - ai[k] * bi[k];
            T im = ar[k] * bi[k] + ai[k] * br[k];
            ar[k] = re;
            ai[k] = im;
        }

        var time = new T[fftSize];
        AnalysisSupport.RealInverseNorm(ar, ai, time, context);
        var output = new T[outLen];
        time.AsSpan(0, outLen).CopyTo(output);
        return output;
    }

    static T[] OverlapSave<T>(ReadOnlySpan<T> signal, ReadOnlySpan<T> template, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int m = template.Length;
        int block = Math.Max(m, 256);
        int fftSize = Math.Max(2, block + m - 1).NextPowerOf2;
        int hop = fftSize - m + 1;
        if (hop < 1)
            return CorrelateFull(signal, template, context);

        int outLen = signal.Length + m - 1;
        var output = new T[outLen];
        var reversed = new T[m];
        for (int i = 0; i < m; i++)
            reversed[i] = template[m - 1 - i];

        int bins = fftSize / 2 + 1;
        var br = new T[bins];
        var bi = new T[bins];
        var kernel = new T[fftSize];
        reversed.CopyTo(kernel, 0);
        AnalysisSupport.RealDirect(kernel, br, bi, context);

        var segment = new T[fftSize];
        for (int start = 0; start < signal.Length; start += hop)
        {
            Array.Clear(segment);
            int take = Math.Min(fftSize, signal.Length - start);
            for (int i = 0; i < take; i++)
                segment[i] = signal[start + i];
            var sr = new T[bins];
            var si = new T[bins];
            AnalysisSupport.RealDirect(segment, sr, si, context);
            for (int k = 0; k < bins; k++)
            {
                T re = sr[k] * br[k] - si[k] * bi[k];
                T im = sr[k] * bi[k] + si[k] * br[k];
                sr[k] = re;
                si[k] = im;
            }

            var time = new T[fftSize];
            AnalysisSupport.RealInverseNorm(sr, si, time, context);
            int valid = Math.Min(hop, outLen - start);
            for (int i = 0; i < valid; i++)
            {
                int src = i + m - 1;
                if (src < time.Length && start + i < outLen)
                    output[start + i] = time[src];
            }
        }

        return output;
    }
}
