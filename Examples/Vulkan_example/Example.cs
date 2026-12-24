using Vorcyc.Mathematics.Extensions.Vulkan;

namespace Vulkan_example;

/// <summary>
/// 没有 Vulkan 1.2 计算设备时各命令打印原因并返回 0。Bulk 与 CUDA 示例相同，是 2^20。
/// </summary>
internal static class Example
{
    /// <summary>1,048,576。全 1 的 float 求和在这个长度上仍然精确。</summary>
    public const int Bulk = 1 << 20;

    public static bool Ready(string command)
    {
        if (VulkanDevice.IsAvailable)
            return true;
        Console.WriteLine($"{command}: 跳过，{VulkanDevice.UnavailableReason ?? "没有 Vulkan 1.2 计算设备"}");
        return false;
    }

    public static bool Wide(string command)
    {
        if (!Ready(command))
            return false;
        if (VulkanDevice.Info?.SupportsDouble == true)
            return true;
        Console.WriteLine($"{command}: 该设备只跑 float。");
        return false;
    }

    /// <summary>
    /// 三个整数周期的正弦，再加一点由下标决定的扰动。纯正弦的高阶 LPC 会病态，这段信号用来做 LPC 对照。
    /// </summary>
    public static float[] Voiced(int length, int period)
    {
        var values = new float[length];
        for (int i = 0; i < length; i++)
        {
            float t = i / (float)period;
            values[i] = 0.55f * MathF.Sin(2 * MathF.PI * 3 * t)
                + 0.28f * MathF.Sin(2 * MathF.PI * 7 * t)
                + 0.12f * MathF.Sin(2 * MathF.PI * 13 * t)
                + 0.05f * (((i * 17) % 11) - 5) / 11f;
        }

        return values;
    }

    public static float[] Tone(int length, int bin, int fftSize)
    {
        var values = new float[length];
        for (int i = 0; i < length; i++)
            values[i] = MathF.Sin(2 * MathF.PI * bin * i / fftSize);
        return values;
    }

    public static double[] Tone64(int length, int bin, int fftSize)
    {
        var values = new double[length];
        for (int i = 0; i < length; i++)
            values[i] = Math.Sin(2 * Math.PI * bin * i / fftSize);
        return values;
    }

    public static double MaxAbs(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        int count = Math.Min(left.Length, right.Length);
        double max = 0;
        for (int i = 0; i < count; i++)
            max = Math.Max(max, Math.Abs(left[i] - right[i]));
        return max;
    }

    /// <summary>
    /// 峰值超过 1 且确实有差时，再打印相对差。DCT、Chroma 这类系数很大，只看绝对差会误判。
    /// </summary>
    public static void Diff(string name, ReadOnlySpan<float> gpu, ReadOnlySpan<float> cpu)
    {
        double diff = MaxAbs(gpu, cpu);
        double peak = 0;
        int count = Math.Min(gpu.Length, cpu.Length);
        for (int i = 0; i < count; i++)
            peak = Math.Max(peak, Math.Max(Math.Abs(gpu[i]), Math.Abs(cpu[i])));
        if (peak > 1 && diff > 0)
            Console.WriteLine($"{name}: 最大差 {diff:E3}，相对 {diff / peak:E3}");
        else
            Console.WriteLine($"{name}: 最大差 {diff:E3}");
    }

    public static double MaxFrames(ReadOnlySpan<float> packed, List<float[]> frames, int width)
    {
        double max = 0;
        int count = Math.Min(frames.Count, packed.Length / width);
        for (int i = 0; i < count; i++)
            max = Math.Max(max, MaxAbs(packed.Slice(i * width, width), frames[i]));
        return max;
    }

    /// <summary>滑动平均核，系数和为 1，直流增益是 1。</summary>
    public static float[] Box(int length)
    {
        var kernel = new float[length];
        Array.Fill(kernel, 1f / length);
        return kernel;
    }

    public static int Peak(ReadOnlySpan<float> real, ReadOnlySpan<float> imag)
    {
        int best = 0;
        float bestValue = -1;
        int count = Math.Min(real.Length, imag.Length);
        for (int i = 0; i < count; i++)
        {
            float magnitude = real[i] * real[i] + imag[i] * imag[i];
            if (magnitude > bestValue)
            {
                bestValue = magnitude;
                best = i;
            }
        }

        return best;
    }

    public static int Peak(ReadOnlySpan<float> values)
    {
        int best = 0;
        float bestValue = float.NegativeInfinity;
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] > bestValue)
            {
                bestValue = values[i];
                best = i;
            }
        }

        return best;
    }

    public static float[] DirectConvolve(ReadOnlySpan<float> signal, ReadOnlySpan<float> kernel)
    {
        var output = new float[signal.Length + kernel.Length - 1];
        for (int i = 0; i < signal.Length; i++)
        {
            for (int k = 0; k < kernel.Length; k++)
                output[i + k] += signal[i] * kernel[k];
        }

        return output;
    }
}
