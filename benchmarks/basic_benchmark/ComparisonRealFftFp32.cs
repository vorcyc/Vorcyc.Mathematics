using BenchmarkDotNet.Attributes;
using MathNet.Numerics.IntegralTransforms;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace basic_benchmark;

[MemoryDiagnoser]
public class ComparisonRealFftFp32
{
    [Params(256, 1024, 4096, 16384, 65536)]
    public int N;

    private float[] _input = [];
    private float[] _re = [];
    private float[] _im = [];
    private float[] _mathNet = [];
    private float[] _mathNetWork = [];
    private ComplexFp32[] _fftwOut = [];
    private RealFftFp32 _fft = null!;
    private FftwRealPlanFp32 _fftw = null!;

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        _input = new float[N];
        _re = new float[N];
        _im = new float[N];
        _mathNet = new float[N + 2];
        _mathNetWork = new float[N + 2];
        _fftwOut = new ComplexFp32[(N / 2) + 1];
        for (int i = 0; i < N; i++)
            _input[i] = (float)random.NextDouble();

        _fft = new RealFftFp32(N);
        _fftw = new FftwRealPlanFp32(_input, _fftwOut);
    }

    [GlobalCleanup]
    public void Cleanup() => _fftw.Dispose();

    [Benchmark(OperationsPerInvoke = 1024)]
    public void Vorcyc()
    {
        for (int i = 0; i < 1024; i++)
            _fft.Direct(_input, _re, _im);
    }

    [Benchmark(OperationsPerInvoke = 1024)]
    public void MathNet()
    {
        for (int i = 0; i < 1024; i++)
        {
            Array.Copy(_input, _mathNetWork, N);
            Fourier.ForwardReal(_mathNetWork, N, FourierOptions.Default);
        }
    }

    [Benchmark(OperationsPerInvoke = 1024)]
    public void Fftw()
    {
        for (int i = 0; i < 1024; i++)
            _fftw.Execute();
    }
}
