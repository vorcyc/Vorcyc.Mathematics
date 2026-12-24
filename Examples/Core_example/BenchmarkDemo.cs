using Vorcyc.Mathematics.Dispatch;

namespace Core_example;

/// <summary>
/// 单独的 benchmark 命令，不进默认 overview。Run 只给报告，不安装切分点，也不改 Configure。
/// 建议线为 int.MaxValue 时表示该核没有稳定领先，打印成「不建议」。可安装时本示例会装上再还原。
/// </summary>
internal static class BenchmarkDemo
{
    public static int Run()
    {
        Console.WriteLine("--- DispatchBenchmark ---");
        Console.WriteLine("测量标量、SIMD 和并行核，并给出建议切分点。Run 本身不安装切分点，也不改 Configure。");

        DispatchCut before = DispatchCuts.Resolve(DispatchKeys.FftComplex, DispatchCut.Transform);
        DispatchPreference preference = ComputingContext.Resolve(null).Preference;
        Console.WriteLine($"调用前 fft.complex: SIMD {before.SimdMin:N0}, 并行 {FormatLine(before.ParallelMin)}");
        Console.WriteLine($"调用前 Configure: {preference}");

        DispatchBenchmarkReport report = DispatchBenchmark.Run();

        DispatchCut after = DispatchCuts.Resolve(DispatchKeys.FftComplex, DispatchCut.Transform);
        DispatchPreference preferenceAfter = ComputingContext.Resolve(null).Preference;
        bool unchanged = after == before && preferenceAfter == preference;
        Console.WriteLine($"调用后 fft.complex 未变: {unchanged} ({after.SimdMin:N0}, {FormatLine(after.ParallelMin)})");
        Console.WriteLine($"调用后 Configure 未变: {preferenceAfter}");
        if (!unchanged)
            return 1;

        Console.WriteLine($"行数 {report.Rows.Count}, CanInstall={report.CanInstall}");
        foreach (DispatchBenchmarkRow row in report.Rows)
        {
            Console.WriteLine(
                $"{row.Key,-24} {row.Precision,-6} complete={row.Complete,-5} SIMD {FormatLine(row.SuggestedSimdMin),10}  并行 {FormatLine(row.SuggestedParallelMin),10}");
        }

        if (!report.CanInstall)
        {
            Console.WriteLine("报告缺计时列，不安装。");
            return 0;
        }

        try
        {
            DispatchCuts.UseProfile(report.Profile);
            if (!report.Profile.Entries.TryGetValue(DispatchKeys.FftComplex, out DispatchCut suggested))
            {
                Console.WriteLine("报告里没有 fft.complex，保持内置切分点。");
                return 0;
            }

            DispatchCut installed = DispatchCuts.Resolve(DispatchKeys.FftComplex, DispatchCut.Transform);
            Console.WriteLine($"已安装 fft.complex: SIMD {FormatLine(installed.SimdMin)}, 并行 {FormatLine(installed.ParallelMin)}");
            Console.WriteLine($"与报告建议一致: {installed == suggested}");
            return installed == suggested ? 0 : 1;
        }
        finally
        {
            DispatchCuts.UseBuiltin();
            DispatchCut restored = DispatchCuts.Resolve(DispatchKeys.FftComplex, DispatchCut.Transform);
            Console.WriteLine($"还原内置 fft.complex: SIMD {restored.SimdMin:N0}, 并行 {FormatLine(restored.ParallelMin)}，一致={restored == before}");
        }
    }

    static string FormatLine(int line) => line == int.MaxValue ? "不建议" : line.ToString("N0");
}
