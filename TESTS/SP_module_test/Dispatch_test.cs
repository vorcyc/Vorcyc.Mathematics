using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.DeepLearning;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Windowing;
using Vorcyc.Mathematics.Statistics;

namespace SP_module_test;

/// <summary>
/// ComputingContext 分发决策、切点，以及标量 / SIMD / 并行三核数值。
/// 完整尺寸阶梯在 <see cref="Benchmark"/>，不进入默认套件。
/// </summary>
internal static class Dispatch_test
{
    static readonly int[] KernelLengths = [100, 1024, 4096, 65536, 100_000];
    static readonly int[] FftLengths = [1024, 8192, 16384, 32768];

    public static void Go()
    {
        Console.WriteLine($"Dispatch_test processors={Environment.ProcessorCount}");
        var configured = ComputingContext.Configured;
        try
        {
            Decisions();
            Kernels();
            Console.WriteLine("Dispatch_test OK");
        }
        finally
        {
            DispatchCuts.UseBuiltin();
            ComputingContext.Configure(configured);
            if (ComputingContextExecution.InParallelRegion)
                ComputingContextExecution.ExitParallelRegion();
        }
    }

    public static void Benchmark()
    {
        Console.WriteLine($"DispatchBenchmark processors={Environment.ProcessorCount}");
        var configured = ComputingContext.Configured;
        DispatchCuts.UseBuiltin();
        var before = DispatchCuts.Resolve(DispatchKeys.FftComplex, DispatchCut.Transform);
        if (before != DispatchCut.Transform)
            throw new Exception($"fft.complex was not builtin before Run: {before}");

        DispatchBenchmarkReport report;
        try
        {
            Console.WriteLine("DispatchBenchmark.Run starting");
            report = DispatchBenchmark.Run();
        }
        finally
        {
            ComputingContext.Configure(configured);
        }

        var after = DispatchCuts.Resolve(DispatchKeys.FftComplex, DispatchCut.Transform);
        if (after != before)
            throw new Exception($"DispatchBenchmark.Run changed fft.complex from {before} to {after}");
        if (!ReferenceEquals(ComputingContext.Configured, configured))
            throw new Exception("DispatchBenchmark.Run changed Configure");

        CheckBenchmark(report);

        bool many = Environment.ProcessorCount > 1;
        if (report.CanInstall != many)
            throw new Exception($"CanInstall={report.CanInstall}, processors={Environment.ProcessorCount}");

        if (report.CanInstall)
        {
            try
            {
                DispatchCuts.UseProfile(report.Profile);
                if (!report.Profile.Installable)
                    throw new Exception("installable report returned a profile that is not installable");
            }
            finally
            {
                DispatchCuts.UseBuiltin();
            }

            var restored = DispatchCuts.Resolve(DispatchKeys.FftComplex, DispatchCut.Transform);
            if (restored != DispatchCut.Transform)
                throw new Exception($"UseBuiltin left fft.complex at {restored}");
            if (ComputingContextExecution.UseParallel(ComputingContext.Auto, 100))
                throw new Exception("UseBuiltin did not restore the reduction parallel line");
        }
        else
        {
            bool rejected = false;
            try
            {
                DispatchCuts.UseProfile(report.Profile);
            }
            catch (ArgumentException)
            {
                rejected = true;
            }

            if (!rejected)
                throw new Exception("a report with an invalid parallel column was installed");
        }

        Console.WriteLine(
            $"DISPATCH_BENCH processors={Environment.ProcessorCount} canInstall={report.CanInstall} rows={report.Rows.Count} runInstalledProfile=false");
        foreach (var row in report.Rows)
        {
            int max = row.Points.Count == 0 ? 0 : row.Points.Max(point => point.Size);
            Console.WriteLine(
                $"BENCH {row.Key} {row.Precision} simd={FormatLine(row.SuggestedSimdMin)} parallel={FormatLine(row.SuggestedParallelMin)} complete={row.Complete} points={row.Points.Count} maxSize={max}");
        }

        Console.WriteLine("DispatchBenchmark OK");
    }

