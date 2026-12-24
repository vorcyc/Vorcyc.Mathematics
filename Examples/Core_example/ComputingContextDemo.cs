using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Dispatch;
using Vorcyc.Mathematics.Statistics;

namespace Core_example;

/// <summary>
/// 调度的四段演示，本身不计时。离开时恢复进入前的 Configure，并装回内置切分点。
/// UseParallel 只看调用里传入的长度线；装上的 profile 要靠内部的 Select 才能看见。
/// </summary>
internal static class ComputingContextDemo
{
    public static int Run()
    {
        var configured = ComputingContext.Resolve(null);
        try
        {
            Preferences();
            Resolution();
            Workers();
            Cuts();
            return 0;
        }
        finally
        {
            ComputingContext.Configure(configured);
            DispatchCuts.UseBuiltin();
        }
    }

    static void Preferences()
    {
        Console.WriteLine("--- 三条偏好 ---");
        const int below = 1024;
        const int above = 70_000;
        var small = Sequence(below);
        var large = Sequence(above);
        bool manyCores = Environment.ProcessorCount > 1;

        PrintDecision("短", below);
        PrintDecision("长", above);
        if (!manyCores)
            Console.WriteLine("处理器数为 1，PreferParallel 也不会开工。");

        float smallExpected = below * (below + 1) / 2f;
        float smallAuto = small.Sum(ComputingContext.Auto);
        float smallSerial = small.Sum(ComputingContext.PreferSimd);
        float smallParallel = small.Sum(ComputingContext.PreferParallel);
        float largeAuto = large.Sum(ComputingContext.Auto);
        float largeSerial = large.Sum(ComputingContext.PreferSimd);
        float largeParallel = large.Sum(ComputingContext.PreferParallel);
        // 1..70000 的 float 求和不满足结合律，三条路径不必逐位相同。
        float largeSpread = MathF.Max(largeAuto, MathF.Max(largeSerial, largeParallel))
            - MathF.Min(largeAuto, MathF.Min(largeSerial, largeParallel));
        Console.WriteLine($"短数组求和: Auto={smallAuto:F1}, Sequential={smallSerial:F1}, Parallel={smallParallel:F1}, 公式={smallExpected:F1}");
        Console.WriteLine($"长数组求和: Auto={largeAuto:F1}, Sequential={largeSerial:F1}, Parallel={largeParallel:F1}, 最大差={largeSpread:F1}");
    }

    static void PrintDecision(string label, int length)
    {
        bool auto = ComputingContextExecution.UseParallel(ComputingContext.Auto, length);
        bool serial = ComputingContextExecution.UseParallel(ComputingContext.PreferSimd, length);
        bool parallel = ComputingContextExecution.UseParallel(ComputingContext.PreferParallel, length);
        Console.WriteLine($"{label}数组 n={length}: Auto={auto}, PreferSimd={serial}, PreferParallel={parallel}");
    }

    static void Resolution()
    {
        Console.WriteLine();
        Console.WriteLine("--- 解析顺序：显式参数，然后作用域，然后 Configure ---");
        Span<float> data = Sequence(32);
        ComputingContext.Configure(ComputingContext.PreferSimd);

        float configured = data.Sum(context: null);
        Console.WriteLine($"Configure(PreferSimd) 且 context 为 null: {ComputingContext.Resolve(null).Preference}, Sum={configured:F1}");

        using (ComputingScope.Enter(ComputingContext.PreferParallel))
        {
            Console.WriteLine($"作用域 PreferParallel 盖过 Configure: {ComputingContext.Resolve(null).Preference}");
            float explicitWins = data.Sum(ComputingContext.PreferSimd);
            Console.WriteLine($"作用域内显式 PreferSimd: {ComputingContext.Resolve(ComputingContext.PreferSimd).Preference}, Sum={explicitWins:F1}");

            using (ComputingScope.Enter(ComputingContext.Create(DispatchPreference.PreferSimd)))
            {
                Console.WriteLine($"嵌套作用域用内层: {ComputingContext.Resolve(null).Preference}");
            }

            Console.WriteLine($"离开内层后仍是外层作用域: {ComputingContext.Resolve(null).Preference}");
            ComputingContext.Configure(ComputingContext.PreferSimd);
            Console.WriteLine($"作用域活动时 Configure 不改变它: {ComputingContext.Resolve(null).Preference}");
        }

        Console.WriteLine($"离开作用域后回到 Configure: {ComputingContext.Resolve(null).Preference}");
        ComputingContext.Configure(ComputingContext.Auto);
        Console.WriteLine($"装回 Auto: {ComputingContext.Resolve(null).Preference}");
    }

    static void Workers()
    {
        Console.WriteLine();
        Console.WriteLine("--- 线程上限 ---");
        var two = ComputingContext.Create(DispatchPreference.PreferParallel, new ParallelExecution(2));
        var one = ComputingContext.Create(DispatchPreference.PreferParallel, new ParallelExecution(1));
        int workersTwo = ComputingContextExecution.ParallelWorkerCount(two);
        int workersOne = ComputingContextExecution.ParallelWorkerCount(one);
        bool parallelTwo = ComputingContextExecution.UseParallel(two, 70_000);
        bool parallelOne = ComputingContextExecution.UseParallel(one, 70_000);
        Console.WriteLine($"PreferParallel + 上限 2: workers={workersTwo}, UseParallel={parallelTwo}");
        Console.WriteLine($"PreferParallel + 上限 1: workers={workersOne}, UseParallel={parallelOne}  (上限为 1 时不开工)");
    }

    static void Cuts()
    {
        Console.WriteLine();
        Console.WriteLine("--- 切分点 ---");
        Console.WriteLine($"内置 Reduction SIMD/并行: {DispatchCut.Reduction.SimdMin:N0} / {DispatchCut.Reduction.ParallelMin:N0}");
        Console.WriteLine($"内置 Transform SIMD/并行: {DispatchCut.Transform.SimdMin:N0} / {DispatchCut.Transform.ParallelMin:N0}");
        Console.WriteLine($"内置 Matrix  SIMD/并行: {DispatchCut.Matrix.SimdMin:N0} / {DispatchCut.Matrix.ParallelMin:N0}");

        const int medium = 4096;
        string before = Kernel(medium);
        var profile = DispatchProfile.FromEntries(new Dictionary<string, DispatchCut>
        {
            [DispatchKeys.StatsSum] = new DispatchCut(DispatchCut.Reduction.SimdMin, 2048),
        });
        DispatchCuts.UseProfile(profile);
        string after = Kernel(medium);
        DispatchCuts.UseBuiltin();
        string restored = Kernel(medium);
        Console.WriteLine($"stats.sum 在 n={medium}: 内置 {before}，并行线降到 2048 后 {after}，还原后 {restored}");
        Console.WriteLine("内置并行线是 65536，所以 4096 走串行；装上更低的 stats.sum 线后同一长度改走并行。");
    }

    /// <summary>Sum 在 Auto 下实际会选的核。公开的 UseParallel 不读 DispatchCuts。</summary>
    static string Kernel(int length)
    {
        CpuExecutionMode mode = ComputingContextExecution.Select(
            ComputingContext.Auto,
            length,
            simdAvailable: true,
            hasParallel: true,
            DispatchKeys.StatsSum,
            DispatchCut.Reduction);
        return mode == CpuExecutionMode.Parallel ? "并行" : "串行";
    }

    static float[] Sequence(int length)
    {
        var values = new float[length];
        for (int i = 0; i < length; i++)
            values[i] = i + 1;
        return values;
    }
}
