using Vorcyc.Mathematics.Extensions.Vulkan;

namespace Vulkan_example;

/// <summary>
/// 直接卷积对照 CPU。重叠保留再对照这份 GPU 直接卷积，两条 GPU 路径应当一致。
/// </summary>
internal static class FirDemo
{
    public static int Run()
    {
        Console.WriteLine("--- Vulkan FIR ---");
        if (!Example.Ready("fir"))
            return 0;

        const int length = Example.Bulk / 4;
        float[] signal = Example.Tone(length, 64, 1024);
        float[] kernel = Example.Box(128);
        Console.WriteLine($"信号 {signal.Length:N0}，核 {kernel.Length}，块 FFT 2048");
        float[] cpu = Example.DirectConvolve(signal, kernel);
        var direct = new float[cpu.Length];
        var saved = new float[cpu.Length];
        using var directInput = new VulkanBuffer<float>(signal.Length);
        using var kernelBuffer = new VulkanBuffer<float>(kernel.Length);
        using var directOutput = new VulkanBuffer<float>(direct.Length);
        directInput.Upload(signal);
        kernelBuffer.Upload(kernel);
        VulkanFir.Direct(directInput, kernelBuffer, directOutput);
        directOutput.Download(direct);

        using var convolver = VulkanFir.OverlapSave(kernel, fftSize: 2048);
        using var blockInput = new VulkanBuffer<float>(signal.Length);
        using var blockOutput = new VulkanBuffer<float>(saved.Length);
        blockInput.Upload(signal);
        convolver.Apply(blockInput, blockOutput);
        blockOutput.Download(saved);

        Example.Diff("直接卷积", direct, cpu);
        Example.Diff("重叠保留", saved, direct);
        return 0;
    }
}
