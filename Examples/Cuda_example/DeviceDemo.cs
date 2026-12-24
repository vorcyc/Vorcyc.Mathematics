using Vorcyc.Mathematics.Extensions.Cuda;

namespace Cuda_example;

/// <summary>
/// 上传、缩放、下载走同一块设备缓冲。Half 和 BFloat16 只是存储，计算前加宽到 float。
/// 计算能力低于 8.0 时不做 BFloat16。长度用 Bulk，避免四个数看不出传输。
/// </summary>
internal static class DeviceDemo
{
    public static int Run()
    {
        Console.WriteLine("--- CUDA 设备与缓冲 ---");
        if (!Example.Ready("device"))
            return 0;

        Console.WriteLine(CudaDevice.Info);
        const int length = Example.Bulk;
        float[] host = new float[length];
        float[] expected = new float[length];
        for (int i = 0; i < length; i++)
        {
            host[i] = 1 + (i & 3);
            expected[i] = host[i] * 2f;
        }

        using var floatSource = new CudaBuffer<float>(length);
        using var floatDestination = new CudaBuffer<float>(length);
        floatSource.Upload(host);
        CudaOps.Scale(floatSource, floatDestination, 2f);
        var scaled = new float[length];
        floatDestination.Download(scaled);
        Console.WriteLine($"float 缩放 ×2，长度 {length:N0}");
        Example.Diff("float 缩放 ×2", scaled, expected);

        var narrow = new Half[length];
        var halfExpected = new float[length];
        for (int i = 0; i < length; i++)
        {
            narrow[i] = (Half)host[i];
            halfExpected[i] = host[i] * 2f;
        }

        using var halfSource = new CudaBuffer<Half>(length);
        using var halfDestination = new CudaBuffer<Half>(length);
        halfSource.Upload(narrow);
        CudaOps.Scale(halfSource, halfDestination, (Half)2);
        var halfScaled = new Half[length];
        halfDestination.Download(halfScaled);
        var halfFloat = new float[length];
        for (int i = 0; i < length; i++)
            halfFloat[i] = (float)halfScaled[i];
        Console.WriteLine($"Half 存储、float 计算，长度 {length:N0}，前四项 {halfFloat[0]:F0}, {halfFloat[1]:F0}, {halfFloat[2]:F0}, {halfFloat[3]:F0}");
        Example.Diff("Half ×2", halfFloat, halfExpected);

        int major = CudaDevice.Info?.ComputeMajor ?? 0;
        if (major < 8)
        {
            Console.WriteLine($"计算能力 {major}.x 低于 8.0，跳过 BFloat16。");
            return 0;
        }

        try
        {
            var values = new BFloat16[length];
            for (int i = 0; i < length; i++)
                values[i] = BFloat16.FromSingle(host[i]);
            using var bf16Source = new CudaBuffer<BFloat16>(length);
            using var bf16Destination = new CudaBuffer<BFloat16>(length);
            bf16Source.Upload(values);
            CudaOps.Scale(bf16Source, bf16Destination, BFloat16.FromSingle(2));
            var bf16Scaled = new BFloat16[length];
            bf16Destination.Download(bf16Scaled);
            var bf16Float = new float[length];
            for (int i = 0; i < length; i++)
                bf16Float[i] = bf16Scaled[i].ToSingle();
            Console.WriteLine($"BFloat16 ×2，长度 {length:N0}，前四项 {bf16Float[0]:F0}, {bf16Float[1]:F0}, {bf16Float[2]:F0}, {bf16Float[3]:F0}");
            Example.Diff("BFloat16 ×2", bf16Float, expected);
        }
        catch (CudaException ex)
        {
            Console.WriteLine($"BFloat16 跳过: {ex.Message}");
        }

        return 0;
    }
}
