using Vorcyc.Mathematics.SignalProcessing.Effects;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace SignalProcessing_example;

/// <summary>
/// 颤音改变幅度，所以干声和湿声的 RMS 不同，峰峰值比大于 1。
/// 后面再接软削波，看下一级把 RMS 压低多少。
/// </summary>
internal static class EffectDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 音效处理 (TremoloEffectFp32) ---");

        const float rate = 44100f;
        const int length = (int)(rate * 0.5f);

        var dry = new SignalFp32(length, rate);
        dry.GenerateWave(WaveShape.Sine, 440f, Behaviour.Replace);

        var wet = dry.Clone();
        var tremolo = new TremoloEffectFp32((int)rate)
        {
            Depth = 0.6f,
            Frequency = 5f,
            Index = 0.8f
        };

        tremolo.Apply(wet);

        float dryRms = Rms(dry);
        float wetRms = Rms(wet);
        float modulationDepth = PeakToPeak(wet) / MathF.Max(PeakToPeak(dry), 1e-6f);

        Console.WriteLine($"Dry RMS: {dryRms:F4}, Tremolo RMS: {wetRms:F4}");
        Console.WriteLine($"峰峰值调制比: {modulationDepth:F3} (Tremolo 应引入幅度起伏)");

        var distorted = wet.Clone();
        var distortion = new DistortionEffectFp32(DistortionMode.SoftClipping, inputGain: 6f, outputGain: -6f);
        distortion.Apply(distorted);
        Console.WriteLine($"再接 SoftClipping 后 RMS: {Rms(distorted):F4}");
        return 0;
    }

    static float Rms(SignalFp32 signal)
    {
        double sum = 0;
        var span = signal.Samples;
        for (var i = 0; i < signal.Length; i++)
        {
            sum += span[i] * span[i];
        }

        return MathF.Sqrt((float)(sum / signal.Length));
    }

    static float PeakToPeak(SignalFp32 signal)
    {
        float min = float.MaxValue;
        float max = float.MinValue;
        var span = signal.Samples;
        for (var i = 0; i < signal.Length; i++)
        {
            min = MathF.Min(min, span[i]);
            max = MathF.Max(max, span[i]);
        }

        return max - min;
    }
}
