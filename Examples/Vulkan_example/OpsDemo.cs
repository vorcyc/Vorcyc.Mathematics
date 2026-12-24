using Vorcyc.Mathematics.Extensions.Vulkan;

namespace Vulkan_example;

/// <summary>
/// 与 CUDA 的逐元素、求和、分帧相同，另加一段批量复数乘：(3+4i)(1+2i) = −5+10i。
/// </summary>
internal static class OpsDemo
{
    public static int Run()
    {
        Console.WriteLine("--- Vulkan 逐元素与分帧 ---");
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
        using var a = new VulkanBuffer<float>(length);
        using var b = new VulkanBuffer<float>(length);
        using var destination = new VulkanBuffer<float>(length);
        a.Upload(left);
        b.Upload(right);
        VulkanOps.Multiply(a, b, destination);
        destination.Download(product);
        Console.WriteLine($"长度 {length:N0}，Sum(1) = {VulkanOps.Sum(a):F0}  (期望 {length})");
        Example.Diff("逐元素乘", product, expected);

        var realIn = new float[length];
        var imagIn = new float[length];
        var realRight = new float[length];
        var imagRight = new float[length];
        Array.Fill(realIn, 3f);
        Array.Fill(imagIn, 4f);
        Array.Fill(realRight, 1f);
        Array.Fill(imagRight, 2f);
        var real = new float[length];
        var imag = new float[length];
        using var ar = new VulkanBuffer<float>(length);
        using var ai = new VulkanBuffer<float>(length);
        using var br = new VulkanBuffer<float>(length);
        using var bi = new VulkanBuffer<float>(length);
        using var cr = new VulkanBuffer<float>(length);
        using var ci = new VulkanBuffer<float>(length);
        ar.Upload(realIn);
        ai.Upload(imagIn);
        br.Upload(realRight);
        bi.Upload(imagRight);
        VulkanOps.ComplexMultiply(ar, ai, br, bi, cr, ci);
        cr.Download(real);
        ci.Download(imag);
        double complexError = 0;
        for (int i = 0; i < length; i++)
            complexError = Math.Max(complexError, Math.Max(Math.Abs(real[i] + 5f), Math.Abs(imag[i] - 10f)));
        Console.WriteLine($"(3+4i)(1+2i) × {length:N0}: 最大差 {complexError:E3}  (期望 -5+10i)");

        const int frame = 1024;
        const int hop = 1024;
        int frames = length / frame;
        float[] signal = Example.Tone(length, 16, frame);
        float[] window = new float[frame];
        Array.Fill(window, 1f);
        var folded = new float[length];
        using var input = new VulkanBuffer<float>(length);
        using var weights = new VulkanBuffer<float>(frame);
        using var framed = new VulkanBuffer<float>(frames * frame);
        using var output = new VulkanBuffer<float>(length);
        input.Upload(signal);
        weights.Upload(window);
        VulkanOps.Unfold(input, framed, weights, frameLength: frame, hop: hop, frameCount: frames);
        VulkanOps.OverlapAdd(framed, output, frameLength: frame, hop: hop, frameCount: frames);
        output.Download(folded);
        Console.WriteLine($"分帧 {frames:N0} × {frame}，跳长 {hop}");
        Example.Diff("矩形窗分帧再重叠相加", folded, signal);
        return 0;
    }
}
