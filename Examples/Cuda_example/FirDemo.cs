using Vorcyc.Mathematics.Extensions.Cuda;

namespace Cuda_example;

/// <summary>
/// 26 万点信号、128 点滑动平均。直接卷积和重叠相加都对照同一份 CPU 全卷积。
/// 块 FFT 取 2048，能盖住核长。
/// </summary>
internal static class FirDemo
{
    public static int Run()
    {
        Console.WriteLine("--- CUDA FIR ---");
        if (!Example.Ready("fir"))
            return 0;

        const int length = Example.Bulk / 4;
        float[] signal = Example.Tone(length, 64, 1024);
        float[] kernel = Example.Box(128);
        Console.WriteLine($"信号 {signal.Length:N0}，核 {kernel.Length}，块 FFT 2048");
        float[] cpu = Example.DirectConvolve(signal, kernel);
        var direct = new float[cpu.Length];
        var blocked = new float[cpu.Length];
        using var directInput = new CudaBuffer<float>(signal.Length);
        using var kernelBuffer = new CudaBuffer<float>(kernel.Length);
        using var directOutput = new CudaBuffer<float>(direct.Length);
        directInput.Upload(signal);
        kernelBuffer.Upload(kernel);
        CudaFir.Direct(directInput, kernelBuffer, directOutput);
        directOutput.Download(direct);

        using var convolver = CudaBlockConvolver<float>.OverlapAdd(kernel, fftSize: 2048);
        using var blockInput = new CudaBuffer<float>(signal.Length);
        using var blockOutput = new CudaBuffer<float>(blocked.Length);
        blockInput.Upload(signal);
        convolver.Apply(blockInput, blockOutput);
        blockOutput.Download(blocked);

        Example.Diff("直接卷积", direct, cpu);
        Example.Diff("重叠相加", blocked, cpu);
        return 0;
    }
}
