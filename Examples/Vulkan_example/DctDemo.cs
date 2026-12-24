using Vorcyc.Mathematics.Extensions.Vulkan;
using Vorcyc.Mathematics.SignalProcessing.Transforms;

namespace Vulkan_example;

/// <summary>
/// 与 CUDA 的 DCT-II / MDCT 同一长度，同样对照余弦矩阵实现，读相对差。
/// </summary>
internal static class DctDemo
{
    public static int Run()
    {
        Console.WriteLine("--- Vulkan DCT / MDCT ---");
        if (!Example.Ready("dct"))
            return 0;

        // 余弦矩阵是 n×n，4096 大约一百多 MB；再加大，CPU 对照本身就不可用。
        const int n = 1 << 12;
        float[] input = Example.Tone(n, 3, n);
        var gpu = new float[n];
        var cpu = new float[n];
        Console.WriteLine($"DCT-II 长度 {n:N0}");
        var dct = new Dct2Fp32(n);
        dct.Direct(input, cpu);
        using var dctSource = new VulkanBuffer<float>(n);
        using var dctDestination = new VulkanBuffer<float>(n);
        dctSource.Upload(input);
        VulkanDct.Dct2(dctSource, dctDestination, n);
        dctDestination.Download(gpu);

        Example.Diff("DCT-II", gpu, cpu);
        var inverseCpu = new float[n];
        var inverseGpu = new float[n];
        dct.Inverse(cpu, inverseCpu);
        using var idctSource = new VulkanBuffer<float>(n);
        using var idctDestination = new VulkanBuffer<float>(n);
        idctSource.Upload(gpu);
        VulkanDct.Idct2(idctSource, idctDestination, n);
        idctDestination.Download(inverseGpu);

        Example.Diff("DCT-II 逆变换", inverseGpu, inverseCpu);

        const int half = 1 << 11;
        float[] block = Example.Tone(half * 2, 2, half * 2);
        var mdctGpu = new float[half];
        var mdctCpu = new float[half];
        Console.WriteLine($"MDCT 读 {block.Length:N0}，写 {half:N0}");
        var mdct = new MdctFp32(half);
        mdct.Direct(block, mdctCpu);
        using var mdctSource = new VulkanBuffer<float>(block.Length);
        using var mdctDestination = new VulkanBuffer<float>(half);
        mdctSource.Upload(block);
        VulkanDct.Mdct(mdctSource, mdctDestination, half);
        mdctDestination.Download(mdctGpu);

        Example.Diff("MDCT", mdctGpu, mdctCpu);
        var backGpu = new float[block.Length];
        var backCpu = new float[block.Length];
        mdct.Inverse(mdctCpu, backCpu);
        using var imdctSource = new VulkanBuffer<float>(half);
        using var imdctDestination = new VulkanBuffer<float>(block.Length);
        imdctSource.Upload(mdctCpu);
        VulkanDct.Imdct(imdctSource, imdctDestination, half);
        imdctDestination.Download(backGpu);

        Example.Diff("逆 MDCT", backGpu, backCpu);
        return 0;
    }
}