    static void Decisions()
    {
        bool many = Environment.ProcessorCount > 1;
        bool hardware = Vector.IsHardwareAccelerated;

        var sequentialCap = ComputingContext.Create(DispatchPreference.PreferSimd, new ParallelExecution(64));
        Expect(!ComputingContextExecution.UseParallel(sequentialCap, 1_000_000), "PreferSimd at 1e6 stayed serial");
        Expect(!ComputingContextExecution.UseParallel(ComputingContext.Scalar, 1_000_000), "Scalar at 1e6 stayed serial");
        Expect(
            ComputingContextExecution.Select(ComputingContext.Scalar, 1_000_000, hardware, true, DispatchKeys.VectorDot, DispatchCut.Reduction) == CpuExecutionMode.Normal,
            "Scalar Select stays on the scalar kernel");
        Expect(
            ComputingContextExecution.Select(ComputingContext.PreferSimd, 1_000_000, hardware, true, DispatchKeys.VectorDot, DispatchCut.Reduction) != CpuExecutionMode.Parallel,
            "PreferSimd Select stayed off the parallel kernel");
        Expect(!ComputingContextExecution.SimdFits(1_000_000, DispatchKeys.VectorDot, DispatchCut.Reduction, ComputingContext.Scalar), "Scalar SimdFits is false");
        Expect(ReferenceEquals(SampleKernels.Nested(ComputingContext.Scalar, outerParallel: true), ComputingContext.Scalar), "nested Scalar stays Scalar");
        var mode = ComputingContextExecution.Select(
            sequentialCap, 1_000_000, hardware, true, DispatchKeys.FftComplex, DispatchCut.Transform);
        Expect(mode != CpuExecutionMode.Parallel, "PreferSimd Select stayed off the parallel kernel");

        foreach (var context in new[] { ComputingContext.Auto, ComputingContext.PreferSimd, ComputingContext.PreferParallel })
        {
            Expect(!ComputingContextExecution.UseParallel(context, 0), $"{context.Preference} count 0");
            Expect(!ComputingContextExecution.UseParallel(context, 1), $"{context.Preference} count 1");
            var small = ComputingContextExecution.Select(
                context, 1, hardware, true, DispatchKeys.VectorDot, DispatchCut.Reduction);
            Expect(small != CpuExecutionMode.Parallel, $"{context.Preference} Select count 1");
        }

        Expect(
            ComputingContextExecution.UseParallel(ComputingContext.PreferParallel, 10, 65_536) == many,
            "PreferParallel below the line follows the worker count");
        var prefer = ComputingContextExecution.Select(
            ComputingContext.PreferParallel, 10, hardware, true, DispatchKeys.VectorDot, DispatchCut.Reduction);
        Expect(prefer == CpuExecutionMode.Parallel == many, "PreferParallel Select at size 10");

        var noParallel = ComputingContextExecution.Select(
            ComputingContext.PreferParallel, 1_000_000, hardware, false, DispatchKeys.VectorDot, DispatchCut.Reduction);
        Expect(noParallel != CpuExecutionMode.Parallel, "missing parallel kernel stays serial");

        ComputingContextExecution.EnterParallelRegion();
        try
        {
            Expect(!ComputingContextExecution.UseParallel(ComputingContext.PreferParallel, 1_000_000), "in-region UseParallel");
            var nested = ComputingContextExecution.Select(
                ComputingContext.PreferParallel, 1_000_000, hardware, true, DispatchKeys.FftComplex, DispatchCut.Transform);
            Expect(nested != CpuExecutionMode.Parallel, "in-region Select");
        }
        finally
        {
            ComputingContextExecution.ExitParallelRegion();
        }

        Expect(FftMode(ComputingContext.Auto, 8192, DispatchKeys.FftComplex) == SerialMode(8192, DispatchCut.Transform), "complex 8192");
        Expect(FftMode(ComputingContext.Auto, 16384, DispatchKeys.FftComplex) == (many ? CpuExecutionMode.Parallel : SerialMode(16384, DispatchCut.Transform)), "complex 16384");
        Expect(FftMode(ComputingContext.Auto, 8192, DispatchKeys.FftReal) == SerialMode(8192, DispatchCut.Transform), "real 8192 uses the full length");
        Expect(FftMode(ComputingContext.Auto, 16384, DispatchKeys.FftReal) == (many ? CpuExecutionMode.Parallel : SerialMode(16384, DispatchCut.Transform)), "real 16384 uses the full length");

        var cap1 = ComputingContext.Create(DispatchPreference.PreferParallel, new ParallelExecution(1));
        var autoCap1 = ComputingContext.Create(DispatchPreference.Auto, new ParallelExecution(1));
        Expect(!ComputingContextExecution.UseParallel(cap1, 1_000_000), "worker cap 1 PreferParallel");
        Expect(!ComputingContextExecution.UseParallel(autoCap1, 1_000_000), "worker cap 1 Auto");
        Expect(
            ComputingContextExecution.Select(cap1, 1_000_000, hardware, true, DispatchKeys.FftComplex, DispatchCut.Transform) != CpuExecutionMode.Parallel,
            "worker cap 1 Select");

        ExpectOriginal(ComputingContext.PreferSimd, "PreferSimd");
        ExpectOriginal(cap1, "PreferParallel cap 1");
        if (many)
            ExpectAggregate(ComputingContext.PreferParallel, "PreferParallel");
        else
            ExpectOriginal(ComputingContext.PreferParallel, "PreferParallel one processor");

        var process = ComputingContext.Create(DispatchPreference.PreferParallel, new ParallelExecution(8));
        var scoped = ComputingContext.Create(DispatchPreference.PreferSimd, new ParallelExecution(2));
        ComputingContext.Configure(process);
        using (ComputingScope.Enter(scoped))
        {
            Expect(ReferenceEquals(ComputingContext.Resolve(null), scoped), "Enter replaces the whole context");
            Expect(ComputingContext.Resolve(null).Parallel.MaxDegreeOfParallelism == 2, "scope does not merge the process worker cap");
            Expect(!ComputingContextExecution.UseParallel(null, 1_000_000), "scope PreferSimd beats process PreferParallel");
            Expect(ComputingContext.Resolve(ComputingContext.PreferParallel).Preference == DispatchPreference.PreferParallel, "explicit argument wins");
            ComputingContext.Configure(process);
            Expect(ReferenceEquals(ComputingContext.Resolve(null), scoped), "Configure does not change the active scope");
            Expect(ReferenceEquals(ComputingContext.Configured, process), "Configure still updates the process policy");
        }

        Expect(ComputingContextExecution.UseParallel(null, 1_000_000) == many, "leaving the scope restores the process policy");

        Expect(ReferenceEquals(SampleKernels.Nested(ComputingContext.PreferParallel, outerParallel: true), ComputingContext.PreferSimd), "nested frame forces PreferSimd");
        var kept = ComputingContext.Create(DispatchPreference.PreferParallel, new ParallelExecution(3));
        Expect(ReferenceEquals(SampleKernels.Nested(kept, outerParallel: false), kept), "nested keeps the caller preference when the outer loop is serial");
        Expect(SampleKernels.Nested(null, outerParallel: false).Preference == ComputingContext.Resolve(null).Preference, "nested null follows resolution");

        using (ComputingScope.Enter(ComputingContext.PreferSimd))
        {
            Expect(NeuralParallel.ShouldParallelize(4, 16_384) == many, "neural batch ignores PreferSimd");
            Expect(!NeuralParallel.ShouldParallelize(1, 1_000_000), "neural batch size below 2");
            Expect(!NeuralParallel.ShouldParallelize(2, 100), "neural work below 65536");
            Expect(!NeuralParallel.ShouldParallelize(3, 20_000), "neural work 60000");
        }

        using (ComputingScope.Enter(ComputingContext.Scalar))
        {
            Expect(NeuralParallel.ShouldParallelize(4, 16_384) == many, "neural batch ignores Scalar");
        }

        ComputingContextExecution.EnterParallelRegion();
        try
        {
            Expect(!NeuralParallel.ShouldParallelize(8, 100_000), "neural batch inside a parallel region");
        }
        finally
        {
            ComputingContextExecution.ExitParallelRegion();
        }

        var tone = Tone32(4096);
        float outside = TimeDomainCharacteristicOps.GetRms(tone, ComputingContext.Auto);
        var signal = SignalFp32.FromCopy(tone, 8_000f);
        using (ComputingScope.Enter(ComputingContext.PreferParallel))
        {
            if (signal.Rms != outside)
                throw new Exception($"cached RMS {signal.Rms} differed from Auto {outside}");
        }

        var preference = ComputingContext.Configured;
        try
        {
            DispatchCuts.UseProfile(DispatchProfile.FromEntries(new Dictionary<string, DispatchCut>
            {
                [DispatchKeys.FftComplex] = new DispatchCut(4, 8),
                ["not.a.key"] = new DispatchCut(1, 2)
            }));
            Expect(ReferenceEquals(ComputingContext.Configured, preference), "UseProfile does not change Configure");
            DispatchCuts.UseProfile(DispatchProfile.FromEntries(new Dictionary<string, DispatchCut>
            {
                ["fft.complex.float"] = new DispatchCut(4, 8),
                ["fft.complex.double"] = new DispatchCut(64, 128),
                [DispatchKeys.FftComplex] = new DispatchCut(32, 64),
                [DispatchKeys.MatrixMultiply] = new DispatchCut(0, 16),
                [DispatchKeys.Foreach] = new DispatchCut(0, 16)
            }));
            Expect(
                ComputingContextExecution.Select(ComputingContext.Auto, 16, hardware, true, DispatchKeys.FftComplex, DispatchCut.Transform, "float")
                    == (many ? CpuExecutionMode.Parallel : SerialMode(16, new DispatchCut(4, 8))),
                "float FFT uses fft.complex.float");
            Expect(
                ComputingContextExecution.Select(ComputingContext.Auto, 16, hardware, true, DispatchKeys.FftComplex, DispatchCut.Transform, "double")
                    == SerialMode(16, new DispatchCut(64, 128)),
                "double FFT uses fft.complex.double");
            Expect(
                ComputingContextExecution.UseParallel(ComputingContext.Auto, 16, ComputingContextExecution.ParallelMatrixMultiplyThreshold, DispatchKeys.MatrixMultiply) == many,
                "matrix Auto reads matrix.multiply");
            Expect(
                ComputingContextExecution.UseParallel(ComputingContext.Auto, 16, ComputingContextExecution.ParallelReductionThreshold, DispatchKeys.Foreach) == many,
                "ForEach Auto reads foreach");
            DispatchCuts.UseProfile(DispatchProfile.FromEntries(new Dictionary<string, DispatchCut>
            {
                [DispatchKeys.FftComplex] = new DispatchCut(4, 8),
                ["not.a.key"] = new DispatchCut(1, 2)
            }));
            var lowered = ComputingContextExecution.Select(
                ComputingContext.Auto, 16, hardware, true, DispatchKeys.FftComplex, DispatchCut.Transform);
            Expect(
                lowered == (many ? CpuExecutionMode.Parallel : SerialMode(16, new DispatchCut(4, 8))),
                "Select sees the installed fft.complex line");
            Expect(
                ComputingContextExecution.Select(ComputingContext.Auto, 8192, hardware, true, DispatchKeys.FftReal, DispatchCut.Transform) == SerialMode(8192, DispatchCut.Transform),
                "missing fft.real keeps the builtin line");
            Expect(
                ComputingContextExecution.Select(ComputingContext.Auto, 2048, hardware, true, DispatchKeys.VectorDot, DispatchCut.Reduction) == SerialMode(2048, DispatchCut.Reduction),
                "unknown key does not replace the reduction line");

            bool rejected = false;
            try
            {
                DispatchCuts.UseProfile(DispatchProfile.FromMeasured(new Dictionary<string, DispatchCut>(), false));
            }
            catch (ArgumentException)
            {
                rejected = true;
            }

            if (!rejected)
                throw new Exception("FromMeasured installable:false was accepted");
        }
        finally
        {
            DispatchCuts.UseBuiltin();
        }

        Expect(
            ComputingContextExecution.Select(ComputingContext.Auto, 16, hardware, true, DispatchKeys.FftComplex, DispatchCut.Transform) == SerialMode(16, DispatchCut.Transform),
            "UseBuiltin restores fft.complex");

        int matrix = ComputingContextExecution.ParallelMatrixMultiplyThreshold;
        Expect(!ComputingContextExecution.UseParallel(ComputingContext.Auto, matrix - 1, matrix), "matrix Auto below 262144");
        Expect(ComputingContextExecution.UseParallel(ComputingContext.Auto, matrix, matrix) == many, "matrix Auto at 262144");
        Expect(ComputingContextExecution.UseParallel(ComputingContext.PreferParallel, 1_000, matrix) == many, "matrix PreferParallel below the line");
        Expect(!ComputingContextExecution.UseParallel(ComputingContext.PreferSimd, matrix, matrix), "matrix PreferSimd");

        Console.WriteLine("Dispatch decisions OK");
    }

