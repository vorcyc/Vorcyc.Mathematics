using System.Diagnostics;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.MachineLearning.CurveFitting;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Windowing;
using Vorcyc.Mathematics.Statistics;

namespace Vorcyc.Mathematics.Dispatch;

/// <summary>
/// Times the scalar, SIMD, and parallel kernels and suggests cut points.
/// <see cref="Run"/> does not call <see cref="DispatchCuts.UseProfile"/>.
/// </summary>
public static class DispatchBenchmark
{
    const int HardCap = 1 << 20;
    const int Warmup = 2;
    const int Rounds = 9;

    /// <summary>
    /// Measures every catalogued entry. Float and double are separate rows when both kernels exist.
    /// FFT lengths are powers of two from 16. Other ladders start at 32 and refine around each crossover.
    /// </summary>
    public static DispatchBenchmarkReport Run()
    {
        if (ComputingContextExecution.InParallelRegion)
            throw new InvalidOperationException("DispatchBenchmark.Run cannot run inside a library parallel region.");

        var rows = new List<DispatchBenchmarkRow>();
        bool parallelOk = Environment.ProcessorCount > 1;

        AddFft(rows, parallelOk);
        AddVector(rows, parallelOk);
        AddStatistics(rows, parallelOk);
        AddTime(rows, parallelOk);
        AddFrequency(rows, parallelOk);
        AddWindow(rows, parallelOk);
        AddFits(rows, parallelOk);
        AddMatrix(rows, parallelOk);
        AddForeach(rows, parallelOk);

        bool complete = rows.Count > 0 && rows.All(row => row.Complete);
        var cuts = new Dictionary<string, DispatchCut>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (!row.Complete)
                continue;
            string key = string.IsNullOrEmpty(row.Precision) || row.Precision == "shared"
                ? row.Key
                : row.Key + "." + row.Precision;
            cuts[key] = new DispatchCut(row.SuggestedSimdMin, row.SuggestedParallelMin);
        }

