namespace Cuda_example;

/// <summary>
/// 按公开入口拆开的 CUDA 演示。数据留在 CudaBuffer 里算完再下载。
/// 没有 nvcuda.dll 时子命令返回 0，overview 因此也能以 0 结束。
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
                "resample" => ResampleDemo.Run(),
                "features" => FeaturesDemo.Run(),
                "linear" => LinearDemo.Run(),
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
        Console.WriteLine("=== Vorcyc.Mathematics.Extensions.Cuda ===\n");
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
        ResampleDemo.Run();
        Console.WriteLine();
        FeaturesDemo.Run();
        Console.WriteLine();
        LinearDemo.Run();
        return 0;
    }

    static int PrintHelp()
    {
        Console.WriteLine("""
            Vorcyc.Mathematics — CUDA 示例

            用法:
              dotnet run --project Examples/Cuda_example
              dotnet run --project Examples/Cuda_example -- <command>

            没有 NVIDIA 驱动时每条命令打印原因并以 0 退出。ComputingContext 不参与这些调用。

            命令:
              overview   依次运行全部（默认）
              device     设备信息、float 缓冲缩放、Half 存储
              fft        复数与实数正逆变换
              ops        逐元素乘、求和、分帧重叠相加
              spectral   幅度相位、Welch、卷积、MFCC
              fir        直接卷积与重叠相加
              dct        DCT-II 与 MDCT
              resample   8000 Hz 到 16000 Hz
              features   一帧 LPC
              linear     矩阵乘、转置、LU 求解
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
