using Vorcyc.Mathematics.Extensions.Vulkan;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vulkan_example;

/// <summary>
/// 与 CUDA 频谱同一组长度：矩形窗往返、Welch、128 点核的卷积，以及约 8 秒语音的 MFCC。
/// </summary>
internal static class SpectralDemo
{
    public static int Run()
    {
        Console.WriteLine("--- Vulkan 频谱 ---");
        if (!Example.Ready("spectral"))
            return 0;

        const int length = Example.Bulk;
        const int window = 2048;
        const int hop = 2048;
        float[] tone = Example.Tone(length, 8, window);
        Console.WriteLine($"长度 {length:N0}，窗 {window}，跳长 {hop}");
        int frames = VulkanSpectral.SpectrogramFrames(length, window, hop);
        int bins = window / 2 + 1;
        int cells = frames * bins;
        int inverseLength = VulkanSpectral.InverseLength(frames, hop, window);
        var rebuilt = new float[inverseLength];
        using var phaseInput = new VulkanBuffer<float>(length);
        using var magnitude = new VulkanBuffer<float>(cells);
        using var phase = new VulkanBuffer<float>(cells);
        using var phaseOutput = new VulkanBuffer<float>(inverseLength);
        phaseInput.Upload(tone);
        VulkanSpectral.MagnitudePhase(phaseInput, window, hop, WindowType.Rectangular, window, magnitude, phase);
        VulkanSpectral.InverseMagnitudePhase(magnitude, phase, frames, window, hop, WindowType.Rectangular, window, phaseOutput);
        phaseOutput.Download(rebuilt);

        Example.Diff("幅度相位还原前段", rebuilt.AsSpan(0, length), tone);

        var welchGpu = new float[bins];
        using var welchInput = new VulkanBuffer<float>(length);
        using var welchDestination = new VulkanBuffer<float>(bins);
        welchInput.Upload(tone);
        VulkanSpectral.Welch(welchInput, window, hop, WindowType.Hann, window, welchDestination);
        welchDestination.Download(welchGpu);

        Example.Diff("Welch", welchGpu, Operation.Welch(SignalFp32.FromCopy(tone, 1), window, hop, WindowType.Hann, window));

        float[] kernel = Example.Box(128);
        float[] head = tone.AsSpan(0, length / 4).ToArray();
        Console.WriteLine($"线性卷积 {head.Length:N0} × {kernel.Length}");
        var convolved = new float[head.Length + kernel.Length - 1];
        using var convolveA = new VulkanBuffer<float>(head.Length);
        using var convolveB = new VulkanBuffer<float>(kernel.Length);
        using var convolveOutput = new VulkanBuffer<float>(convolved.Length);
        convolveA.Upload(head);
        convolveB.Upload(kernel);
        VulkanSpectral.Convolve(convolveA, convolveB, convolveOutput);
        convolveOutput.Download(convolved);

        Example.Diff("线性卷积", convolved, Example.DirectConvolve(head, kernel));

        const int rate = 16000;
        const int frame = 512;
        const int mfccHop = 160;
        const int fft = 1024;
        const int coefficients = 13;
        float[] speech = Example.Tone(rate * 8, 20, fft);
        int mfccFrames = VulkanSpectral.MfccFrames(speech.Length, frame, mfccHop);
        var mfcc = new float[mfccFrames * coefficients];
        using var mfccInput = new VulkanBuffer<float>(speech.Length);
        using var mfccOutput = new VulkanBuffer<float>(mfcc.Length);
        mfccInput.Upload(speech);
        VulkanSpectral.Mfcc(mfccInput, mfccOutput, frame, mfccHop, fft, rate, filters: 24, coefficients);
        mfccOutput.Download(mfcc);

        var framesCpu = new MfccExtractorFp32(new MfccOptions
        {
            SamplingRate = rate,
            FrameSize = frame,
            HopSize = mfccHop,
            FeatureCount = coefficients,
            FilterBankSize = 24,
            FftSize = fft,
            LowFrequency = 0,
            HighFrequency = rate / 2f,
        }).ComputeFrom(speech);
        Console.WriteLine($"MFCC {mfccFrames:N0} 帧 × {coefficients}: 最大差 {Example.MaxFrames(mfcc, framesCpu, coefficients):E3}");
        return 0;
    }
}