    static void Kernels()
    {
        const float fft32 = 2e-2f;
        const double fft64 = 1e-6;
        foreach (int n in FftLengths)
        {
            ComplexFloat(n, fft32);
            ComplexDouble(n, fft64);
            RealFloat(n, fft32);
            RealDouble(n, fft64);
        }

        foreach (int n in KernelLengths)
        {
            VectorFloat(n);
            VectorDouble(n);
            StatsFloat(n);
            StatsDouble(n);
            WindowFloat(n);
            WindowDouble(n);
            TimeFloat(n);
            Centroid(n);
        }

        ShortStft();
        Console.WriteLine("Dispatch kernels OK");
    }

    static void ComplexFloat(int n, float tol)
    {
        var fft = new FftFp32(n);
        var srcRe = Tone32(n);
        var srcIm = Tone32(n, 0.4f);
        var scalarRe = (float[])srcRe.Clone();
        var scalarIm = (float[])srcIm.Clone();
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            fft.Direct(scalarRe, scalarIm, null);
        CompareComplex32($"complex float forward simd n={n}", fft, srcRe, srcIm, scalarRe, scalarIm, KernelForce.Kind.Simd, tol, inverse: false);
        CompareComplex32($"complex float forward parallel n={n}", fft, srcRe, srcIm, scalarRe, scalarIm, KernelForce.Kind.Parallel, tol, inverse: false);

        var invRe = (float[])scalarRe.Clone();
        var invIm = (float[])scalarIm.Clone();
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            fft.Inverse(invRe, invIm, null);
        CompareComplex32($"complex float inverse simd n={n}", fft, scalarRe, scalarIm, invRe, invIm, KernelForce.Kind.Simd, tol, inverse: true);
        CompareComplex32($"complex float inverse parallel n={n}", fft, scalarRe, scalarIm, invRe, invIm, KernelForce.Kind.Parallel, tol, inverse: true);
    }

