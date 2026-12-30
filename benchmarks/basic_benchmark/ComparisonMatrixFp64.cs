using BenchmarkDotNet.Attributes;
using MathNet.Numerics.LinearAlgebra.Double;
using Vorcyc.Mathematics.LinearAlgebra;

namespace basic_benchmark;

[MemoryDiagnoser]
public class ComparisonMatrixFp64
{
    [Params(32, 64, 128, 256, 512)]
    public int N;

    private MatrixFp64 _vorcycA = null!;
    private MatrixFp64 _vorcycB = null!;
    private DenseMatrix _mathNetA = null!;
    private DenseMatrix _mathNetB = null!;

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        _vorcycA = new MatrixFp64(N, N);
        _vorcycB = new MatrixFp64(N, N);
        _mathNetA = new DenseMatrix(N, N);
        _mathNetB = new DenseMatrix(N, N);
        for (int i = 0; i < N; i++)
        {
            for (int j = 0; j < N; j++)
            {
                double a = random.NextDouble();
                double b = random.NextDouble();
                _vorcycA[i, j] = a;
                _vorcycB[i, j] = b;
                _mathNetA[i, j] = a;
                _mathNetB[i, j] = b;
            }
        }
    }

    [Benchmark]
    public Matrix<double> VorcycMultiply() => Matrix<double>.Multiply(_vorcycA, _vorcycB);

    [Benchmark]
    public DenseMatrix MathNetMultiply() => _mathNetA * _mathNetB;
}
