using Vorcyc.Mathematics.Extensions.Cuda;

namespace Cuda_example;

/// <summary>
/// 2^18 点从 8000 Hz 变到 16000 Hz。这个比例下输出长度仍是 2 的幂，实数 FFT 才能整段做。
/// 整数 bin 在采样率加倍后仍落在同一个 bin 号上。
/// </summary>
internal static class ResampleDemo
{
    public static int Run()
    {
        Console.WriteLine("--- CUDA 重采样 8000 Hz → 16000 Hz ---");
        if (!Example.Ready("resample"))
            return 0;

        const int length = Example.Bulk / 4;
        const int bin = 4096;
        const float sourceRate = 8000f;
        const float targetRate = 16000f;
        float[] tone = Example.Tone(length, bin, length);
        Console.WriteLine($"长度 {length:N0}，{sourceRate:F0} Hz → {targetRate:F0} Hz");
        int outputLength = CudaResampler.ResampleLength(length, sourceRate, targetRate);
        var output = new float[outputLength];
        using var resampleInput = new CudaBuffer<float>(length);
        using var resampleDestination = new CudaBuffer<float>(outputLength);
        resampleInput.Upload(tone);
        CudaResampler.Resample(resampleInput, resampleDestination, sourceRate, targetRate);
        resampleDestination.Download(output);

        int bins = outputLength / 2 + 1;
        var real = new float[bins];
        var imag = new float[bins];
        using var fftInput = new CudaBuffer<float>(outputLength);
        using var re = new CudaBuffer<float>(bins);
        using var im = new CudaBuffer<float>(bins);
        fftInput.Upload(output);
        CudaFft.RealForward(fftInput, re, im, outputLength, batch: 1);
        re.Download(real);
        im.Download(imag);

        int peak = Example.Peak(real, imag);
        float hertz = peak * targetRate / outputLength;
        Console.WriteLine($"输出长度 {outputLength}，时长 {outputLength / targetRate:F4} s，原时长 {length / sourceRate:F4} s");
        Console.WriteLine($"主频 {hertz:F1} Hz  (8000 Hz 上 bin {bin} 是 {bin * sourceRate / length:F1} Hz)");
        return 0;
    }
}