        return new DispatchBenchmarkReport(rows, DispatchProfile.FromMeasured(cuts, complete));
    }

    private static void AddFft(List<DispatchBenchmarkRow> rows, bool parallelOk)
    {
        rows.Add(Measure(DispatchKeys.FftComplex, "float", FftSizes, parallelOk, n =>
        {
            var fft = new FftFp32(n);
            var re = Tone32(n);
            var im = new float[n];
            return () => fft.Direct(re, im, null);
        }, fft: true));
        rows.Add(Measure(DispatchKeys.FftComplex, "double", FftSizes, parallelOk, n =>
        {
            var fft = new FftFp64(n);
            var re = Tone64(n);
            var im = new double[n];
            return () => fft.Direct(re, im, null);
        }, fft: true));
        rows.Add(Measure(DispatchKeys.FftReal, "float", FftSizes, parallelOk, n =>
        {
            var fft = new RealFftFp32(n);
            var input = Tone32(n);
            var re = new float[n / 2 + 1];
            var im = new float[n / 2 + 1];
            return () => fft.Direct(input, re, im, context: null);
        }, fft: true));
        rows.Add(Measure(DispatchKeys.FftReal, "double", FftSizes, parallelOk, n =>
        {
            var fft = new RealFftFp64(n);
            var input = Tone64(n);
            var re = new double[n / 2 + 1];
            var im = new double[n / 2 + 1];
            return () => fft.Direct(input, re, im, context: null);
        }, fft: true));
    }

    private static void AddVector(List<DispatchBenchmarkRow> rows, bool parallelOk)
    {
        rows.Add(Measure(DispatchKeys.VectorDot, "float", ReductionSizes, parallelOk, n =>
        {
            var a = Tone32(n);
            var b = Tone32(n);
            return () => VectorSpan.Dot(a.AsSpan(), b.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorDot, "double", ReductionSizes, parallelOk, n =>
        {
            var a = Tone64(n);
            var b = Tone64(n);
            return () => VectorSpan.Dot(a.AsSpan(), b.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorSum, "float", ReductionSizes, parallelOk, n =>
        {
            var values = Tone32(n);
            return () => VectorSpan.Sum(values.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorSum, "double", ReductionSizes, parallelOk, n =>
        {
            var values = Tone64(n);
            return () => VectorSpan.Sum(values.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorAdd, "float", ReductionSizes, parallelOk, n =>
        {
            var a = Tone32(n);
            var b = Tone32(n);
            var result = new float[n];
            return () => VectorSpan.Add(a.AsSpan(), b.AsSpan(), result.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorAdd, "double", ReductionSizes, parallelOk, n =>
        {
            var a = Tone64(n);
            var b = Tone64(n);
            var result = new double[n];
            return () => VectorSpan.Add(a.AsSpan(), b.AsSpan(), result.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorSubtract, "float", ReductionSizes, parallelOk, n =>
        {
            var a = Tone32(n);
            var b = Tone32(n);
            var result = new float[n];
            return () => VectorSpan.Subtract(a.AsSpan(), b.AsSpan(), result.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorSubtract, "double", ReductionSizes, parallelOk, n =>
        {
            var a = Tone64(n);
            var b = Tone64(n);
            var result = new double[n];
            return () => VectorSpan.Subtract(a.AsSpan(), b.AsSpan(), result.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorAxpy, "float", ReductionSizes, parallelOk, n =>
        {
            var x = Tone32(n);
            var y = Tone32(n);
            return () => VectorSpan.Axpy(1.5f, x.AsSpan(), y.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorAxpy, "double", ReductionSizes, parallelOk, n =>
        {
            var x = Tone64(n);
            var y = Tone64(n);
            return () => VectorSpan.Axpy(1.5, x.AsSpan(), y.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorScale, "float", ReductionSizes, parallelOk, n =>
        {
            var values = Tone32(n);
            var result = new float[n];
            return () => VectorSpan.Scale(values.AsSpan(), 1.5f, result.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorScale, "double", ReductionSizes, parallelOk, n =>
        {
            var values = Tone64(n);
            var result = new double[n];
            return () => VectorSpan.Scale(values.AsSpan(), 1.5, result.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorExp, "float", ReductionSizes, parallelOk, n =>
        {
            var values = Tone32(n);
            var result = new float[n];
            return () => VectorSpan.Exp(values.AsSpan(), result.AsSpan(), null);
        }));
        rows.Add(Measure(DispatchKeys.VectorExp, "double", ReductionSizes, parallelOk, n =>
        {
            var values = Tone64(n);
            var result = new double[n];
            return () => VectorSpan.Exp(values.AsSpan(), result.AsSpan(), null);
        }));
    }

    private static void AddStatistics(List<DispatchBenchmarkRow> rows, bool parallelOk)
    {
        rows.Add(Measure(DispatchKeys.StatsSum, "float", ReductionSizes, parallelOk, n =>
        {
            var values = Tone32(n);
            return () => values.AsSpan().Sum((ComputingContext?)null);
        }));
        rows.Add(Measure(DispatchKeys.StatsSum, "double", ReductionSizes, parallelOk, n =>
        {
            var values = Tone64(n);
            return () => values.AsSpan().Sum((ComputingContext?)null);
        }));
        rows.Add(Measure(DispatchKeys.StatsVariance, "float", ReductionSizes, parallelOk, n =>
        {
            var values = Tone32(n);
            return () => values.AsSpan().Variance((ComputingContext?)null);
        }));
        rows.Add(Measure(DispatchKeys.StatsVariance, "double", ReductionSizes, parallelOk, n =>
        {
            var values = Tone64(n);
            return () => values.AsSpan().Variance((ComputingContext?)null);
        }));
        rows.Add(Measure(DispatchKeys.StatsAverage, "float", ReductionSizes, parallelOk, n =>
        {
            var values = Tone32(n);
            var weights = Tone32(n);
            return () => Basic.WeightedAverage<float>(values, weights, null);
        }));
        rows.Add(Measure(DispatchKeys.StatsAverage, "double", ReductionSizes, parallelOk, n =>
        {
            var values = Tone64(n);
            var weights = Tone64(n);
            return () => Basic.WeightedAverage<double>(values, weights, null);
        }));
    }

    private static void AddTime(List<DispatchBenchmarkRow> rows, bool parallelOk)
    {
        rows.Add(MeasureFloat(DispatchKeys.TimeAmplitude, ReductionSizes, parallelOk, samples => TimeDomainCharacteristicOps.GetAmplitude(samples, null)));
        rows.Add(MeasureDouble(DispatchKeys.TimeAmplitude, ReductionSizes, parallelOk, samples => TimeDomainCharacteristicOps.GetAmplitude(samples, null)));
        rows.Add(MeasureFloat(DispatchKeys.TimePower, ReductionSizes, parallelOk, samples => TimeDomainCharacteristicOps.GetTotalPower(samples, null)));
        rows.Add(MeasureDouble(DispatchKeys.TimePower, ReductionSizes, parallelOk, samples => TimeDomainCharacteristicOps.GetTotalPower(samples, null)));
        rows.Add(MeasureFloat(DispatchKeys.TimeZeroCrossing, ReductionSizes, parallelOk, samples => TimeDomainCharacteristicOps.GetZeroCrossingRate(samples, null)));
        rows.Add(MeasureDouble(DispatchKeys.TimeZeroCrossing, ReductionSizes, parallelOk, samples => TimeDomainCharacteristicOps.GetZeroCrossingRate(samples, null)));
        rows.Add(MeasureFloat(DispatchKeys.TimeEntropy, ReductionSizes, parallelOk, samples => TimeDomainCharacteristicOps.GetEntropy(samples, null)));
        rows.Add(MeasureDouble(DispatchKeys.TimeEntropy, ReductionSizes, parallelOk, samples => TimeDomainCharacteristicOps.GetEntropy(samples, 32, null)));
    }

    private static void AddFrequency(List<DispatchBenchmarkRow> rows, bool parallelOk)
    {
        rows.Add(MeasureFloat(DispatchKeys.FreqCentroid, ReductionSizes, parallelOk, magnitudes =>
            IFrequencyDomainCharacteristicsFp32.GetCentroid(magnitudes, 48_000f, magnitudes.Length, null)));
        rows.Add(MeasureDouble(DispatchKeys.FreqCentroid, ReductionSizes, parallelOk, magnitudes =>
            FrequencyDomainCharacteristics.GetCentroid(magnitudes, 48_000d, magnitudes.Length, null)));
    }

    private static void AddWindow(List<DispatchBenchmarkRow> rows, bool parallelOk)
    {
        rows.Add(Measure(DispatchKeys.Window, "float", ReductionSizes, parallelOk, n =>
        {
            var samples = Tone32(n);
            var window = Tone32(n);
            return () => samples.ApplyWindow(window, null);
        }));
        rows.Add(Measure(DispatchKeys.Window, "double", ReductionSizes, parallelOk, n =>
        {
            var samples = Tone64(n);
            var window = Tone64(n);
            return () => samples.ApplyWindow(window, null);
        }));
    }

    private static void AddFits(List<DispatchBenchmarkRow> rows, bool parallelOk)
    {
        AddFit(rows, DispatchKeys.FitLinear, FitSizes, parallelOk, static n => n, (x, y) => CurveFitter<float>.Linear(x, y), (x, y) => CurveFitter<double>.Linear(x, y));
        AddFit(rows, DispatchKeys.FitPolynomial, FitSizes, parallelOk, static n => n, (x, y) => CurveFitter<float>.Polynomial(x, y, 2), (x, y) => CurveFitter<double>.Polynomial(x, y, 2));
        AddFit(rows, DispatchKeys.FitExponential, FitSizes, parallelOk, static n => n, (x, y) => CurveFitter<float>.Exponential(x, Positive(y)), (x, y) => CurveFitter<double>.Exponential(x, Positive(y)));
        AddFit(rows, DispatchKeys.FitLogarithmic, FitSizes, parallelOk, static n => n, (x, y) => CurveFitter<float>.Logarithmic(Positive(x), y), (x, y) => CurveFitter<double>.Logarithmic(Positive(x), y));
        AddFit(rows, DispatchKeys.FitPower, FitSizes, parallelOk, static n => n, (x, y) => CurveFitter<float>.Power(Positive(x), Positive(y)), (x, y) => CurveFitter<double>.Power(Positive(x), Positive(y)));
        AddFit(rows, DispatchKeys.FitSinusoidal, HeavySizes, parallelOk, static n => Work(n, 48),
            (x, y) => CurveFitter<float>.Sinusoidal(x, y, maxIterations: 8),
            (x, y) => CurveFitter<double>.Sinusoidal(x, y, maxIterations: 8));
        AddFit(rows, DispatchKeys.FitLowess, HeavySizes, parallelOk, static n => Work(n, n), (x, y) => CurveFitter<float>.LocallyWeighted(x, y), (x, y) => CurveFitter<double>.LocallyWeighted(x, y));
        rows.Add(Measure(DispatchKeys.FitMovingAverage, "float", HeavySizes, parallelOk, n =>
        {
            var x = Line32(n);
            var y = Line32(n);
            return () => CurveFitter<float>.MovingAverage(x, y, 5);
        }, static n => Work(n, 5)));
        rows.Add(Measure(DispatchKeys.FitMovingAverage, "double", HeavySizes, parallelOk, n =>
        {
            var x = Line64(n);
            var y = Line64(n);
            return () => CurveFitter<double>.MovingAverage(x, y, 5);
        }, static n => Work(n, 5)));
        AddFit(rows, DispatchKeys.FitGaussianProcess, HeavySizes, parallelOk, static n => Work(n, n),
            (x, y) => CurveFitter<float>.GaussianProcess(x, y),
            (x, y) => CurveFitter<double>.GaussianProcess(x, y));
    }

    private static void AddMatrix(List<DispatchBenchmarkRow> rows, bool parallelOk)
    {
        rows.Add(Measure(DispatchKeys.MatrixMultiply, "float", MatrixOrders, parallelOk, n =>
        {
            var a = FilledMatrix32(n);
            var b = FilledMatrix32(n);
            return () => Matrix<float>.Multiply(a, b, null);
        }, n => Work(n, n * n), columns: BenchmarkColumns.SimdAndParallel, hardCap: 256));
        rows.Add(Measure(DispatchKeys.MatrixMultiply, "double", MatrixOrders, parallelOk, n =>
        {
            var a = FilledMatrix64(n);
            var b = FilledMatrix64(n);
            return () => Matrix<double>.Multiply(a, b, null);
        }, n => Work(n, n * n), columns: BenchmarkColumns.SimdAndParallel, hardCap: 256));
    }

    private static void AddForeach(List<DispatchBenchmarkRow> rows, bool parallelOk)
    {
        rows.Add(Measure(DispatchKeys.Foreach, "shared", ReductionSizes, parallelOk, n =>
        {
            var values = Tone32(n);
            return () => ComputingContextExecution.ForEach(null, 0, n, i => values[i] += 1f);
        }, columns: BenchmarkColumns.SerialAndParallel));
    }

    private static void AddFit(
        List<DispatchBenchmarkRow> rows,
        string key,
        int[] sizes,
        bool parallelOk,
        Func<int, int> problemSize,
        Action<float[], float[]> floatFit,
        Action<double[], double[]> doubleFit)
    {
        rows.Add(Measure(key, "float", sizes, parallelOk, n =>
        {
            var x = Line32(n);
            var y = Line32(n);
            return () => floatFit(x, y);
        }, problemSize));
        rows.Add(Measure(key, "double", sizes, parallelOk, n =>
        {
            var x = Line64(n);
            var y = Line64(n);
            return () => doubleFit(x, y);
        }, problemSize));
    }

    private static DispatchBenchmarkRow MeasureFloat(string key, int[] sizes, bool parallelOk, Action<float[]> body)
        => Measure(key, "float", sizes, parallelOk, n =>
        {
            var values = Tone32(n);
            return () => body(values);
        });

    private static DispatchBenchmarkRow MeasureDouble(string key, int[] sizes, bool parallelOk, Action<double[]> body)
        => Measure(key, "double", sizes, parallelOk, n =>
        {
            var values = Tone64(n);
            return () => body(values);
        });

    private static DispatchBenchmarkRow Measure(
        string key,
        string precision,
        int[] sizes,
        bool parallelOk,
        Func<int, Action> prepare,
        Func<int, int>? problemSize = null,
        bool fft = false,
        BenchmarkColumns columns = BenchmarkColumns.Three,
        int hardCap = HardCap)
    {
        var measured = new SortedDictionary<int, DispatchBenchmarkPoint>();
        foreach (int n in sizes)
            measured[n] = TimePoint(n, parallelOk, prepare, problemSize, columns);

        if (!fft)
            Refine(measured, parallelOk, prepare, problemSize, columns);

        Grow(measured, parallelOk, prepare, problemSize, columns, fft, hardCap);
        var points = measured.Values.ToList();
        return new DispatchBenchmarkRow(key, precision, points, columns);
    }

    private static void Refine(
        SortedDictionary<int, DispatchBenchmarkPoint> measured,
        bool parallelOk,
        Func<int, Action> prepare,
        Func<int, int>? problemSize,
        BenchmarkColumns columns)
    {
        bool changed = true;
        int guard = 0;
        while (changed && guard++ < 64)
        {
            changed = false;
            int[] keys = measured.Keys.ToArray();
            for (int i = 0; i < keys.Length - 1; i++)
            {
                int left = keys[i];
                int right = keys[i + 1];
                int gap = right - left;
                int limit = Math.Max(32, right / 8);
                if (gap <= limit)
                    continue;
                if (!NearCrossover(measured[left], measured[right], columns))
                    continue;
                int mid = left + gap / 2;
                if (mid <= left || mid >= right || measured.ContainsKey(mid))
                    continue;
                measured[mid] = TimePoint(mid, parallelOk, prepare, problemSize, columns);
                changed = true;
            }
        }
    }

    private static void Grow(
        SortedDictionary<int, DispatchBenchmarkPoint> measured,
        bool parallelOk,
        Func<int, Action> prepare,
        Func<int, int>? problemSize,
        BenchmarkColumns columns,
        bool fft,
        int hardCap)
    {
        while (measured.Count > 0)
        {
            int last = measured.Keys.Max();
            var row = new DispatchBenchmarkRow("grow", "grow", measured.Values.ToList(), columns);
            bool parallelWon = row.SuggestedParallelMin != int.MaxValue;
            if (parallelWon || last >= hardCap)
                return;
            int next = fft ? last * 2 : Math.Min(hardCap, last * 2);
            if (next <= last || measured.ContainsKey(next))
                return;
            measured[next] = TimePoint(next, parallelOk, prepare, problemSize, columns);
        }
    }

    private static bool NearCrossover(DispatchBenchmarkPoint left, DispatchBenchmarkPoint right, BenchmarkColumns columns)
    {
        bool SimdWins(DispatchBenchmarkPoint point) => point.SimdMilliseconds < point.ScalarMilliseconds;
        bool ParallelWins(DispatchBenchmarkPoint point)
        {
            double serial = columns == BenchmarkColumns.SimdAndParallel
                ? point.SimdMilliseconds
                : Math.Min(point.ScalarMilliseconds, point.SimdMilliseconds);
            return point.ParallelMilliseconds < serial;
        }

        if (columns != BenchmarkColumns.SerialAndParallel && SimdWins(left) != SimdWins(right))
            return true;
        if (!double.IsNaN(left.ParallelMilliseconds) && ParallelWins(left) != ParallelWins(right))
            return true;
        return SimdWins(right) || ParallelWins(right);
    }

    private static DispatchBenchmarkPoint TimePoint(
        int n,
        bool parallelOk,
        Func<int, Action> prepare,
        Func<int, int>? problemSize,
        BenchmarkColumns columns)
    {
        var action = prepare(n);
        double scalar;
        double simd;
        if (columns == BenchmarkColumns.SimdAndParallel)
        {
            simd = Time(action, KernelForce.Kind.Simd);
            scalar = simd;
        }
        else if (columns == BenchmarkColumns.SerialAndParallel)
        {
            scalar = Time(action, KernelForce.Kind.Scalar);
            simd = scalar;
        }
        else
        {
            scalar = Time(action, KernelForce.Kind.Scalar);
            simd = Time(action, KernelForce.Kind.Simd);
        }

        double parallel = parallelOk ? Time(action, KernelForce.Kind.Parallel) : double.NaN;
        return new DispatchBenchmarkPoint(problemSize?.Invoke(n) ?? n, scalar, simd, parallel);
    }

    private static double Time(Action action, KernelForce.Kind kind)
    {
        using (KernelForce.Enter(kind))
        {
            for (int i = 0; i < Warmup; i++)
                action();
            var samples = new double[Rounds];
            for (int i = 0; i < Rounds; i++)
            {
                long start = Stopwatch.GetTimestamp();
                action();
                samples[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }

            Array.Sort(samples);
            return samples[Rounds / 2];
        }
    }

    private static int Work(int count, int perItem)
    {
        long total = (long)count * perItem;
        return total > int.MaxValue ? int.MaxValue : (int)total;
    }

    private static int[] FftSizes
    {
        get
        {
            var sizes = new List<int>();
            for (int n = 16; n <= 131_072; n *= 2)
                sizes.Add(n);
            return sizes.ToArray();
        }
    }

    private static int[] ReductionSizes => Powers(32, 131_072, midpoints: true);

    private static int[] FitSizes => Powers(32, 65_536, midpoints: true);

    private static int[] HeavySizes => Powers(32, 1_024, midpoints: true);

    private static int[] MatrixOrders => [8, 16, 24, 32, 48, 64, 96, 128];

    private static int[] Powers(int first, int last, bool midpoints)
    {
        var sizes = new List<int>();
        for (int n = first; n <= last; n *= 2)
        {
            sizes.Add(n);
            if (midpoints && (long)n * 3 / 2 <= last)
                sizes.Add(n * 3 / 2);
        }

        return sizes.ToArray();
    }

    private static Matrix<float> FilledMatrix32(int n)
    {
        var matrix = new Matrix<float>(n, n);
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
                matrix[i, j] = MathF.Sin((i + 1) * (j + 1) * 0.01f);
        }

        return matrix;
    }

    private static Matrix<double> FilledMatrix64(int n)
    {
        var matrix = new Matrix<double>(n, n);
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
                matrix[i, j] = Math.Sin((i + 1) * (j + 1) * 0.01);
        }

        return matrix;
    }

    private static float[] Tone32(int n)
    {
        var values = new float[n];
        for (int i = 0; i < n; i++)
            values[i] = MathF.Sin(i * 0.017f);
        return values;
    }

    private static double[] Tone64(int n)
    {
        var values = new double[n];
        for (int i = 0; i < n; i++)
            values[i] = Math.Sin(i * 0.017);
        return values;
    }

    private static float[] Line32(int n)
    {
        var values = new float[n];
        for (int i = 0; i < n; i++)
            values[i] = i + 1f;
        return values;
    }

    private static double[] Line64(int n)
    {
        var values = new double[n];
        for (int i = 0; i < n; i++)
            values[i] = i + 1d;
        return values;
    }

    private static float[] Positive(float[] values)
    {
        for (int i = 0; i < values.Length; i++)
            values[i] = MathF.Abs(values[i]) + 0.1f;
        return values;
    }

    private static double[] Positive(double[] values)
    {
        for (int i = 0; i < values.Length; i++)
            values[i] = Math.Abs(values[i]) + 0.1;
        return values;
    }
}

enum BenchmarkColumns
{
    Three,
    SimdAndParallel,
    SerialAndParallel
}

/// <summary>One sized timing of the three kernels.</summary>
/// <param name="Size">Specifies the input size that was timed.</param>
/// <param name="ScalarMilliseconds">Specifies the scalar kernel's elapsed time, in milliseconds.</param>
/// <param name="SimdMilliseconds">Specifies the SIMD kernel's elapsed time, in milliseconds.</param>
/// <param name="ParallelMilliseconds">Specifies the parallel kernel's elapsed time, in milliseconds.</param>
public readonly record struct DispatchBenchmarkPoint(int Size, double ScalarMilliseconds, double SimdMilliseconds, double ParallelMilliseconds);

/// <summary>Timings and suggested cut points for one entry and one precision.</summary>
public sealed class DispatchBenchmarkRow
{
    internal DispatchBenchmarkRow(string key, string precision, IReadOnlyList<DispatchBenchmarkPoint> points)
        : this(key, precision, points, BenchmarkColumns.Three)
    {
    }

    internal DispatchBenchmarkRow(string key, string precision, IReadOnlyList<DispatchBenchmarkPoint> points, BenchmarkColumns columns)
    {
        Key = key;
        Precision = precision;
        Points = points;
        Complete = points.Count > 0 && points.All(point => ColumnsFinite(point, columns));
        SuggestedSimdMin = Complete
            ? columns == BenchmarkColumns.SerialAndParallel
                ? 0
                : Suggest(points, columns == BenchmarkColumns.SimdAndParallel
                    ? static point => point.SimdMilliseconds > 0
                    : static point => point.SimdMilliseconds < point.ScalarMilliseconds)
            : int.MaxValue;
        SuggestedParallelMin = Complete
            ? Suggest(points, point =>
            {
                double serial = columns == BenchmarkColumns.SimdAndParallel
                    ? point.SimdMilliseconds
                    : Math.Min(point.ScalarMilliseconds, point.SimdMilliseconds);
                return point.ParallelMilliseconds < serial;
            })
            : int.MaxValue;
        if (columns == BenchmarkColumns.SimdAndParallel)
            SuggestedSimdMin = 0;
    }

    /// <summary>Catalog key, such as <see cref="DispatchKeys.FftComplex"/>.</summary>
    public string Key { get; }

    /// <summary><c>float</c>, <c>double</c>, or <c>shared</c> for <c>foreach</c>.</summary>
    public string Precision { get; }

    /// <summary>Every measured size, including the slower kernels.</summary>
    public IReadOnlyList<DispatchBenchmarkPoint> Points { get; }

    /// <summary>True when every required timing column was measured.</summary>
    public bool Complete { get; }

    /// <summary>Suggested SIMD line. <see cref="int.MaxValue"/> when SIMD never stays ahead.</summary>
    public int SuggestedSimdMin { get; }

    /// <summary>Suggested parallel line. <see cref="int.MaxValue"/> when parallel never stays ahead.</summary>
    public int SuggestedParallelMin { get; }

    static bool ColumnsFinite(DispatchBenchmarkPoint point, BenchmarkColumns columns)
    {
        if (double.IsNaN(point.ParallelMilliseconds) || double.IsInfinity(point.ParallelMilliseconds))
            return false;
        if (columns != BenchmarkColumns.SimdAndParallel && (point.ScalarMilliseconds < 0 || double.IsNaN(point.ScalarMilliseconds)))
            return false;
        if (columns != BenchmarkColumns.SerialAndParallel && (point.SimdMilliseconds < 0 || double.IsNaN(point.SimdMilliseconds)))
            return false;
        return true;
    }

    private static int Suggest(IReadOnlyList<DispatchBenchmarkPoint> points, Func<DispatchBenchmarkPoint, bool> faster)
    {
        for (int i = 0; i < points.Count; i++)
        {
            bool stable = true;
            for (int j = i; j < points.Count; j++)
            {
                if (!faster(points[j]))
                {
                    stable = false;
                    break;
                }
            }

            if (!stable)
                continue;
            return i == 0 ? 0 : points[i].Size;
        }

        return int.MaxValue;
    }
}

/// <summary>The full benchmark. Installing <see cref="Profile"/> is the host's choice.</summary>
public sealed class DispatchBenchmarkReport
{
    internal DispatchBenchmarkReport(IReadOnlyList<DispatchBenchmarkRow> rows, DispatchProfile profile)
    {
        Rows = rows;
        Profile = profile;
    }

    /// <summary>One row per entry and precision.</summary>
    public IReadOnlyList<DispatchBenchmarkRow> Rows { get; }

    /// <summary>True when every row has all required timing columns.</summary>
    public bool CanInstall => Profile.Installable;

    /// <summary>Suggested cut points. <see cref="DispatchCuts.UseProfile"/> rejects this when <see cref="CanInstall"/> is false.</summary>
    public DispatchProfile Profile { get; }
}
