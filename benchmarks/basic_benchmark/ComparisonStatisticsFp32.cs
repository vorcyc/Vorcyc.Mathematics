using BenchmarkDotNet.Attributes;
using MathNet.Numerics.LinearAlgebra.Single;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.Statistics;
using LinqEnumerable = System.Linq.Enumerable;

namespace basic_benchmark;

[MemoryDiagnoser]
public class ComparisonStatisticsFp32
{
    [Params(10_000, 100_000, 1_000_000)]
    public int N;

    private float[] _a = [];
    private float[] _b = [];
    private DenseVector _mathNetA = null!;
    private DenseVector _mathNetB = null!;

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        _a = new float[N];
        _b = new float[N];
        for (int i = 0; i < N; i++)
        {
            _a[i] = (float)random.NextDouble();
            _b[i] = (float)random.NextDouble();
        }

        _mathNetA = DenseVector.OfArray(_a);
        _mathNetB = DenseVector.OfArray(_b);
    }

    [Benchmark]
    public float VorcycSum() => _a.AsSpan().Sum();

    [Benchmark]
    public float LinqSum() => LinqEnumerable.Sum(_a);

    [Benchmark]
    public float VorcycMean() => _a.AsSpan().Average();

    [Benchmark]
    public double MathNetMean() => MathNet.Numerics.Statistics.Statistics.Mean(_a);

    [Benchmark]
    public (float average, float variance) VorcycVariance() => _a.AsSpan().Variance();

    [Benchmark]
    public double MathNetVariance() => MathNet.Numerics.Statistics.Statistics.Variance(_a);

    [Benchmark]
    public float VorcycStdDev() => _a.AsSpan().StandardDeviation();

    [Benchmark]
    public double MathNetStdDev() => MathNet.Numerics.Statistics.Statistics.StandardDeviation(_a);

    [Benchmark]
    public float VorcycDot() => VectorSpan.Dot(_a, _b, null);

    [Benchmark]
    public float MathNetDot() => _mathNetA.DotProduct(_mathNetB);
}
