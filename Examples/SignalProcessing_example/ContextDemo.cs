using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Dispatch;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace SignalProcessing_example;

/// <summary>
/// 同一段信号上比较 Auto、显式偏好、线程上限和作用域里的 RMS。切分点的装上与还原留在 Core 的 context。
/// 并行 MFCC 只核对帧数和第一帧的第一个系数。
/// </summary>
internal static class ContextDemo
{
    public static int Run()
    {
        Console.WriteLine("--- ComputingContext：同一段信号的 RMS ---");

        const int samplingRate = 16000;
        var signal = new SignalFp32(samplingRate, samplingRate);
        signal.GenerateWave(WaveShape.Sine, 440f, Behaviour.Replace);
        signal.GenerateWave(WaveShape.Sine, 880f, Behaviour.ElementWiseAdd);
        signal.NormalizeMax();

        float auto = signal.GetRms(ComputingContext.Auto);
        float sequential = signal.GetRms(ComputingContext.PreferSimd);
        float parallel = signal.GetRms(ComputingContext.PreferParallel);
        var capped = ComputingContext.Create(DispatchPreference.PreferParallel, new ParallelExecution(2));
        float cappedRms = signal.GetRms(capped);
        float scopedRms;
        using (ComputingScope.Enter(ComputingContext.PreferSimd))
        {
            scopedRms = signal.GetRms(context: null);
        }

        Console.WriteLine($"RMS Auto={auto:F6}, Sequential={sequential:F6}, Parallel={parallel:F6}");
        Console.WriteLine($"上限 2 个工作线程={cappedRms:F6}, 作用域 PreferSimd={scopedRms:F6}");
        Console.WriteLine($"六种路径数值一致: {Same(auto, sequential, parallel, cappedRms, scopedRms)}");

        var options = new MfccHtkOptions(
            samplingRate,
            featureCount: 13,
            frameDuration: 0.025f,
            lowFrequency: 80f,
            highFrequency: 7000f);
        var extractor = new MfccExtractorFp32(options);
        var serial = extractor.ComputeFrom(signal);
        var parallelFrames = extractor.ParallelComputeFrom(signal, parallelThreads: 0, context: ComputingContext.PreferParallel);
        Console.WriteLine($"并行 MFCC 帧数: serial={serial.Count}, parallel={parallelFrames.Count}");
        if (serial.Count > 0 && parallelFrames.Count > 0)
            Console.WriteLine($"第 0 帧 MFCC[0] 差: {MathF.Abs(serial[0][0] - parallelFrames[0][0]):E3}");

        return 0;
    }

    static bool Same(params float[] values)
    {
        for (int i = 1; i < values.Length; i++)
        {
            if (MathF.Abs(values[i] - values[0]) > 1e-5f)
                return false;
        }

        return true;
    }
}