    static void ComplexDouble(int n, double tol)
    {
        var fft = new FftFp64(n);
        var srcRe = Tone64(n);
        var srcIm = Tone64(n, 0.4);
        var scalarRe = (double[])srcRe.Clone();
        var scalarIm = (double[])srcIm.Clone();
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            fft.Direct(scalarRe, scalarIm, null);
        CompareComplex64($"complex double forward simd n={n}", fft, srcRe, srcIm, scalarRe, scalarIm, KernelForce.Kind.Simd, tol, inverse: false);
        CompareComplex64($"complex double forward parallel n={n}", fft, srcRe, srcIm, scalarRe, scalarIm, KernelForce.Kind.Parallel, tol, inverse: false);

        var invRe = (double[])scalarRe.Clone();
        var invIm = (double[])scalarIm.Clone();
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            fft.Inverse(invRe, invIm, null);
        CompareComplex64($"complex double inverse simd n={n}", fft, scalarRe, scalarIm, invRe, invIm, KernelForce.Kind.Simd, tol, inverse: true);
        CompareComplex64($"complex double inverse parallel n={n}", fft, scalarRe, scalarIm, invRe, invIm, KernelForce.Kind.Parallel, tol, inverse: true);
    }

    static void CompareComplex32(
        string label, FftFp32 fft, float[] srcRe, float[] srcIm, float[] expectedRe, float[] expectedIm,
        KernelForce.Kind kind, float tol, bool inverse)
    {
        var re = (float[])srcRe.Clone();
        var im = (float[])srcIm.Clone();
        using (KernelForce.Enter(kind))
        {
            if (inverse)
                fft.Inverse(re, im, null);
            else
                fft.Direct(re, im, null);
        }

        Close(label + " re", re, expectedRe, tol);
        Close(label + " im", im, expectedIm, tol);
    }

    static void CompareComplex64(
        string label, FftFp64 fft, double[] srcRe, double[] srcIm, double[] expectedRe, double[] expectedIm,
        KernelForce.Kind kind, double tol, bool inverse)
    {
        var re = (double[])srcRe.Clone();
        var im = (double[])srcIm.Clone();
        using (KernelForce.Enter(kind))
        {
            if (inverse)
                fft.Inverse(re, im, null);
            else
                fft.Direct(re, im, null);
        }

        Close(label + " re", re, expectedRe, tol);
        Close(label + " im", im, expectedIm, tol);
    }

    static void RealFloat(int n, float tol)
    {
        var fft = new RealFftFp32(n);
        var input = Tone32(n);
        int bins = n / 2 + 1;
        var scalarRe = new float[bins];
        var scalarIm = new float[bins];
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            fft.Direct(input, scalarRe, scalarIm, context: null);
        CompareReal32($"real float forward simd n={n}", fft, input, scalarRe, scalarIm, KernelForce.Kind.Simd, tol);
        CompareReal32($"real float forward parallel n={n}", fft, input, scalarRe, scalarIm, KernelForce.Kind.Parallel, tol);

        var scalarOut = new float[n];
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            fft.Inverse(scalarRe, scalarIm, scalarOut, context: null);
        // Inverse writes 2 * half-size butterfly, so the complex-FFT absolute budget doubles.
        CompareRealInverse32($"real float inverse simd n={n}", fft, scalarRe, scalarIm, scalarOut, KernelForce.Kind.Simd, tol * 2f);
        CompareRealInverse32($"real float inverse parallel n={n}", fft, scalarRe, scalarIm, scalarOut, KernelForce.Kind.Parallel, tol * 2f);
    }

    static void RealDouble(int n, double tol)
    {
        var fft = new RealFftFp64(n);
        var input = Tone64(n);
        int bins = n / 2 + 1;
        var scalarRe = new double[bins];
        var scalarIm = new double[bins];
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            fft.Direct(input, scalarRe, scalarIm, context: null);
        CompareReal64($"real double forward simd n={n}", fft, input, scalarRe, scalarIm, KernelForce.Kind.Simd, tol);
        CompareReal64($"real double forward parallel n={n}", fft, input, scalarRe, scalarIm, KernelForce.Kind.Parallel, tol);

        var scalarOut = new double[n];
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            fft.Inverse(scalarRe, scalarIm, scalarOut, context: null);
        CompareRealInverse64($"real double inverse simd n={n}", fft, scalarRe, scalarIm, scalarOut, KernelForce.Kind.Simd, tol);
        CompareRealInverse64($"real double inverse parallel n={n}", fft, scalarRe, scalarIm, scalarOut, KernelForce.Kind.Parallel, tol);
    }

    static void CompareReal32(string label, RealFftFp32 fft, float[] input, float[] expectedRe, float[] expectedIm, KernelForce.Kind kind, float tol)
    {
        var re = new float[expectedRe.Length];
        var im = new float[expectedIm.Length];
        using (KernelForce.Enter(kind))
            fft.Direct(input, re, im, context: null);
        Close(label + " re", re, expectedRe, tol);
        Close(label + " im", im, expectedIm, tol);
    }

    static void CompareReal64(string label, RealFftFp64 fft, double[] input, double[] expectedRe, double[] expectedIm, KernelForce.Kind kind, double tol)
    {
        var re = new double[expectedRe.Length];
        var im = new double[expectedIm.Length];
        using (KernelForce.Enter(kind))
            fft.Direct(input, re, im, context: null);
        Close(label + " re", re, expectedRe, tol);
        Close(label + " im", im, expectedIm, tol);
    }

    static void CompareRealInverse32(string label, RealFftFp32 fft, float[] re, float[] im, float[] expected, KernelForce.Kind kind, float tol)
    {
        var output = new float[expected.Length];
        using (KernelForce.Enter(kind))
            fft.Inverse(re, im, output, context: null);
        Close(label, output, expected, tol);
    }

    static void CompareRealInverse64(string label, RealFftFp64 fft, double[] re, double[] im, double[] expected, KernelForce.Kind kind, double tol)
    {
        var output = new double[expected.Length];
        using (KernelForce.Enter(kind))
            fft.Inverse(re, im, output, context: null);
        Close(label, output, expected, tol);
    }

