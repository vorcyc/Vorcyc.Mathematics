using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>Double-precision time-domain signal that forwards to <see cref="Signal{T}"/> of <see cref="double"/>.</summary>
public sealed class SignalFp64 : IEquatable<SignalFp64>
{
    readonly Signal<double> _signal;

    /// <summary>Allocates a zero signal.</summary>
    public SignalFp64(int sampleCount, double samplingRate)
    {
        _signal = new Signal<double>(sampleCount, samplingRate);
    }

    /// <summary>Allocates a signal that covers <paramref name="duration"/>.</summary>
    public SignalFp64(TimeSpan duration, double samplingRate)
    {
        _signal = new Signal<double>(duration, samplingRate);
    }

    SignalFp64(Signal<double> signal) => _signal = signal;

    /// <summary>Sample storage.</summary>
    public Span<double> Samples => _signal.Samples;

    /// <summary>Number of samples.</summary>
    public int Length => _signal.Length;

    /// <summary>Sampling rate in hertz.</summary>
    public double SamplingRate => _signal.SamplingRate;

    /// <summary>Duration at <see cref="SamplingRate"/>.</summary>
    public TimeSpan Duration => _signal.Duration;

    /// <summary>Sampling period in seconds.</summary>
    public double Period => _signal.Period;

    /// <summary>Peak-to-peak amplitude.</summary>
    public double Amplitude => _signal.Amplitude;

    /// <summary>Sum of squares.</summary>
    public double TotalPower => _signal.TotalPower;

    /// <summary>Mean square.</summary>
    public double AveragePower => _signal.AveragePower;

    /// <summary>Same as <see cref="TotalPower"/>.</summary>
    public double TotalEnergy => _signal.TotalEnergy;

    /// <summary>Same as <see cref="AveragePower"/>.</summary>
    public double AverageEnergy => _signal.AverageEnergy;

    /// <summary>Root-mean-square.</summary>
    public double Rms => _signal.Rms;

    /// <summary>Zero-crossing rate.</summary>
    public double ZeroCrossingRate => _signal.ZeroCrossingRate;

    /// <summary>Normalized Shannon entropy.</summary>
    public double Entropy => _signal.Entropy;

    /// <summary>Entropy with the given bin count.</summary>
    public double GetEntropy(int binCount = 32) => _signal.GetEntropy(binCount);

    /// <summary>Sample at <paramref name="index"/>.</summary>
    public double this[int index]
    {
        get => _signal[index];
        set => _signal[index] = value;
    }

    /// <summary>Zero-copy view of a sample range.</summary>
    public SignalSegment<double>? this[int start, int length, bool throwException = false]
        => _signal[start, length, throwException];

    /// <summary>Zero-copy view of a range.</summary>
    public SignalSegment<double>? this[Range range, bool throwException = false]
        => _signal[range, throwException];

    /// <summary>Zero-copy view of a time range.</summary>
    public SignalSegment<double>? this[TimeSpan startTime, TimeSpan duration, bool throwException = false]
        => _signal[startTime, duration, throwException];

    /// <summary>Drops cached statistics after an in-place edit.</summary>
    public void NotifySamplesModified() => _signal.NotifySamplesModified();

    /// <summary>Unit impulse.</summary>
    public static SignalFp64 Unit(int length, double samplingRate = 1d) => new(Signal<double>.Unit(length, samplingRate));

    /// <summary>Constant signal.</summary>
    public static SignalFp64 Constant(double value, int length, double samplingRate = 1d) => new(Signal<double>.Constant(value, length, samplingRate));

    /// <summary>Copies samples.</summary>
    public static SignalFp64 FromCopy(ReadOnlySpan<double> samples, double samplingRate) => new(Signal<double>.FromCopy(samples, samplingRate));

    /// <summary>Copies samples.</summary>
    public static SignalFp64 FromCopy(double[] samples, double samplingRate) => new(Signal<double>.FromCopy(samples, samplingRate));

    /// <summary>Copies a segment.</summary>
    public static SignalFp64 FromCopy(ArraySegment<double> segment, double samplingRate) => new(Signal<double>.FromCopy(segment, samplingRate));

    /// <summary>Copy of the whole signal.</summary>
    public SignalFp64 Clone() => new(_signal.Clone());

    /// <summary>Copy of a range.</summary>
    public SignalFp64 CloneRange(int start, int length) => new(_signal.CloneRange(start, length));

    /// <summary>Copy of a range.</summary>
    public SignalFp64 CloneRange(Range range) => new(_signal.CloneRange(range));

    /// <summary>Fills this signal from a waveform.</summary>
    public void GenerateWave(WaveShape shape, double frequency, Behaviour behaviour = Behaviour.Replace, ComputingContext? context = null)
        => _signal.GenerateWave(shape, frequency, behaviour, context);

    /// <summary>Real FFT of this signal.</summary>
    public FrequencyDomain<double> TransformToFrequencyDomain(ComputingContext? context = null, WindowType? window = null)
        => _signal.TransformToFrequencyDomain(context, window);

    /// <summary>Band-limited resample.</summary>
    public SignalFp64 Resample(double destinationSamplingRate, FirFilter<double>? filter = null, int order = 15, ComputingContext? context = null)
        => new(_signal.Resample(destinationSamplingRate, filter, order, context));

    /// <summary>Returns the generic signal that stores the same samples.</summary>
    public Signal<double> ToGeneric() => _signal;

    /// <summary>Wraps an existing generic signal without copying.</summary>
    public static SignalFp64 FromGeneric(Signal<double> signal)
    {
        ArgumentNullException.ThrowIfNull(signal);
        return new SignalFp64(signal);
    }

    /// <inheritdoc />
    public bool Equals(SignalFp64? other) => other is not null && _signal.Equals(other._signal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is SignalFp64 other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _signal.GetHashCode();

    /// <inheritdoc />
    public override string ToString() => _signal.ToString();

    /// <summary>Adds a constant.</summary>
    public static SignalFp64 operator +(SignalFp64 left, double right) => new(left._signal + right);

    /// <summary>Adds two signals.</summary>
    public static SignalFp64 operator +(SignalFp64 left, SignalFp64 right) => new(left._signal + right._signal);

    /// <summary>Subtracts a constant.</summary>
    public static SignalFp64 operator -(SignalFp64 left, double right) => new(left._signal - right);

    /// <summary>Subtracts two signals.</summary>
    public static SignalFp64 operator -(SignalFp64 left, SignalFp64 right) => new(left._signal - right._signal);

    /// <summary>Scales a signal.</summary>
    public static SignalFp64 operator *(SignalFp64 left, double right) => new(left._signal * right);

    /// <summary>Multiplies two signals.</summary>
    public static SignalFp64 operator *(SignalFp64 left, SignalFp64 right) => new(left._signal * right._signal);

    /// <summary>Divides by a constant.</summary>
    public static SignalFp64 operator /(SignalFp64 left, double right) => new(left._signal / right);

    /// <summary>Value equality.</summary>
    public static bool operator ==(SignalFp64? left, SignalFp64? right)
        => left is null ? right is null : left.Equals(right);

    /// <summary>Value inequality.</summary>
    public static bool operator !=(SignalFp64? left, SignalFp64? right) => !(left == right);
}
