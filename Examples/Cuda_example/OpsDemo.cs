using Vorcyc.Mathematics.Extensions.Cuda;

namespace Cuda_example;

/// <summary>
/// 逐元素乘和求和用 Bulk 个 1 与 2。2^20 个 1 的 float 和正好是长度。
/// 分帧的窗是矩形、跳长等于帧长，重叠相加应当原样还原信号。
/// </summary>
internal static class OpsDemo
{
    public static int Run()
    {
        Console.WriteLine("--- CUDA 逐元素、求和、分帧 ---");
        if (!Example.Ready("ops"))
            return 0;

        const int length = Example.Bulk;
        float[] left = new float[length];
        float[] right = new float[length];
        float[] expected = new float[length];
        Array.Fill(left, 1f);
        Array.Fill(right, 2f);
        Array.Fill(expected, 2f);
        var product = new float[length];
        using var a = new CudaBuffer<float>(length);
        using var b = new CudaBuffer<float>(length);
        using var destination = new CudaBuffer<float>(length);
        a.Upload(left);
        b.Upload(right);
        CudaOps.Multiply(a, b, destination);
        destination.Download(product);
        float sum = CudaOps.Sum(a);
        Console.WriteLine($"长度 {length:N0}，Sum(1) = {sum:F0}  (期望 {length})");
        Example.Diff("逐元素乘", product, expected);

        const int frame = 1024;
        const int hop = 1024;
        int frames = length / frame;
        float[] signal = Example.Tone(length, 16, frame);
        float[] window = new float[frame];
        Array.Fill(window, 1f);
        var folded = new float[length];
        using var input = new CudaBuffer<float>(length);
        using var weights = new CudaBuffer<float>(frame);
        using var framed = new CudaBuffer<float>(frames * frame);
        using var output = new CudaBuffer<float>(length);
        input.Upload(signal);
        weights.Upload(window);
        CudaOps.Unfold(input, framed, weights, frame, hop, frames);
        CudaOps.OverlapAdd(framed, output, frame, hop, frames);
        output.Download(folded);
        Console.WriteLine($"分帧 {frames:N0} × {frame}，跳长 {hop}");
        Example.Diff("矩形窗分帧再重叠相加", folded, signal);
        return 0;
    }
}
