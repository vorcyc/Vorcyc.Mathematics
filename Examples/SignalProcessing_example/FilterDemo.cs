using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Butterworth;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace SignalProcessing_example;

/// <summary>
/// 低通先看含噪 200 Hz 的高频能量是否掉下去。
/// 通带是否留住音调不看峰值频率：瞬态会把峰值拉到很低的 bin。
/// 第二段用干净的 200 Hz 加 2000 Hz，直接比较这两个 bin 的幅度。
/// </summary>
internal static class FilterDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 数字滤波 (Butterworth LowPass + FilterOnline) ---");

        const float rate = 8000f;
        const int length = 2048;
        const float toneHz = 200f;

        var clean = new SignalFp32(length, rate);
        clean.GenerateWave(WaveShape.Sine, toneHz, Behaviour.Replace);

        var noisy = clean.Clone();
        var rng = new Random(7);
        var samples = noisy.Samples;
        for (var i = 0; i < noisy.Length; i++)
        {
            samples[i] += (rng.NextSingle() - 0.5f) * 0.35f;
        }

        noisy.NotifySamplesModified();

        float cutoffNorm = 400f / rate;
        var lowPass = new LowPassFilterFp32(cutoffNorm, order: 4);
        var filtered = lowPass.FilterOnline(noisy);

        float rmsBefore = Rms(noisy);
        float rmsAfter = Rms(filtered);
        float highBandBefore = HighBandEnergy(noisy, rate);
        float highBandAfter = HighBandEnergy(filtered, rate);

        Console.WriteLine($"含噪信号 RMS: {rmsBefore:F4} → 滤波后: {rmsAfter:F4}");
        Console.WriteLine($"高频能量比 (>{toneHz * 2:F0} Hz): {highBandBefore:F4} → {highBandAfter:F4}");

        var twoTone = new SignalFp32(length, rate);
        twoTone.GenerateWave(WaveShape.Sine, toneHz, Behaviour.Replace);
        twoTone.GenerateWave(WaveShape.Sine, 2000f, Behaviour.ElementWiseAdd);
        var passed = new BandPassFilterFp32(100f / rate, 400f / rate, order: 2).FilterOnline(twoTone);
        var blocked = new HighPassFilterFp32(1000f / rate, order: 4).FilterOnline(twoTone);
        Console.WriteLine($"双音 200 Hz / 2000 Hz 幅度: {Bin(twoTone, toneHz):F1} / {Bin(twoTone, 2000f):F1}");
        Console.WriteLine($"带通 100–400 Hz 后: {Bin(passed, toneHz):F1} / {Bin(passed, 2000f):F1}  (200 Hz 留在通带)");
        Console.WriteLine($"高通 1000 Hz 后: {Bin(blocked, toneHz):F1} / {Bin(blocked, 2000f):F1}  (200 Hz 离开通带)");
        return 0;
    }

    static float Bin(SignalFp32 signal, float hertz)
    {
        var spectrum = signal.TransformToFrequencyDomain();
        return spectrum.Magnitudes[spectrum.FrequencyToIndex(hertz)];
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

    static float HighBandEnergy(SignalFp32 signal, float rate)
    {
        var spectrum = signal.TransformToFrequencyDomain();
        var mags = spectrum.Magnitudes;
        float resolution = spectrum.Resolution;
        double total = 0;
        double high = 0;
        for (var i = 0; i < mags.Length; i++)
        {
            double e = mags[i] * mags[i];
            total += e;
            if (i * resolution > 500f)
            {
                high += e;
            }
        }

        return total < 1e-12 ? 0f : (float)(high / total);
    }
}
