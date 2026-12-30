using BenchmarkDotNet.Attributes;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Double;
using Vorcyc.Mathematics.LinearAlgebra;

namespace basic_benchmark;

[MemoryDiagnoser]
public class ComparisonSolveFp64
{
    [Params(32, 64, 128, 256)]
    public int N;

    private MatrixFp64 _vorcycA = null!;
    private double[] _vorcycB = [];
    private DenseMatrix _mathNetA = null!;
    private Vector<double> _mathNetB = null!;

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        _vorcycA = new MatrixFp64(N, N);
        _mathNetA = new DenseMatrix(N, N);
        _vorcycB = new double[N];
        var mathNetB = new double[N];
        for (int i = 0; i < N; i++)
        {
            _vorcycB[i] = random.NextDouble();
            mathNetB[i] = _vorcycB[i];
            for (int j = 0; j < N; j++)
            {
                double value = random.NextDouble();
                if (i == j)
                    value += N;
                _vorcycA[i, j] = value;
                _mathNetA[i, j] = value;
            }
        }

        _mathNetB = DenseVector.OfArray(mathNetB);
    }

    [Benchmark]
    public double[] VorcycSolve() => _vorcycA.Solve(_vorcycB);

    [Benchmark]
    public Vector<double> MathNetSolve() => _mathNetA.Solve(_mathNetB);
}
