namespace Vulkan_example;

/// <summary>
/// 按公开入口拆开的 Vulkan 演示。没有计算设备时子命令返回 0。
/// SupportsDouble 为 false 时，double FFT 只打印该设备跑 float，仍返回 0。
/// </summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            string command = args.Length == 0 ? "overview" : args[0].ToLowerInvariant();
            return command switch
            {
                "overview" or "all" => RunAll(),
                "device" => DeviceDemo.Run(),
                "fft" => FftDemo.Run(),
                "ops" => OpsDemo.Run(),
                "spectral" => SpectralDemo.Run(),
                "fir" => FirDemo.Run(),
                "dct" => DctDemo.Run(),
                "estimate" => EstimateDemo.Run(),
                "features" => FeaturesDemo.Run(),
                "resample" => ResampleDemo.Run(),
                "help" or "-h" or "--help" => PrintHelp(),
                _ => Unknown(command),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    static int RunAll()
    {
        Console.WriteLine("=== Vorcyc.Mathematics.Extensions.Vulkan ===\n");
        DeviceDemo.Run();
        Console.WriteLine();
        FftDemo.Run();
        Console.WriteLine();
        OpsDemo.Run();
        Console.WriteLine();
        SpectralDemo.Run();
        Console.WriteLine();
        FirDemo.Run();
        Console.WriteLine();
        DctDemo.Run();
        Console.WriteLine();
        EstimateDemo.Run();
        Console.WriteLine();
        FeaturesDemo.Run();
        Console.WriteLine();
        ResampleDemo.Run();
        return 0;
    }

    static int PrintHelp()
    {
        Console.WriteLine("""
            Vorcyc.Mathematics — Vulkan 示例

            用法:
              dotnet run --project Examples/Vulkan_example
              dotnet run --project Examples/Vulkan_example -- <command>

            没有 Vulkan 1.2 计算设备时每条命令打印原因并以 0 退出。
            设备不支持 double 时，fft 里的双精度段打印后以 0 结束。

            命令:
              overview   依次运行全部（默认）
              device     设备信息与 float 缩放
              fft        float 正逆变换；支持时再跑 double
              ops        逐元素乘、复数乘、求和、分帧重叠相加
              spectral   幅度相位、Welch、卷积、MFCC
              fir        直接卷积与重叠保留
              dct        DCT-II 与 MDCT
              estimate   Goertzel、Hartley、短记录 PMTM
              features   LPC 与 chroma
              resample   16000 Hz 抽取到 8000 Hz
              help       显示本帮助
            """);
        return 0;
    }

    static int Unknown(string command)
    {
        Console.Error.WriteLine($"未知命令: {command}");
        PrintHelp();
        return 1;
    }
}
