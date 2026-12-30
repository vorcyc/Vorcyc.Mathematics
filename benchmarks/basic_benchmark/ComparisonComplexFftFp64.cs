using System.Numerics;
using BenchmarkDotNet.Attributes;
using MathNet.Numerics.IntegralTransforms;
using Vorcyc.Mathematics.Extensions.FFTW.Interop;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace basic_benchmark;

[MemoryDiagnoser]
public class ComparisonComplexFftFp64
{
    [Params(256, 1024, 4096, 16384, 65536)]
    public int N;

    private double[] _re = [];
    private double[] _im = [];
    private double[] _reWork = [];
    private double[] _imWork = [];
    private Complex[] _mathNet = [];
    private Complex[] _mathNetWork = [];
    private Complex[] _fftwIn = [];
    private Complex[] _fftwOut = [];
    private FftFp64 _fft = null!;
    private FftwComplexPlanFp64 _fftw = null!;

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        _re = new double[N];
        _im = new double[N];
        _reWork = new double[N];
        _imWork = new double[N];
        _mathNet = new Complex[N];
        _mathNetWork = new Complex[N];
        _fftwIn = new Complex[N];
        _fftwOut = new Complex[N];
        for (int i = 0; i < N; i++)
        {
            double re = random.NextDouble();
            double im = random.NextDouble();
            _re[i] = re;
            _im[i] = im;
            _mathNet[i] = new Complex(re, im);
            _fftwIn[i] = new Complex(re, im);
        }

        _fft = new FftFp64(N);
        _fftw = new FftwComplexPlanFp64(_fftwIn, _fftwOut, fftw_direction.Forward);
    }

    [GlobalCleanup]
    public void Cleanup() => _fftw.Dispose();

    [Benchmark(OperationsPerInvoke = 1024)]
    public void Vorcyc()
    {
        for (int i = 0; i < 1024; i++)
        {
            Array.Copy(_re, _reWork, N);
            Array.Copy(_im, _imWork, N);
            _fft.Direct(_reWork, _imWork);
        }
    }

    [Benchmark(OperationsPerInvoke = 1024)]
    public void MathNet()
    {
        for (int i = 0; i < 1024; i++)
        {
            Array.Copy(_mathNet, _mathNetWork, N);
            Fourier.Forward(_mathNetWork, FourierOptions.Default);
        }
    }

    [Benchmark(OperationsPerInvoke = 1024)]
    public void Fftw()
    {
        for (int i = 0; i < 1024; i++)
            _fftw.Execute();
    }
}
