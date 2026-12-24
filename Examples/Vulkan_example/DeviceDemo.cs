using Vorcyc.Mathematics.Extensions.Vulkan;

namespace Vulkan_example;

/// <summary>
/// 打印设备和 SupportsDouble，再对 Bulk 长度的 float 缓冲做一次缩放。
/// </summary>
internal static class DeviceDemo
{
    public static int Run()
    {
        Console.WriteLine("--- Vulkan 设备与缓冲 ---");
        if (!Example.Ready("device"))
            return 0;

        VulkanDeviceInfo info = VulkanDevice.Info!;
        Console.WriteLine(info);
        Console.WriteLine($"合格设备 {VulkanDevice.EligibleCount}，SupportsDouble={info.SupportsDouble}");

        const int length = Example.Bulk;
        float[] host = new float[length];
        float[] expected = new float[length];
        for (int i = 0; i < length; i++)
        {
            host[i] = 1 + (i & 3);
            expected[i] = host[i] * 2f;
        }

        var scaled = new float[length];
        using var source = new VulkanBuffer<float>(length);
        using var destination = new VulkanBuffer<float>(length);
        source.Upload(host);
        VulkanOps.Scale(source, destination, 2);
        destination.Download(scaled);
        Console.WriteLine($"Scale ×2，长度 {length:N0}");
        Example.Diff("Scale ×2", scaled, expected);
        return 0;
    }
}
