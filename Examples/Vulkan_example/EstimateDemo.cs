using Vorcyc.Mathematics.Extensions.Vulkan;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Transforms;

namespace Vulkan_example;

/// <summary>
/// Goertzel 的 float 递推到一百万点时会和 CPU 分开，所以记录停在 16,384，但每个 bin 都算。
/// 整数 bin 上的正弦大约是 −i·N/2。Hartley 走 FFT，可以用 Bulk。
/// PMTM 的窗保持 1024：整段 16,384 的 DPSS 太贵；记录本身仍有 26 万点。
/// </summary>
internal static class EstimateDemo
{
    public static int Run()
    {
        Console.WriteLine("--- Vulkan Goertzel / Hartley / PMTM ---");
        if (!Example.Ready("estimate"))
            return 0;

        // float 递推到 2^20 时 GPU 和 CPU 会分开，这里只用 16384。
        const int n = 1 << 14;
        const int bin = 64;
        float[] tone = Example.Tone(n, bin, n);
        var real = new float[n];
        var imag = new float[n];
        Console.WriteLine($"Goertzel 记录 {n:N0}，每个 bin 一条递推");
        using var goertzelInput = new VulkanBuffer<float>(n);
        using var goertzelReal = new VulkanBuffer<float>(n);
        using var goertzelImag = new VulkanBuffer<float>(n);
        goertzelInput.Upload(tone);
        VulkanSpectral.Goertzel(goertzelInput, goertzelReal, goertzelImag, n);
        goertzelReal.Download(real);
        goertzelImag.Download(imag);

        ComplexFp32 cpu = new GoertzelFp32(n).Direct(tone, bin);
        Console.WriteLine($"Goertzel bin {bin}: GPU {real[bin]:F3}{imag[bin]:+0.000;-0.000}i，CPU {cpu.Real:F3}{cpu.Imaginary:+0.000;-0.000}i");

        const int hartleyLength = Example.Bulk;
        float[] hartleyTone = Example.Tone(hartleyLength, 1024, hartleyLength);
        Console.WriteLine($"Hartley 长度 {hartleyLength:N0}");
        var hartley = new float[hartleyLength];
        var restored = new float[hartleyLength];
        using var hartleyInput = new VulkanBuffer<float>(hartleyLength);
        using var hartleyForward = new VulkanBuffer<float>(hartleyLength);
        using var hartleyInverse = new VulkanBuffer<float>(hartleyLength);
        hartleyInput.Upload(hartleyTone);
        VulkanSpectral.Hartley(hartleyInput, hartleyForward, hartleyLength);
        VulkanSpectral.HartleyInverseNorm(hartleyForward, hartleyInverse, hartleyLength);
        hartleyForward.Download(hartley);
        hartleyInverse.Download(restored);

        Example.Diff("Hartley 正逆还原", restored, hartleyTone);

        const int record = 1 << 18;
        // 窗长等于整段记录时 DPSS 极慢，窗固定 1024。
        const int window = 1024;
        const int hop = 512;
        const int recordBin = 32;
        const int rate = 8000;
        float[] recordTone = Example.Tone(record, recordBin, window);
        int frames = (record - window) / hop + 1;
        Console.WriteLine($"PMTM 记录 {record:N0}，窗 {window}，{frames:N0} 帧");
        var gpuSpectrum = new float[window / 2 + 1];
        using var pmtmInput = new VulkanBuffer<float>(record);
        using var pmtmSpectrum = new VulkanBuffer<float>(gpuSpectrum.Length);
        pmtmInput.Upload(recordTone);
        VulkanSpectral.Pmtm(pmtmInput, pmtmSpectrum, windowSize: window, hopSize: hop, fftSize: window, samplingRate: rate);
        pmtmSpectrum.Download(gpuSpectrum);

        float[] cpuSpectrum = Operation.Pmtm(
            SignalFp32.FromCopy(recordTone, rate),
            windowSize: window,
            hopSize: hop,
            fftSize: window,
            samplingRate: rate);
        Console.WriteLine($"PMTM 主峰 bin: GPU {Example.Peak(gpuSpectrum)}, CPU {Example.Peak(cpuSpectrum)}  (正弦在 bin {recordBin})");
        return 0;
    }
}
