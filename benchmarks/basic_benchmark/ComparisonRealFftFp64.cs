using System.Numerics;
using BenchmarkDotNet.Attributes;
using MathNet.Numerics.IntegralTransforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace basic_benchmark;

[MemoryDiagnoser]
public class ComparisonRealFftFp64
{
    [Params(256, 1024, 4096, 16384, 65536)]
    public int N;

    private double[] _input = [];
    private double[] _re = [];
    private double[] _im = [];
    private double[] _mathNet = [];
    private double[] _mathNetWork = [];
    private Complex[] _fftwOut = [];
    private RealFftFp64 _fft = null!;
    private FftwRealPlanFp64 _fftw = null!;

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        _input = new double[N];
        _re = new double[N];
        _im = new double[N];
        _mathNet = new double[N + 2];
        _mathNetWork = new double[N + 2];
        _fftwOut = new Complex[(N / 2) + 1];
        for (int i = 0; i < N; i++)
            _input[i] = random.NextDouble();

        _fft = new RealFftFp64(N);
        _fftw = new FftwRealPlanFp64(_input, _fftwOut);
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
