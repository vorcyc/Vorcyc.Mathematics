using Vorcyc.Mathematics.Extensions.Cuda;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Cuda_example;

/// <summary>
/// 一次算几百帧 LPC。信号是几个正弦再加一点确定性扰动；纯正弦的高阶 LPC 系数会散掉，对照没有意义。
/// 打印绝对差和相对差。
/// </summary>
internal static class FeaturesDemo
{
    public static int Run()
    {
        Console.WriteLine("--- CUDA LPC ---");
        if (!Example.Ready("features"))
            return 0;

        const int rate = 16000;
        const int frame = 1024;
        const int hop = 512;
        const int order = 12;
        const int length = 1 << 18;
        // 纯正弦的高阶 LPC 系数会散到几千，所以用三个音加一点确定性扰动。
        float[] signal = Example.Voiced(length, frame);
        int frames = CudaFeatures.Frames(length, frame, hop);
        int width = order + 1;
        var gpu = new float[frames * width];
        using var input = new CudaBuffer<float>(length);
        using var output = new CudaBuffer<float>(gpu.Length);
        input.Upload(signal);
        CudaFeatures.Lpc(input, output, frame, hop, order, WindowType.Rectangular);
        output.Download(gpu);

        var cpu = new LpcExtractorFp32(new LpcOptions
        {
            SamplingRate = rate,
            FrameSize = frame,
            HopSize = hop,
            LpcOrder = order,
            Window = WindowType.Rectangular,
        }).ComputeFrom(signal);
        double lpcDiff = Example.MaxFrames(gpu, cpu, width);
        double lpcPeak = 0;
        foreach (float[] row in cpu)
        {
            foreach (float value in row)
                lpcPeak = Math.Max(lpcPeak, Math.Abs(value));
        }

        Console.WriteLine($"LPC {frames:N0} 帧，帧长 {frame}，阶 {order}: 最大差 {lpcDiff:E3}，相对 {lpcDiff / Math.Max(lpcPeak, 1):E3}");
        return 0;
    }
}
