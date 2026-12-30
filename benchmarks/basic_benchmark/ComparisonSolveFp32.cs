using BenchmarkDotNet.Attributes;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Single;
using Vorcyc.Mathematics.LinearAlgebra;

namespace basic_benchmark;

[MemoryDiagnoser]
public class ComparisonSolveFp32
{
    [Params(32, 64, 128, 256)]
    public int N;

    private MatrixFp32 _vorcycA = null!;
    private float[] _vorcycB = [];
    private DenseMatrix _mathNetA = null!;
    private Vector<float> _mathNetB = null!;

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        _vorcycA = new MatrixFp32(N, N);
        _mathNetA = new DenseMatrix(N, N);
        _vorcycB = new float[N];
        var mathNetB = new float[N];
        for (int i = 0; i < N; i++)
        {
            _vorcycB[i] = (float)random.NextDouble();
            mathNetB[i] = _vorcycB[i];
            for (int j = 0; j < N; j++)
            {
                float value = (float)random.NextDouble();
                if (i == j)
                    value += N;
                _vorcycA[i, j] = value;
                _mathNetA[i, j] = value;
            }
        }

        _mathNetB = DenseVector.OfArray(mathNetB);
    }

    [Benchmark]
    public float[] VorcycSolve() => _vorcycA.Solve(_vorcycB);

    [Benchmark]
    public Vector<float> MathNetSolve() => _mathNetA.Solve(_mathNetB);
}
