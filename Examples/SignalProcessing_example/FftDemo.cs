using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace SignalProcessing_example;

/// <summary>
/// 440 Hz 不一定落在 bin 中心。旁边几个 bin 的幅度，以及 Hamming 和矩形窗的主瓣，用来看窗的泄漏。
/// Hamming 主瓣更宽，相邻 bin 相对主瓣的比值通常更大。
/// </summary>
internal static class FftDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 频域分析 (TransformToFrequencyDomain) ---");

        const float rate = 8000f;
        const float targetHz = 440f;
        const int length = 4096;

        var tone = new SignalFp32(length, rate);
        tone.GenerateWave(WaveShape.Sine, targetHz, Behaviour.Replace);

        var spectrum = tone.TransformToFrequencyDomain(context: null, WindowType.Hamming);
        float detected = spectrum.Frequency;

        Console.WriteLine($"目标频率: {targetHz:F1} Hz");
        Console.WriteLine($"FFT 检测主频: {detected:F1} Hz");
        Console.WriteLine($"频谱质心: {spectrum.Centroid:F1} Hz");
        Console.WriteLine($"频率分辨率: {spectrum.Resolution:F2} Hz/bin");
        PrintNearbyBins(spectrum, targetHz);

        var rectangular = tone.TransformToFrequencyDomain(context: null, WindowType.Rectangular);
        int peak = spectrum.FrequencyToIndex(targetHz);
        float hammingMain = spectrum.Magnitudes[peak];
        float rectangularMain = rectangular.Magnitudes[peak];
        float hammingSide = Neighbor(spectrum.Magnitudes, peak);
        float rectangularSide = Neighbor(rectangular.Magnitudes, peak);
        Console.WriteLine($"主瓣 bin {peak}: Hamming {hammingMain:F1}, 矩形窗 {rectangularMain:F1}");
        Console.WriteLine($"相邻 bin 相对主瓣: Hamming {hammingSide / MathF.Max(hammingMain, 1e-6f):F3}, 矩形窗 {rectangularSide / MathF.Max(rectangularMain, 1e-6f):F3}");

        Console.WriteLine();
        Console.WriteLine("--- ComputingContext / ComputingScope ---");

        float explicitSimd = tone.TransformToFrequencyDomain(ComputingContext.PreferSimd, WindowType.Hamming).Frequency;
        Console.WriteLine($"显式 SIMD FFT 主频: {explicitSimd:F1} Hz");

        using (ComputingScope.Enter(ComputingContext.PreferParallel))
        {
            var scopedTone = new SignalFp32(length, rate);
            scopedTone.GenerateWave(WaveShape.Sine, targetHz, Behaviour.Replace);
            float scopedFreq = scopedTone.TransformToFrequencyDomain(context: null, WindowType.Hamming).Frequency;
            Console.WriteLine($"Scope Parallel FFT 主频: {scopedFreq:F1} Hz");
        }

        return 0;
    }

    static void PrintNearbyBins(FrequencyDomainFp32 spectrum, float targetHz)
    {
        int center = spectrum.FrequencyToIndex(targetHz);
        int first = Math.Max(0, center - 2);
        int last = Math.Min(spectrum.Magnitudes.Length - 1, center + 2);
        Console.Write("目标附近幅度:");
        for (int bin = first; bin <= last; bin++)
            Console.Write($"  {spectrum.IndexToFrequency(bin):F0} Hz={spectrum.Magnitudes[bin]:F1}");
        Console.WriteLine();
    }

    static float Neighbor(float[] magnitudes, int peak)
    {
        float left = peak > 0 ? magnitudes[peak - 1] : 0;
        float right = peak + 1 < magnitudes.Length ? magnitudes[peak + 1] : 0;
        return MathF.Max(left, right);
    }
}
