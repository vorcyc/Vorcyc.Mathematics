using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace SignalProcessing_example;

/// <summary>
/// 用公开的 Resampler。采样率加倍后样本数加倍，时长和 440 Hz 主频应保持不变。
/// </summary>
internal static class ResampleDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 重采样 (Resampler, 8000 Hz → 16000 Hz) ---");

        const float sourceRate = 8000f;
        const float targetRate = 16000f;
        const float toneHz = 440f;
        const int length = 2048;
        var tone = new SignalFp32(length, sourceRate);
        tone.GenerateWave(WaveShape.Sine, toneHz, Behaviour.Replace);

        var resampled = new Resampler().Resample(tone, targetRate);
        float detected = resampled.TransformToFrequencyDomain().Frequency;
        double sourceSeconds = tone.Duration.TotalSeconds;
        double resampledSeconds = resampled.Duration.TotalSeconds;

        Console.WriteLine($"原长度 {tone.Length} @ {tone.SamplingRate:F0} Hz, 时长 {sourceSeconds:F4} s");
        Console.WriteLine($"新长度 {resampled.Length} @ {resampled.SamplingRate:F0} Hz, 时长 {resampledSeconds:F4} s");
        Console.WriteLine($"主频: {detected:F1} Hz  (期望 {toneHz:F0})");
        return 0;
    }
}
