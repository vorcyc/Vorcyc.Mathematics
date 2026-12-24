using Vorcyc.Mathematics.Extensions.Cuda;
using Vorcyc.Mathematics.SignalProcessing.Transforms;

namespace Cuda_example;

/// <summary>
/// 2 的幂走 GPU 的 FFT 实现。CPU 对照用余弦矩阵，所以长度停在 4096，矩阵还能放进内存。
/// 系数随长度变大，绝对差会到 10⁻¹，要看打印出来的相对差。未归一化的逆变换不是恒等变换，逆变换对照的是 CPU 逆变换。
/// </summary>
internal static class DctDemo
{
    public static int Run()
    {
        Console.WriteLine("--- CUDA DCT / MDCT ---");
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
        using var dctSource = new CudaBuffer<float>(n);
        using var dctDestination = new CudaBuffer<float>(n);
        dctSource.Upload(input);
        CudaDct.Dct2(dctSource, dctDestination, n);
        dctDestination.Download(gpu);

        Example.Diff("DCT-II", gpu, cpu);
        var inverseCpu = new float[n];
        var inverseGpu = new float[n];
        dct.Inverse(cpu, inverseCpu);
        using var idctSource = new CudaBuffer<float>(n);
        using var idctDestination = new CudaBuffer<float>(n);
        idctSource.Upload(gpu);
        CudaDct.Idct2(idctSource, idctDestination, n);
        idctDestination.Download(inverseGpu);

        Example.Diff("DCT-II 逆变换", inverseGpu, inverseCpu);

        const int half = 1 << 11;
        float[] block = Example.Tone(half * 2, 2, half * 2);
        var mdctGpu = new float[half];
        var mdctCpu = new float[half];
        Console.WriteLine($"MDCT 读 {block.Length:N0}，写 {half:N0}");
        var mdct = new MdctFp32(half);
        mdct.Direct(block, mdctCpu);
        using var mdctSource = new CudaBuffer<float>(block.Length);
        using var mdctDestination = new CudaBuffer<float>(half);
        mdctSource.Upload(block);
        CudaDct.Mdct(mdctSource, mdctDestination, half);
        mdctDestination.Download(mdctGpu);

        Example.Diff("MDCT", mdctGpu, mdctCpu);
        var backGpu = new float[block.Length];
        var backCpu = new float[block.Length];
        mdct.Inverse(mdctCpu, backCpu);
        using var imdctSource = new CudaBuffer<float>(half);
        using var imdctDestination = new CudaBuffer<float>(block.Length);
        imdctSource.Upload(mdctGpu);
        CudaDct.Imdct(imdctSource, imdctDestination, half);
        imdctDestination.Download(backGpu);

        Example.Diff("逆 MDCT", backGpu, backCpu);
        return 0;
    }
}
