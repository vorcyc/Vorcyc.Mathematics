namespace Core_example;

/// <summary>
/// overview 跑除 benchmark 以外的全部命令。benchmark 大约一分钟，必须显式指定。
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
                "overview" or "all" => RunOverview(),
                "matrix" => MatrixDemo.Run(),
                "statistics" => StatisticsDemo.Run(),
                "vector" => VectorDemo.Run(),
                "context" => ComputingContextDemo.Run(),
                "vmath" => VMathDemo.Run(),
                "graph" => GraphDemo.Run(),
                "numerics" => NumericsDemo.Run(),
                "benchmark" => BenchmarkDemo.Run(),
                "help" or "-h" or "--help" => PrintHelp(),
                _ => UnknownCommand(command),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    static int RunOverview()
    {
        Console.WriteLine("=== Vorcyc.Mathematics — Core / LinearAlgebra / Statistics 示例 ===\n");
        int code = 0;
        code |= MatrixDemo.Run();
        Console.WriteLine();
        code |= StatisticsDemo.Run();
        Console.WriteLine();
        code |= VectorDemo.Run();
        Console.WriteLine();
        code |= VMathDemo.Run();
        Console.WriteLine();
        code |= GraphDemo.Run();
        Console.WriteLine();
        code |= NumericsDemo.Run();
        Console.WriteLine();
        code |= ComputingContextDemo.Run();
        return code;
    }

    static int PrintHelp()
    {
        Console.WriteLine("""
            Vorcyc.Mathematics — Core 示例

            用法:
              dotnet run --project Examples/Core_example
              dotnet run --project Examples/Core_example -- <command>

            命令:
              overview     依次运行除 benchmark 以外的演示（默认）
              matrix       矩阵乘法与 3×3 线性方程组
              statistics   Span 统计、标准差和 Pearson 相关
              vector       VectorSpan 点积、范数、Axpy
              vmath        常数、Sinc、Erfc、角度换算
              graph        最短路、最小生成树、PageRank
              numerics     复数乘法与凸包面积
              context      调度偏好、解析顺序、线程上限、切分点
              benchmark    DispatchBenchmark 整机测速（约一分钟，不在 overview 里）
              help         显示本帮助
            """);
        return 0;
    }

    static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"未知命令: {command}");
        PrintHelp();
        return 1;
    }
}
