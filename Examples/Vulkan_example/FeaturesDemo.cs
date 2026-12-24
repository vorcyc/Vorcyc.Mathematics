using Vorcyc.Mathematics.Extensions.Vulkan;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vulkan_example;

/// <summary>
/// LPC 与 CUDA 同一段信号。Chroma 来自未归一化功率谱，数值可以到 10⁶，要看相对差。
/// </summary>
internal static class FeaturesDemo
{
    public static int Run()
    {
        Console.WriteLine("--- Vulkan LPC / Chroma ---");
        if (!Example.Ready("features"))
            return 0;

        const int rate = 16000;
        const int frame = 1024;
        const int hop = 512;
        const int order = 12;
        const int length = 1 << 18;
        // 纯正弦的高阶 LPC 系数会散到几千，所以用三个音加一点确定性扰动。
        float[] signal = Example.Voiced(length, frame);
        int frames = VulkanFeatures.Frames(length, frame, hop);
        int width = order + 1;
        var lpc = new float[frames * width];
        using var lpcInput = new VulkanBuffer<float>(length);
        using var lpcOutput = new VulkanBuffer<float>(lpc.Length);
        lpcInput.Upload(signal);
        VulkanFeatures.Lpc(lpcInput, lpcOutput, frame, hop, order, WindowType.Rectangular);
        lpcOutput.Download(lpc);

        var lpcCpu = new LpcExtractorFp32(new LpcOptions
        {
            SamplingRate = rate,
            FrameSize = frame,
            HopSize = hop,
            LpcOrder = order,
            Window = WindowType.Rectangular,
        }).ComputeFrom(signal);
        double lpcDiff = Example.MaxFrames(lpc, lpcCpu, width);
        double lpcPeak = 0;
        foreach (float[] row in lpcCpu)
        {
            foreach (float value in row)
                lpcPeak = Math.Max(lpcPeak, Math.Abs(value));
        }

        Console.WriteLine($"LPC {frames:N0} 帧，帧长 {frame}，阶 {order}: 最大差 {lpcDiff:E3}，相对 {lpcDiff / Math.Max(lpcPeak, 1):E3}");

        const int fft = 4096;
        const int chromaHop = 2048;
        const int chromaCount = 12;
        // 色度来自未归一化功率谱，绝对差可以到个位数，相对差才有意义。
        float[] chord = Example.Tone(length, 128, fft);
        int chromaFrames = VulkanFeatures.Frames(length, fft, chromaHop);
        var chroma = new float[chromaFrames * chromaCount];
        using var chromaInput = new VulkanBuffer<float>(length);
        using var chromaOutput = new VulkanBuffer<float>(chroma.Length);
        chromaInput.Upload(chord);
        VulkanFeatures.Chroma(chromaInput, chromaOutput, fft, chromaHop, fft, rate, chromaCount, WindowType.Hann);
        chromaOutput.Download(chroma);

        var chromaCpu = new ChromaExtractorFp32(new ChromaOptions
        {
            SamplingRate = rate,
            FrameSize = fft,
            HopSize = chromaHop,
            FftSize = fft,
            FeatureCount = chromaCount,
            Window = WindowType.Hann,
        }).ComputeFrom(chord);
        double chromaDiff = Example.MaxFrames(chroma, chromaCpu, chromaCount);
        double chromaPeak = 0;
        foreach (float[] row in chromaCpu)
        {
            foreach (float value in row)
                chromaPeak = Math.Max(chromaPeak, Math.Abs(value));
        }

        Console.WriteLine($"Chroma {chromaFrames:N0} 帧，FFT {fft}: 最大差 {chromaDiff:E3}，相对 {chromaDiff / Math.Max(chromaPeak, 1):E3}");
        return 0;
    }
}