    static void VectorFloat(int n)
    {
        var a = Tone32(n);
        var b = Tone32(n, 0.2f);
        float dot = Run(KernelForce.Kind.Scalar, () => VectorSpan.Dot(a.AsSpan(), b.AsSpan(), (ComputingContext?)null));
        Close($"vector float dot simd n={n}", Run(KernelForce.Kind.Simd, () => VectorSpan.Dot(a.AsSpan(), b.AsSpan(), (ComputingContext?)null)), dot, 1e-3, 1e-4);
        Close($"vector float dot parallel n={n}", Run(KernelForce.Kind.Parallel, () => VectorSpan.Dot(a.AsSpan(), b.AsSpan(), (ComputingContext?)null)), dot, 1e-2, 1e-3);

        float sum = Run(KernelForce.Kind.Scalar, () => VectorSpan.Sum(a.AsSpan(), (ComputingContext?)null));
        Close($"vector float sum simd n={n}", Run(KernelForce.Kind.Simd, () => VectorSpan.Sum(a.AsSpan(), (ComputingContext?)null)), sum, 1e-3, 1e-4);
        Close($"vector float sum parallel n={n}", Run(KernelForce.Kind.Parallel, () => VectorSpan.Sum(a.AsSpan(), (ComputingContext?)null)), sum, 1e-2, 1e-3);

        var add = new float[n];
        var expected = new float[n];
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            VectorSpan.Add(a.AsSpan(), b.AsSpan(), expected.AsSpan(), null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            VectorSpan.Add(a.AsSpan(), b.AsSpan(), add.AsSpan(), null);
        Close($"vector float add simd n={n}", add, expected, 1e-5f);
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            VectorSpan.Add(a.AsSpan(), b.AsSpan(), add.AsSpan(), null);
        Close($"vector float add parallel n={n}", add, expected, 1e-5f);

        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            VectorSpan.Subtract(a.AsSpan(), b.AsSpan(), expected.AsSpan(), null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            VectorSpan.Subtract(a.AsSpan(), b.AsSpan(), add.AsSpan(), null);
        Close($"vector float subtract simd n={n}", add, expected, 1e-5f);
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            VectorSpan.Subtract(a.AsSpan(), b.AsSpan(), add.AsSpan(), null);
        Close($"vector float subtract parallel n={n}", add, expected, 1e-5f);

        var yScalar = (float[])b.Clone();
        var yOther = (float[])b.Clone();
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            VectorSpan.Axpy(1.5f, a.AsSpan(), yScalar.AsSpan(), null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            VectorSpan.Axpy(1.5f, a.AsSpan(), yOther.AsSpan(), null);
        Close($"vector float axpy simd n={n}", yOther, yScalar, 1e-4f);
        yOther = (float[])b.Clone();
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            VectorSpan.Axpy(1.5f, a.AsSpan(), yOther.AsSpan(), null);
        Close($"vector float axpy parallel n={n}", yOther, yScalar, 1e-4f);

        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            VectorSpan.Scale(a.AsSpan(), 1.5f, expected.AsSpan(), null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            VectorSpan.Scale(a.AsSpan(), 1.5f, add.AsSpan(), null);
        Close($"vector float scale simd n={n}", add, expected, 1e-5f);
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            VectorSpan.Scale(a.AsSpan(), 1.5f, add.AsSpan(), null);
        Close($"vector float scale parallel n={n}", add, expected, 1e-5f);

        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            VectorSpan.Exp(a.AsSpan(), expected.AsSpan(), null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            VectorSpan.Exp(a.AsSpan(), add.AsSpan(), null);
        Close($"vector float exp simd n={n}", add, expected, 1e-4f);
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            VectorSpan.Exp(a.AsSpan(), add.AsSpan(), null);
        Close($"vector float exp parallel n={n}", add, expected, 1e-4f);
    }

    static void VectorDouble(int n)
    {
        var a = Tone64(n);
        var b = Tone64(n, 0.2);
        double dot = Run(KernelForce.Kind.Scalar, () => VectorSpan.Dot(a.AsSpan(), b.AsSpan(), (ComputingContext?)null));
        Close($"vector double dot simd n={n}", Run(KernelForce.Kind.Simd, () => VectorSpan.Dot(a.AsSpan(), b.AsSpan(), (ComputingContext?)null)), dot, 1e-9, 1e-9);
        Close($"vector double dot parallel n={n}", Run(KernelForce.Kind.Parallel, () => VectorSpan.Dot(a.AsSpan(), b.AsSpan(), (ComputingContext?)null)), dot, 1e-8, 1e-9);

        double sum = Run(KernelForce.Kind.Scalar, () => VectorSpan.Sum(a.AsSpan(), (ComputingContext?)null));
        Close($"vector double sum simd n={n}", Run(KernelForce.Kind.Simd, () => VectorSpan.Sum(a.AsSpan(), (ComputingContext?)null)), sum, 1e-9, 1e-9);
        Close($"vector double sum parallel n={n}", Run(KernelForce.Kind.Parallel, () => VectorSpan.Sum(a.AsSpan(), (ComputingContext?)null)), sum, 1e-8, 1e-9);

        var add = new double[n];
        var expected = new double[n];
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            VectorSpan.Add(a.AsSpan(), b.AsSpan(), expected.AsSpan(), null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            VectorSpan.Add(a.AsSpan(), b.AsSpan(), add.AsSpan(), null);
        Close($"vector double add simd n={n}", add, expected, 1e-12);
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            VectorSpan.Add(a.AsSpan(), b.AsSpan(), add.AsSpan(), null);
        Close($"vector double add parallel n={n}", add, expected, 1e-12);

        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            VectorSpan.Subtract(a.AsSpan(), b.AsSpan(), expected.AsSpan(), null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            VectorSpan.Subtract(a.AsSpan(), b.AsSpan(), add.AsSpan(), null);
        Close($"vector double subtract simd n={n}", add, expected, 1e-12);
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            VectorSpan.Subtract(a.AsSpan(), b.AsSpan(), add.AsSpan(), null);
        Close($"vector double subtract parallel n={n}", add, expected, 1e-12);

        var yScalar = (double[])b.Clone();
        var yOther = (double[])b.Clone();
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            VectorSpan.Axpy(1.5, a.AsSpan(), yScalar.AsSpan(), null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            VectorSpan.Axpy(1.5, a.AsSpan(), yOther.AsSpan(), null);
        Close($"vector double axpy simd n={n}", yOther, yScalar, 1e-12);
        yOther = (double[])b.Clone();
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            VectorSpan.Axpy(1.5, a.AsSpan(), yOther.AsSpan(), null);
        Close($"vector double axpy parallel n={n}", yOther, yScalar, 1e-12);

        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            VectorSpan.Scale(a.AsSpan(), 1.5, expected.AsSpan(), null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            VectorSpan.Scale(a.AsSpan(), 1.5, add.AsSpan(), null);
        Close($"vector double scale simd n={n}", add, expected, 1e-12);
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            VectorSpan.Scale(a.AsSpan(), 1.5, add.AsSpan(), null);
        Close($"vector double scale parallel n={n}", add, expected, 1e-12);

        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            VectorSpan.Exp(a.AsSpan(), expected.AsSpan(), null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            VectorSpan.Exp(a.AsSpan(), add.AsSpan(), null);
        Close($"vector double exp simd n={n}", add, expected, 1e-9);
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            VectorSpan.Exp(a.AsSpan(), add.AsSpan(), null);
        Close($"vector double exp parallel n={n}", add, expected, 1e-9);
    }

    static void StatsFloat(int n)
    {
        var values = Tone32(n);
        var weights = Tone32(n, 0.3f);
        for (int i = 0; i < weights.Length; i++)
            weights[i] = MathF.Abs(weights[i]) + 0.1f;

        float sum = Run(KernelForce.Kind.Scalar, () => values.AsSpan().Sum((ComputingContext?)null));
        Close($"stats float sum simd n={n}", Run(KernelForce.Kind.Simd, () => values.AsSpan().Sum((ComputingContext?)null)), sum, 1e-3, 1e-4);
        Close($"stats float sum parallel n={n}", Run(KernelForce.Kind.Parallel, () => values.AsSpan().Sum((ComputingContext?)null)), sum, 1e-2, 1e-3);

        var scalar = Run(KernelForce.Kind.Scalar, () => Basic.WeightedAverage<float>(values, weights, null));
        Close($"stats float average simd n={n}", Run(KernelForce.Kind.Simd, () => Basic.WeightedAverage<float>(values, weights, null)), scalar, 1e-3, 1e-4);
        Close($"stats float average parallel n={n}", Run(KernelForce.Kind.Parallel, () => Basic.WeightedAverage<float>(values, weights, null)), scalar, 1e-2, 1e-3);

        var variance = Run(KernelForce.Kind.Scalar, () => values.AsSpan().Variance((ComputingContext?)null));
        var simd = Run(KernelForce.Kind.Simd, () => values.AsSpan().Variance((ComputingContext?)null));
        var parallel = Run(KernelForce.Kind.Parallel, () => values.AsSpan().Variance((ComputingContext?)null));
        Close($"stats float variance average simd n={n}", simd.average, variance.average, 1e-3, 1e-4);
        Close($"stats float variance simd n={n}", simd.variance, variance.variance, 1e-3, 1e-4);
        Close($"stats float variance average parallel n={n}", parallel.average, variance.average, 1e-2, 1e-3);
        Close($"stats float variance parallel n={n}", parallel.variance, variance.variance, 1e-2, 1e-3);
    }

    static void StatsDouble(int n)
    {
        var values = Tone64(n);
        var weights = Tone64(n, 0.3);
        for (int i = 0; i < weights.Length; i++)
            weights[i] = Math.Abs(weights[i]) + 0.1;

        double sum = Run(KernelForce.Kind.Scalar, () => values.AsSpan().Sum((ComputingContext?)null));
        Close($"stats double sum simd n={n}", Run(KernelForce.Kind.Simd, () => values.AsSpan().Sum((ComputingContext?)null)), sum, 1e-9, 1e-9);
        Close($"stats double sum parallel n={n}", Run(KernelForce.Kind.Parallel, () => values.AsSpan().Sum((ComputingContext?)null)), sum, 1e-8, 1e-9);

        var scalar = Run(KernelForce.Kind.Scalar, () => Basic.WeightedAverage<double>(values, weights, null));
        Close($"stats double average simd n={n}", Run(KernelForce.Kind.Simd, () => Basic.WeightedAverage<double>(values, weights, null)), scalar, 1e-9, 1e-9);
        Close($"stats double average parallel n={n}", Run(KernelForce.Kind.Parallel, () => Basic.WeightedAverage<double>(values, weights, null)), scalar, 1e-8, 1e-9);

        var variance = Run(KernelForce.Kind.Scalar, () => values.AsSpan().Variance((ComputingContext?)null));
        var simd = Run(KernelForce.Kind.Simd, () => values.AsSpan().Variance((ComputingContext?)null));
        var parallel = Run(KernelForce.Kind.Parallel, () => values.AsSpan().Variance((ComputingContext?)null));
        Close($"stats double variance average simd n={n}", simd.average, variance.average, 1e-9, 1e-9);
        Close($"stats double variance simd n={n}", simd.variance, variance.variance, 1e-9, 1e-9);
        Close($"stats double variance average parallel n={n}", parallel.average, variance.average, 1e-8, 1e-9);
        Close($"stats double variance parallel n={n}", parallel.variance, variance.variance, 1e-8, 1e-9);
    }

    static void WindowFloat(int n)
    {
        var window = new float[n];
        for (int i = 0; i < n; i++)
            window[i] = 0.5f - 0.5f * MathF.Cos(2f * MathF.PI * i / n);
        var expected = Tone32(n);
        var simd = (float[])expected.Clone();
        var parallel = (float[])expected.Clone();
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            expected.ApplyWindow(window, null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            simd.ApplyWindow(window, null);
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            parallel.ApplyWindow(window, null);
        Close($"window float simd n={n}", simd, expected, 1e-5f);
        Close($"window float parallel n={n}", parallel, expected, 1e-5f);
    }

    static void WindowDouble(int n)
    {
        var window = new double[n];
        for (int i = 0; i < n; i++)
            window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n);
        var expected = Tone64(n);
        var simd = (double[])expected.Clone();
        var parallel = (double[])expected.Clone();
        using (KernelForce.Enter(KernelForce.Kind.Scalar))
            expected.ApplyWindow(window, null);
        using (KernelForce.Enter(KernelForce.Kind.Simd))
            simd.ApplyWindow(window, null);
        using (KernelForce.Enter(KernelForce.Kind.Parallel))
            parallel.ApplyWindow(window, null);
        Close($"window double simd n={n}", simd, expected, 1e-12);
        Close($"window double parallel n={n}", parallel, expected, 1e-12);
    }

    static void TimeFloat(int n)
    {
        var samples = Tone32(n, 0.2f);
        float amplitude = Run(KernelForce.Kind.Scalar, () => TimeDomainCharacteristicOps.GetAmplitude(samples, null));
        Close($"time amplitude simd n={n}", Run(KernelForce.Kind.Simd, () => TimeDomainCharacteristicOps.GetAmplitude(samples, null)), amplitude, 1e-5, 1e-5);
        Close($"time amplitude parallel n={n}", Run(KernelForce.Kind.Parallel, () => TimeDomainCharacteristicOps.GetAmplitude(samples, null)), amplitude, 1e-5, 1e-5);

        float power = Run(KernelForce.Kind.Scalar, () => TimeDomainCharacteristicOps.GetTotalPower(samples, null));
        Close($"time power simd n={n}", Run(KernelForce.Kind.Simd, () => TimeDomainCharacteristicOps.GetTotalPower(samples, null)), power, 1e-3, 1e-4);
        Close($"time power parallel n={n}", Run(KernelForce.Kind.Parallel, () => TimeDomainCharacteristicOps.GetTotalPower(samples, null)), power, 1e-2, 1e-3);

        float crossings = Run(KernelForce.Kind.Scalar, () => TimeDomainCharacteristicOps.GetZeroCrossingRate(samples, null));
        Close($"time zcr simd n={n}", Run(KernelForce.Kind.Simd, () => TimeDomainCharacteristicOps.GetZeroCrossingRate(samples, null)), crossings, 1e-5, 0);
        Close($"time zcr parallel n={n}", Run(KernelForce.Kind.Parallel, () => TimeDomainCharacteristicOps.GetZeroCrossingRate(samples, null)), crossings, 1e-5, 0);

        float entropy = Run(KernelForce.Kind.Scalar, () => TimeDomainCharacteristicOps.GetEntropy(samples, null));
        Close($"time entropy simd n={n}", Run(KernelForce.Kind.Simd, () => TimeDomainCharacteristicOps.GetEntropy(samples, null)), entropy, 1e-4, 1e-4);
        Close($"time entropy parallel n={n}", Run(KernelForce.Kind.Parallel, () => TimeDomainCharacteristicOps.GetEntropy(samples, null)), entropy, 1e-4, 1e-4);
    }

    static void Centroid(int n)
    {
        var magnitudes = new float[n];
        for (int i = 0; i < n; i++)
            magnitudes[i] = MathF.Abs(MathF.Sin(i * 0.05f)) + 0.1f;
        float scalar = Run(KernelForce.Kind.Scalar, () => IFrequencyDomainCharacteristicsFp32.GetCentroid(magnitudes, 48_000f, n, null));
        Close($"centroid simd n={n}", Run(KernelForce.Kind.Simd, () => IFrequencyDomainCharacteristicsFp32.GetCentroid(magnitudes, 48_000f, n, null)), scalar, 1e-2, 1e-4);
        Close($"centroid parallel n={n}", Run(KernelForce.Kind.Parallel, () => IFrequencyDomainCharacteristicsFp32.GetCentroid(magnitudes, 48_000f, n, null)), scalar, 1e-1, 1e-3);
    }

    static void ShortStft()
    {
        var stft = new StftFp32(64, 32, WindowType.Hann, 64);
        var input = Tone32(2560, 0.07f);
        var sequential = stft.AveragePeriodogram(input, ComputingContext.PreferSimd);
        var parallel = stft.AveragePeriodogram(input, ComputingContext.PreferParallel);
        Close("stft PreferParallel vs PreferSimd", parallel, sequential, 1e-3f);
    }

    static void CheckBenchmark(DispatchBenchmarkReport report)
    {
        string[] both =
        [
            DispatchKeys.FftComplex, DispatchKeys.FftReal,
            DispatchKeys.VectorDot, DispatchKeys.VectorSum, DispatchKeys.VectorAdd, DispatchKeys.VectorSubtract,
            DispatchKeys.VectorAxpy, DispatchKeys.VectorScale, DispatchKeys.VectorExp,
            DispatchKeys.StatsSum, DispatchKeys.StatsAverage, DispatchKeys.StatsVariance,
            DispatchKeys.Window,
            DispatchKeys.FitLinear, DispatchKeys.FitPolynomial, DispatchKeys.FitExponential, DispatchKeys.FitLogarithmic,
            DispatchKeys.FitPower, DispatchKeys.FitSinusoidal, DispatchKeys.FitLowess, DispatchKeys.FitMovingAverage,
            DispatchKeys.FitGaussianProcess
        ];
        foreach (string key in both)
        {
            Require(report, key, "float");
            Require(report, key, "double");
        }

        string[] timeAndFreq =
        [
            DispatchKeys.TimeAmplitude, DispatchKeys.TimePower, DispatchKeys.TimeZeroCrossing,
            DispatchKeys.TimeEntropy, DispatchKeys.FreqCentroid
        ];
        foreach (string key in timeAndFreq)
        {
            Require(report, key, "float");
            Require(report, key, "double");
        }

        Require(report, DispatchKeys.MatrixMultiply, "float");
        Require(report, DispatchKeys.MatrixMultiply, "double");
        Require(report, DispatchKeys.Foreach, "shared");
        var fftRow = report.Rows.First(row => row.Key == DispatchKeys.FftComplex && row.Precision == "float");
        if (!fftRow.Points.Any(point => point.Size == 16))
            throw new Exception("fft.complex float ladder does not start at 16");

        RequireCrosses(report, DispatchKeys.FftComplex, "float", 8192);
        RequireCrosses(report, DispatchKeys.FftComplex, "float", 16384);
        RequireCrosses(report, DispatchKeys.FftComplex, "double", 8192);
        RequireCrosses(report, DispatchKeys.FftComplex, "double", 16384);
        RequireCrosses(report, DispatchKeys.FftReal, "float", 8192);
        RequireCrosses(report, DispatchKeys.FftReal, "float", 16384);
        RequireCrosses(report, DispatchKeys.FftReal, "double", 8192);
        RequireCrosses(report, DispatchKeys.FftReal, "double", 16384);
        RequireCrosses(report, DispatchKeys.VectorDot, "float", 65536);
        RequireCrosses(report, DispatchKeys.VectorDot, "double", 65536);
        RequireCrosses(report, DispatchKeys.StatsSum, "float", 65536);
        RequireCrosses(report, DispatchKeys.Window, "float", 65536);
        RequireCrosses(report, DispatchKeys.TimeAmplitude, "float", 65536);
        RequireCrosses(report, DispatchKeys.FreqCentroid, "float", 65536);

        bool many = Environment.ProcessorCount > 1;
        foreach (var row in report.Rows)
        {
            if (row.Points.Count == 0)
                throw new Exception($"{row.Key} {row.Precision} has no points");
            foreach (var point in row.Points)
            {
                Finite(row, point.ScalarMilliseconds, "scalar");
                Finite(row, point.SimdMilliseconds, "simd");
                if (many)
                    Finite(row, point.ParallelMilliseconds, "parallel");
                else if (!double.IsNaN(point.ParallelMilliseconds))
                    throw new Exception($"{row.Key} {row.Precision} parallel column is valid on one processor");
            }

            Legal(row, row.SuggestedSimdMin);
            Legal(row, row.SuggestedParallelMin);
            if (!many && (row.Complete || row.SuggestedParallelMin != int.MaxValue))
                throw new Exception($"{row.Key} {row.Precision} looks installable on one processor");
        }
    }

    static void Require(DispatchBenchmarkReport report, string key, string precision)
    {
        if (!report.Rows.Any(row => row.Key == key && row.Precision == precision))
            throw new Exception($"missing {key} {precision}");
    }

    static void RequireCrosses(DispatchBenchmarkReport report, string key, string precision, int line)
    {
        var row = report.Rows.First(item => item.Key == key && item.Precision == precision);
        if (!row.Points.Any(point => point.Size > line))
            throw new Exception($"{key} {precision} ladder does not pass {line}");
    }

    static void Finite(DispatchBenchmarkRow row, double milliseconds, string column)
    {
        if (double.IsNaN(milliseconds) || double.IsInfinity(milliseconds) || milliseconds < 0)
            throw new Exception($"{row.Key} {row.Precision} {column}={milliseconds}");
    }

    static void Legal(DispatchBenchmarkRow row, int line)
    {
        if (line == 0 || line == int.MaxValue || row.Points.Any(point => point.Size == line))
            return;
        throw new Exception($"{row.Key} {row.Precision} suggested {line} is not 0, a measured size, or int.MaxValue");
    }

    static string FormatLine(int line) => line == int.MaxValue ? "int.MaxValue" : line.ToString();

    static CpuExecutionMode FftMode(ComputingContext context, int size, string key)
        => ComputingContextExecution.Select(context, size, Vector.IsHardwareAccelerated, true, key, DispatchCut.Transform);

    static CpuExecutionMode SerialMode(int size, DispatchCut cut)
        => Vector.IsHardwareAccelerated && size >= cut.SimdMin ? CpuExecutionMode.Simd : CpuExecutionMode.Normal;

    static void ExpectOriginal(ComputingContext context, string label)
    {
        try
        {
            ComputingContextExecution.ForEach(context, 0, 8, static _ => throw new InvalidOperationException("dispatch-boom"));
            throw new Exception($"{label} did not throw");
        }
        catch (InvalidOperationException ex) when (ex.Message == "dispatch-boom")
        {
        }
        catch (Exception ex) when (ex.Message != $"{label} did not throw")
        {
            throw new Exception($"{label} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    static void ExpectAggregate(ComputingContext context, string label)
    {
        try
        {
            ComputingContextExecution.ForEach(context, 0, 8, static _ => throw new InvalidOperationException("dispatch-boom"));
            throw new Exception($"{label} did not throw");
        }
        catch (AggregateException)
        {
        }
        catch (Exception ex) when (ex.Message != $"{label} did not throw")
        {
            throw new Exception($"{label} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    static void Expect(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    static T Run<T>(KernelForce.Kind kind, Func<T> body)
    {
        using (KernelForce.Enter(kind))
            return body();
    }

    static void Close(string label, double actual, double expected, double absolute, double relative)
    {
        double tol = Math.Max(absolute, relative * Math.Max(1.0, Math.Abs(expected)));
        double delta = Math.Abs(actual - expected);
        if (delta > tol)
            throw new Exception($"{label}: {actual} vs {expected}, |Δ|={delta} (tol {tol})");
    }

    static void Close(string label, ReadOnlySpan<float> actual, ReadOnlySpan<float> expected, float tol)
    {
        if (actual.Length != expected.Length)
            throw new Exception($"{label}: length {actual.Length} vs {expected.Length}");
        float max = 0f;
        for (int i = 0; i < actual.Length; i++)
            max = MathF.Max(max, MathF.Abs(actual[i] - expected[i]));
        if (max > tol)
            throw new Exception($"{label}: max |Δ|={max} (tol {tol})");
    }

    static void Close(string label, ReadOnlySpan<double> actual, ReadOnlySpan<double> expected, double tol)
    {
        if (actual.Length != expected.Length)
            throw new Exception($"{label}: length {actual.Length} vs {expected.Length}");
        double max = 0d;
        for (int i = 0; i < actual.Length; i++)
            max = Math.Max(max, Math.Abs(actual[i] - expected[i]));
        if (max > tol)
            throw new Exception($"{label}: max |Δ|={max} (tol {tol})");
    }

    static float[] Tone32(int n, float step = 0.017f)
    {
        var values = new float[n];
        for (int i = 0; i < n; i++)
            values[i] = MathF.Sin(i * step);
        return values;
    }

    static double[] Tone64(int n, double step = 0.017)
    {
        var values = new double[n];
        for (int i = 0; i < n; i++)
            values[i] = Math.Sin(i * step);
        return values;
    }
}
