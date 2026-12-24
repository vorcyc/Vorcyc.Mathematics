using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals.Generators;

/// <summary>Sinusoid with phase stored in <typeparamref name="T"/>. <see cref="NextSample"/> is a recurrence and is not split across time.</summary>
/// <remarks>
/// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from a double phase cast back to <c>float</c>. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class SineOscillator<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    int _n;

    /// <summary>Sampling rate in Hz.</summary>
    public T SamplingRate { get; set; }

    /// <summary>Frequency in Hz.</summary>
    public T Frequency { get; set; }

    /// <summary>Lower output level.</summary>
    public T Min { get; set; }

    /// <summary>Upper output level.</summary>
    public T Max { get; set; }

    /// <summary>Initial phase in radians.</summary>
    public T Phase { get; set; }

    /// <summary>Creates an oscillator at 44.1 kHz, 100 Hz, range [-1, 1].</summary>
    public SineOscillator()
    {
        SamplingRate = T.CreateTruncating(44100d);
        Frequency = T.CreateTruncating(100d);
        Min = -T.One;
        Max = T.One;
        Phase = T.Zero;
    }

    /// <summary>Next sample. The phase index advances by one and is not parallelized.</summary>
    public T NextSample()
    {
        T angle = T.CreateChecked(2) * T.Pi * Frequency / SamplingRate * T.CreateTruncating(_n) + Phase;
        T sample = T.Sin(angle);
        sample = Min + (Max - Min) * (T.One + sample) / T.CreateChecked(2);
        _n++;
        return sample;
    }

    /// <summary>Restarts the sample index.</summary>
    public void Reset() => _n = 0;
}

/// <summary>Cosine oscillator with phase stored in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <para><c>float</c> phase loses its fraction after about 2^24 samples. Power sums, least squares, inverse correlation, and Kalman covariance stay in the chosen type.</para>
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// </remarks>
public sealed class CosineOscillator<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    int _n;

    /// <summary>Sampling rate in Hz.</summary>
    public T SamplingRate { get; set; }

    /// <summary>Frequency in Hz.</summary>
    public T Frequency { get; set; }

    /// <summary>Lower output level.</summary>
    public T Min { get; set; }

    /// <summary>Upper output level.</summary>
    public T Max { get; set; }

    /// <summary>Initial phase in radians.</summary>
    public T Phase { get; set; }

    /// <summary>Creates an oscillator at 44.1 kHz, 100 Hz, range [-1, 1].</summary>
    public CosineOscillator()
    {
        SamplingRate = T.CreateTruncating(44100d);
        Frequency = T.CreateTruncating(100d);
        Min = -T.One;
        Max = T.One;
        Phase = T.Zero;
    }

    /// <summary>Next sample.</summary>
    public T NextSample()
    {
        T angle = T.CreateChecked(2) * T.Pi * Frequency / SamplingRate * T.CreateTruncating(_n) + Phase;
        T sample = T.Cos(angle);
        sample = Min + (Max - Min) * (T.One + sample) / T.CreateChecked(2);
        _n++;
        return sample;
    }

    /// <summary>Restarts the sample index.</summary>
    public void Reset() => _n = 0;
}

/// <summary>Square oscillator. The period is <typeparamref name="T"/>, so a <c>float</c> period loses the sample index after about 2^24.</summary>
public sealed class SquareOscillator<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    int _n;
    T _cycles = T.One;

    /// <summary>Sampling rate in Hz.</summary>
    public T SamplingRate
    {
        get => _samplingRate;
        set
        {
            _samplingRate = value;
            UpdateCycles();
        }
    }
    T _samplingRate;

    /// <summary>Frequency in Hz.</summary>
    public T Frequency
    {
        get => _frequency;
        set
        {
            _frequency = value;
            UpdateCycles();
        }
    }
    T _frequency;

    /// <summary>Lower output level.</summary>
    public T Min { get; set; }

    /// <summary>Upper output level.</summary>
    public T Max { get; set; }

    /// <summary>Stored phase. The square formula uses the sample index, not this value.</summary>
    public T Phase { get; set; }

    /// <summary>Creates a 44.1 kHz, 100 Hz square oscillator on [Min, Max].</summary>
    public SquareOscillator()
    {
        Min = -T.One;
        Max = T.One;
        Phase = T.Zero;
        _samplingRate = T.CreateTruncating(44100d);
        _frequency = T.CreateTruncating(100d);
        UpdateCycles();
    }

    /// <summary>Next sample.</summary>
    public T NextSample()
    {
        T x = T.CreateTruncating(_n) % _cycles;
        T sample = x < _cycles / T.CreateChecked(2) ? Max : Min;
        _n++;
        return sample;
    }

    /// <summary>Restarts the sample index.</summary>
    public void Reset() => _n = 0;

    void UpdateCycles()
    {
        _cycles = _samplingRate / _frequency;
        if (_cycles < T.One)
            _cycles = T.One;
    }
}

