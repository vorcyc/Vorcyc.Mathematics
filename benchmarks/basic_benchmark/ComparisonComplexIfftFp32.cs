using BenchmarkDotNet.Attributes;
using MathNet.Numerics;
using MathNet.Numerics.IntegralTransforms;
using Vorcyc.Mathematics.Extensions.FFTW.Interop;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace basic_benchmark;

[MemoryDiagnoser]
public class ComparisonComplexIfftFp32
{
    [Params(256, 1024, 4096, 16384, 65536)]
    public int N;

    private float[] _re = [];
    private float[] _im = [];
    private float[] _reWork = [];
    private float[] _imWork = [];
    private Complex32[] _mathNet = [];
    private Complex32[] _mathNetWork = [];
    private ComplexFp32[] _fftwIn = [];
    private ComplexFp32[] _fftwOut = [];
    private FftFp32 _fft = null!;
    private FftwComplexPlanFp32 _fftw = null!;

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        _re = new float[N];
        _im = new float[N];
        _reWork = new float[N];
        _imWork = new float[N];
        _mathNet = new Complex32[N];
        _mathNetWork = new Complex32[N];
        _fftwIn = new ComplexFp32[N];
        _fftwOut = new ComplexFp32[N];
        for (int i = 0; i < N; i++)
        {
            float re = (float)random.NextDouble();
            float im = (float)random.NextDouble();
            _re[i] = re;
            _im[i] = im;
            _mathNet[i] = new Complex32(re, im);
            _fftwIn[i] = new ComplexFp32(re, im);
        }

        _fft = new FftFp32(N);
        _fftw = new FftwComplexPlanFp32(_fftwIn, _fftwOut, fftw_direction.Backward);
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
            _fft.Inverse(_reWork, _imWork);
        }
    }

    [Benchmark(OperationsPerInvoke = 1024)]
    public void MathNet()
    {
        for (int i = 0; i < 1024; i++)
        {
            Array.Copy(_mathNet, _mathNetWork, N);
            Fourier.Inverse(_mathNetWork, FourierOptions.Default);
        }
    }

    [Benchmark(OperationsPerInvoke = 1024)]
    public void Fftw()
    {
        for (int i = 0; i < 1024; i++)
            _fftw.Execute();
    }
}
