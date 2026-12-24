using Vorcyc.Mathematics.Extensions.Vulkan;

namespace Vulkan_example;

/// <summary>
/// 抽取输出含低通尾，长度不是 2 的幂。主频只对最长的 2 的幂前缀做实数 FFT。
/// </summary>
internal static class ResampleDemo
{
    public static int Run()
    {
        Console.WriteLine("--- Vulkan 抽取 16000 Hz → 8000 Hz ---");
        if (!Example.Ready("resample"))
            return 0;

        const int length = Example.Bulk / 4;
        const float sourceRate = 16000f;
        const int bin = 2048;
        float[] tone = Example.Tone(length, bin, length);
        Console.WriteLine($"长度 {length:N0}，{sourceRate:F0} Hz 按 2 抽取");
        int outputLength = VulkanResampler.DecimateLength(length, factor: 2);
        var output = new float[outputLength];
        using var resampleInput = new VulkanBuffer<float>(length);
        using var resampleDestination = new VulkanBuffer<float>(outputLength);
        resampleInput.Upload(tone);
        VulkanResampler.Decimate(resampleInput, resampleDestination, factor: 2);
        resampleDestination.Download(output);

        // 抽取长度带低通尾，不是 2 的幂。只对最长的 2 的幂前缀做 FFT。
        int fft = 1;
        while ((fft << 1) <= outputLength)
            fft <<= 1;
        int bins = fft / 2 + 1;
        var real = new float[bins];
        var imag = new float[bins];
        using var fftInput = new VulkanBuffer<float>(fft);
        using var re = new VulkanBuffer<float>(bins);
        using var im = new VulkanBuffer<float>(bins);
        fftInput.Upload(output.AsSpan(0, fft));
        VulkanFft.RealForward(fftInput, re, im, fft, batch: 1);
        re.Download(real);
        im.Download(imag);

        int peak = Example.Peak(real, imag);
        float sourceHz = bin * sourceRate / length;
        float detected = peak * (sourceRate / 2) / fft;
        Console.WriteLine($"输出长度 {outputLength}，其中多出来的样本是抽取前低通的尾部。");
        Console.WriteLine($"主频 {detected:F1} Hz  (原 {sourceHz:F1} Hz，仍在)");
        return 0;
    }
}