/// <summary>Sawtooth oscillator with the cycle length stored in <typeparamref name="T"/>.</summary>
public sealed class SawtoothOscillator<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    int _n;
    T _cycles = T.One;

    /// <summary>Sampling rate in Hz.</summary>
    public T SamplingRate
    {
        get => _samplingRate;
        set
        {
            _samplingRate = value;
            UpdateCycles(resetPhase: true);
        }
    }
    T _samplingRate;

    /// <summary>Frequency in Hz.</summary>
    public T Frequency
    {
        get => _frequency;
        set
        {
            _frequency = value;
            UpdateCycles(resetPhase: true);
        }
    }
    T _frequency;

    /// <summary>Lower output level.</summary>
    public T Min { get; set; }

    /// <summary>Upper output level.</summary>
    public T Max { get; set; }

    /// <summary>Stored phase. The ramp uses the sample index.</summary>
    public T Phase { get; set; }

    /// <summary>Creates a 44.1 kHz, 100 Hz sawtooth on [Min, Max].</summary>
    public SawtoothOscillator()
    {
        Min = -T.One;
        Max = T.One;
        Phase = T.Zero;
        _samplingRate = T.CreateTruncating(44100d);
        _frequency = T.CreateTruncating(100d);
        UpdateCycles(resetPhase: true);
    }

    /// <summary>Next sample.</summary>
    public T NextSample()
    {
        T x = T.CreateTruncating(_n) % _cycles;
        T sample = Min + (Max - Min) * (x / _cycles);
        _n++;
        return sample;
    }

    /// <summary>Restarts halfway through a cycle, matching <see cref="SawtoothOscillatorFp32"/>.</summary>
    public void Reset() => _n = int.CreateTruncating(_cycles / T.CreateChecked(2));

    void UpdateCycles(bool resetPhase)
    {
        _cycles = _samplingRate / _frequency;
        if (_cycles < T.One)
            _cycles = T.One;
        if (resetPhase)
            _n = int.CreateTruncating(_cycles / T.CreateChecked(2));
    }
}

/// <summary>Triangle oscillator with the cycle length stored in <typeparamref name="T"/>.</summary>
public sealed class TriangleOscillator<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    int _n;
    T _cycles = T.One;

    /// <summary>Sampling rate in Hz.</summary>
    public T SamplingRate
    {
        get => _samplingRate;
        set
        {
            _samplingRate = value;
            UpdateCycles(resetPhase: true);
        }
    }
    T _samplingRate;

    /// <summary>Frequency in Hz.</summary>
    public T Frequency
    {
        get => _frequency;
        set
        {
            _frequency = value;
            UpdateCycles(resetPhase: true);
        }
    }
    T _frequency;

    /// <summary>Lower output level.</summary>
    public T Min { get; set; }

    /// <summary>Upper output level.</summary>
    public T Max { get; set; }

    /// <summary>Stored phase.</summary>
    public T Phase { get; set; }

    /// <summary>Creates a 44.1 kHz, 100 Hz triangle on [Min, Max].</summary>
    public TriangleOscillator()
    {
        Min = -T.One;
        Max = T.One;
        Phase = T.Zero;
        _samplingRate = T.CreateTruncating(44100d);
        _frequency = T.CreateTruncating(100d);
        UpdateCycles(resetPhase: true);
    }

    /// <summary>Next sample.</summary>
    public T NextSample()
    {
        T x = T.CreateTruncating(_n) % _cycles;
        T half = _cycles / T.CreateChecked(2);
        T two = T.CreateChecked(2);
        T sample = x < half
            ? Min + two * x * (Max - Min) / _cycles
            : Max + two * (x - half) * (Min - Max) / _cycles;
        _n++;
        return sample;
    }

    /// <summary>Restarts a quarter cycle in, matching <see cref="TriangleOscillatorFp32"/>.</summary>
    public void Reset() => _n = int.CreateTruncating(_cycles / T.CreateChecked(4));

    void UpdateCycles(bool resetPhase)
    {
        _cycles = _samplingRate / _frequency;
        if (_cycles < T.One)
            _cycles = T.One;
        if (resetPhase)
            _n = int.CreateTruncating(_cycles / T.CreateChecked(4));
    }
}

/// <summary>Linear chirp with phase stored in <typeparamref name="T"/>.</summary>
public sealed class ChirpOscillator<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    int _n;

    /// <summary>Sampling rate in Hz.</summary>
    public T SamplingRate { get; set; }

    /// <summary>Samples per chirp. Zero means the index does not wrap.</summary>
    public int Length { get; set; }

    /// <summary>Lower output level.</summary>
    public T Min { get; set; }

    /// <summary>Upper output level.</summary>
    public T Max { get; set; }

    /// <summary>Start frequency in Hz.</summary>
    public T StartFrequency { get; set; }

    /// <summary>End frequency in Hz.</summary>
    public T EndFrequency { get; set; }

    /// <summary>Creates a 100 Hz to 1 kHz chirp at 44.1 kHz.</summary>
    public ChirpOscillator()
    {
        SamplingRate = T.CreateTruncating(44100d);
        Min = -T.One;
        Max = T.One;
        StartFrequency = T.CreateTruncating(100d);
        EndFrequency = T.CreateTruncating(1000d);
    }

    /// <summary>Next sample. The index advances serially.</summary>
    public T NextSample()
    {
        int cycleLength = Length > 0 ? Length : 1;
        T k = (EndFrequency - StartFrequency) / T.CreateTruncating(cycleLength);
        T n = T.CreateTruncating(_n);
        T sample = T.Cos(T.CreateChecked(2) * T.Pi * (StartFrequency / SamplingRate + k * n) * n / SamplingRate);
        sample = Min + (Max - Min) * (T.One + sample) / T.CreateChecked(2);
        if (Length > 0 && ++_n == Length)
            _n = 0;
        else if (Length <= 0)
            _n++;
        return sample;
    }

    /// <summary>Restarts the sample index.</summary>
    public void Reset() => _n = 0;
}
