using Vorcyc.Mathematics.Extensions.Vulkan;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vulkan_example;

/// <summary>
/// float 的复数、实数正逆变换对照 CPU。设备支持 double 时，同一段正弦再跑双精度实数 FFT。
/// </summary>
internal static class FftDemo
{
    public static int Run()
    {
        Console.WriteLine("--- Vulkan FFT ---");
        if (!Example.Ready("fft"))
            return 0;

        const int n = Example.Bulk;
        const int bin = 1024;
        float[] tone = Example.Tone(n, bin, n);
        var restored = new float[n];
        Console.WriteLine($"长度 {n:N0}，正弦在 bin {bin}");
        using var complexReal = new VulkanBuffer<float>(n);
        using var complexImag = new VulkanBuffer<float>(n);
        complexReal.Upload(tone);
        complexImag.Clear();
        VulkanFft.ComplexForward(complexReal, complexImag, n);
        VulkanFft.ComplexInverse(complexReal, complexImag, n);
        complexReal.Download(restored);

        Example.Diff("float 复数正逆还原", restored, tone);

        int bins = n / 2 + 1;
        var cpuReal = new float[bins];
        var cpuImag = new float[bins];
        new RealFftFp32(n).Direct(tone, cpuReal, cpuImag);
        var gpuReal = new float[bins];
        var gpuImag = new float[bins];
        using var realInput = new VulkanBuffer<float>(n);
        using var spectrumReal = new VulkanBuffer<float>(bins);
        using var spectrumImag = new VulkanBuffer<float>(bins);
        using var realOutput = new VulkanBuffer<float>(n);
        realInput.Upload(tone);
        VulkanFft.RealForward(realInput, spectrumReal, spectrumImag, n, batch: 1);
        spectrumReal.Download(gpuReal);
        spectrumImag.Download(gpuImag);
        VulkanFft.RealInverse(spectrumReal, spectrumImag, realOutput, n, batch: 1);
        realOutput.Download(restored);

        Console.WriteLine($"float 实数主频 bin: GPU {Example.Peak(gpuReal, gpuImag)}, CPU {Example.Peak(cpuReal, cpuImag)}  (期望 {bin})");
        Example.Diff("float 实数正逆还原", restored, tone);

        if (VulkanDevice.Info?.SupportsDouble != true)
        {
            Console.WriteLine("该设备只跑 float。");
            return 0;
        }

        double[] wide = Example.Tone64(n, bin, n);
        var wideRestored = new double[n];
        var wideReal = new double[bins];
        var wideImag = new double[bins];
        var cpuWideReal = new double[bins];
        var cpuWideImag = new double[bins];
        new RealFftFp64(n).Direct(wide, cpuWideReal, cpuWideImag);
        using var doubleInput = new VulkanBuffer<double>(n);
        using var doubleReal = new VulkanBuffer<double>(bins);
        using var doubleImag = new VulkanBuffer<double>(bins);
        using var doubleOutput = new VulkanBuffer<double>(n);
        doubleInput.Upload(wide);
        VulkanFft.RealForward(doubleInput, doubleReal, doubleImag, n, batch: 1);
        doubleReal.Download(wideReal);
        doubleImag.Download(wideImag);
        VulkanFft.RealInverse(doubleReal, doubleImag, doubleOutput, n, batch: 1);
        doubleOutput.Download(wideRestored);

        double error = 0;
        for (int i = 0; i < n; i++)
            error = Math.Max(error, Math.Abs(wideRestored[i] - wide[i]));
        int gpuBin = 0;
        int cpuBin = 0;
        double gpuBest = -1;
        double cpuBest = -1;
        for (int i = 0; i < bins; i++)
        {
            double gpuMag = wideReal[i] * wideReal[i] + wideImag[i] * wideImag[i];
            double cpuMag = cpuWideReal[i] * cpuWideReal[i] + cpuWideImag[i] * cpuWideImag[i];
            if (gpuMag > gpuBest)
            {
                gpuBest = gpuMag;
                gpuBin = i;
            }

            if (cpuMag > cpuBest)
            {
                cpuBest = cpuMag;
                cpuBin = i;
            }
        }

        Console.WriteLine($"double 实数主频 bin: GPU {gpuBin}, CPU {cpuBin}  (期望 {bin})，正逆还原最大差 {error:E3}");
        return 0;
    }
}
