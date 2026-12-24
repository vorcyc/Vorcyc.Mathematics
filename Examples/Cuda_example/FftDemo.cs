using Vorcyc.Mathematics.Extensions.Cuda;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Cuda_example;

/// <summary>
/// 长度是 2 的幂，正弦的周期数是整数 bin，主频应当正好落在那个 bin。
/// 复数和实数都做正变换再逆变换，逆变换结果直接对照原信号。
/// </summary>
internal static class FftDemo
{
    public static int Run()
    {
        Console.WriteLine("--- CUDA FFT ---");
        if (!Example.Ready("fft"))
            return 0;

        const int n = Example.Bulk;
        const int bin = 1024;
        float[] tone = Example.Tone(n, bin, n);
        var restored = new float[n];
        Console.WriteLine($"长度 {n:N0}，正弦在 bin {bin}");

        using var complexReal = new CudaBuffer<float>(n);
        using var complexImag = new CudaBuffer<float>(n);
        complexReal.Upload(tone);
        complexImag.Clear();
        CudaFft.ComplexForward(complexReal, complexImag, n);
        CudaFft.ComplexInverse(complexReal, complexImag, n);
        complexReal.Download(restored);
        Example.Diff("复数正逆还原", restored, tone);

        int bins = n / 2 + 1;
        var cpuReal = new float[bins];
        var cpuImag = new float[bins];
        new RealFftFp32(n).Direct(tone, cpuReal, cpuImag);
        var gpuReal = new float[bins];
        var gpuImag = new float[bins];
        using var realInput = new CudaBuffer<float>(n);
        using var spectrumReal = new CudaBuffer<float>(bins);
        using var spectrumImag = new CudaBuffer<float>(bins);
        using var realOutput = new CudaBuffer<float>(n);
        realInput.Upload(tone);
        CudaFft.RealForward(realInput, spectrumReal, spectrumImag, n, batch: 1);
        spectrumReal.Download(gpuReal);
        spectrumImag.Download(gpuImag);
        CudaFft.RealInverse(spectrumReal, spectrumImag, realOutput, n, batch: 1);
        realOutput.Download(restored);

        Console.WriteLine($"实数主频 bin: GPU {Example.Peak(gpuReal, gpuImag)}, CPU {Example.Peak(cpuReal, cpuImag)}  (期望 {bin})");
        Example.Diff("实数正逆还原", restored, tone);
        return 0;
    }
}
