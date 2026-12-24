using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>Double-precision complex discrete signal. The type inherits <see cref="ComplexDiscreteSignal{T}"/> of <see cref="double"/>.</summary>
public class ComplexDiscreteSignalFp64 : ComplexDiscreteSignal<double>
{
    /// <summary>Wraps real and imaginary sample arrays.</summary>
    /// <param name="samplingRate">Sampling rate.</param>
    /// <param name="real">Real parts.</param>
    /// <param name="imag">Imaginary parts.</param>
    /// <param name="allocateNew">When true, copies the sample arrays.</param>
    public ComplexDiscreteSignalFp64(int samplingRate, double[] real, double[]? imag = null, bool allocateNew = false)
        : base(samplingRate, real, imag, allocateNew)
    {
    }

    /// <summary>Copies real and imaginary sample sequences.</summary>
    public ComplexDiscreteSignalFp64(int samplingRate, IEnumerable<double> real, IEnumerable<double>? imag = null)
        : base(samplingRate, real, imag)
    {
    }

    /// <summary>Copies complex samples.</summary>
    public ComplexDiscreteSignalFp64(int samplingRate, IEnumerable<Complex<double>> samples)
        : base(samplingRate, samples)
    {
    }

    /// <summary>Creates a signal filled with one complex value.</summary>
    public ComplexDiscreteSignalFp64(int samplingRate, int length, double real = default, double imag = default)
        : base(samplingRate, length, real, imag)
    {
    }

    /// <summary>Creates a real-valued signal from samples divided by <paramref name="normalizeFactor"/>.</summary>
    public ComplexDiscreteSignalFp64(int samplingRate, IEnumerable<double> samples, double? normalizeFactor = null)
        : base(samplingRate, samples, normalizeFactor)
    {
    }
}
