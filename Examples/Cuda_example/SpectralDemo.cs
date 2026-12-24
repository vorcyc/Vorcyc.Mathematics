using Vorcyc.Mathematics.Extensions.Cuda;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Cuda_example;

/// <summary>
/// 幅度相位用矩形窗，跳长等于窗长，逆变换的前段对照原信号；谱图比输入多一帧尾，只比较前 length 点。
/// 卷积的核保持 128 点，CPU 直接卷积才不会比 GPU 路径慢一个数量级。MFCC 大约 8 秒，对照全部帧。
/// </summary>
internal static class SpectralDemo
{
    public static int Run()
    {
        Console.WriteLine("--- CUDA 频谱 ---");
        if (!Example.Ready("spectral"))
            return 0;

        const int length = Example.Bulk;
        const int window = 2048;
        const int hop = 2048;
        float[] tone = Example.Tone(length, 8, window);
        Console.WriteLine($"长度 {length:N0}，窗 {window}，跳长 {hop}");
        int frames = CudaSpectral.SpectrogramFrames(length, window, hop);
        int bins = window / 2 + 1;
        int cells = frames * bins;
        int inverseLength = CudaSpectral.InverseLength(frames, hop, window);
        var magnitude = new float[cells];
        var phase = new float[cells];
        var rebuilt = new float[inverseLength];
        using var phaseInput = new CudaBuffer<float>(length);
        using var mag = new CudaBuffer<float>(cells);
        using var ang = new CudaBuffer<float>(cells);
        using var phaseOutput = new CudaBuffer<float>(inverseLength);
        phaseInput.Upload(tone);
        CudaSpectral.MagnitudePhase(phaseInput, window, hop, WindowType.Rectangular, window, mag, ang);
        mag.Download(magnitude);
        ang.Download(phase);
        CudaSpectral.InverseMagnitudePhase(mag, ang, frames, window, hop, WindowType.Rectangular, window, phaseOutput);
        phaseOutput.Download(rebuilt);

        Example.Diff("幅度相位还原前段", rebuilt.AsSpan(0, length), tone);

        var welchGpu = new float[bins];
        using var welchInput = new CudaBuffer<float>(length);
        using var welchDestination = new CudaBuffer<float>(bins);
        welchInput.Upload(tone);
        CudaSpectral.Welch(welchInput, window, hop, WindowType.Hann, window, welchDestination);
        welchDestination.Download(welchGpu);

        var signal = SignalFp32.FromCopy(tone, 1);
        float[] welchCpu = Operation.Welch(signal, window, hop, WindowType.Hann, window);
        Example.Diff("Welch", welchGpu, welchCpu);

        float[] kernel = Example.Box(128);
        float[] head = tone.AsSpan(0, length / 4).ToArray();
        Console.WriteLine($"线性卷积 {head.Length:N0} × {kernel.Length}");
        var convolved = new float[head.Length + kernel.Length - 1];
        using var convolveA = new CudaBuffer<float>(head.Length);
        using var convolveB = new CudaBuffer<float>(kernel.Length);
        using var convolveOutput = new CudaBuffer<float>(convolved.Length);
        convolveA.Upload(head);
        convolveB.Upload(kernel);
        CudaSpectral.Convolve(convolveA, convolveB, convolveOutput);
        convolveOutput.Download(convolved);

        Example.Diff("线性卷积", convolved, Example.DirectConvolve(head, kernel));

        const int rate = 16000;
        const int frame = 512;
        const int mfccHop = 160;
        const int fft = 1024;
        const int coefficients = 13;
        float[] speech = Example.Tone(rate * 8, 20, fft);
        int mfccFrames = CudaSpectral.MfccFrames(speech.Length, frame, mfccHop);
        var mfcc = new float[mfccFrames * coefficients];
        using var mfccInput = new CudaBuffer<float>(speech.Length);
        using var mfccOutput = new CudaBuffer<float>(mfcc.Length);
        mfccInput.Upload(speech);
        CudaSpectral.Mfcc(mfccInput, mfccOutput, frame, mfccHop, fft, rate, filters: 24, coefficients);
        mfccOutput.Download(mfcc);

        var extractor = new MfccExtractorFp32(new MfccOptions
        {
            SamplingRate = rate,
            FrameSize = frame,
            HopSize = mfccHop,
            FeatureCount = coefficients,
            FilterBankSize = 24,
            FftSize = fft,
            LowFrequency = 0,
            HighFrequency = rate / 2f,
        });
        var cpuFrames = extractor.ComputeFrom(speech);
        Console.WriteLine($"MFCC {mfccFrames:N0} 帧 × {coefficients}: 最大差 {Example.MaxFrames(mfcc, cpuFrames, coefficients):E3}");
        return 0;
    }
}
