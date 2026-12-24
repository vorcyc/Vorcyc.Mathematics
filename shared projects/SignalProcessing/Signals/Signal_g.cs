using System.Numerics;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>
/// Time-domain signal stored in <typeparamref name="T"/>. Sampling rate is hertz as <see cref="double"/> and is converted once at the start of a sample loop.
/// </summary>
/// <typeparam name="T">IEEE-754 sample type.</typeparam>
public sealed class Signal<T> : IEquatable<Signal<T>>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    readonly T[] _samples;
    readonly double _samplingRate;
    T? _amplitude;
    T? _totalPower;
    T? _rms;
    T? _zeroCrossingRate;
    T? _entropy;

    /// <summary>Allocates a zero signal.</summary>
    public Signal(int sampleCount, double samplingRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleCount, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(samplingRate, 0d);
        _samples = new T[sampleCount];
        _samplingRate = samplingRate;
    }

    /// <summary>Allocates a signal that covers <paramref name="duration"/>.</summary>
    public Signal(TimeSpan duration, double samplingRate)
        : this(Math.Max(1, (int)Math.Round(duration.TotalSeconds * samplingRate)), samplingRate)
    {
    }

    /// <summary>Unit impulse.</summary>
    public static Signal<T> Unit(int length, double samplingRate = 1d)
    {
        var signal = new Signal<T>(length, samplingRate);
        signal._samples[0] = T.One;
        return signal;
    }

    /// <summary>Constant signal.</summary>
    public static Signal<T> Constant(T value, int length, double samplingRate = 1d)
    {
        var signal = new Signal<T>(length, samplingRate);
        Array.Fill(signal._samples, value);
        return signal;
    }

    /// <summary>Copies <paramref name="samples"/>.</summary>
    public static Signal<T> FromCopy(T[] samples, double samplingRate)
        => FromCopy(samples.AsSpan(), samplingRate);

    /// <summary>Copies <paramref name="segment"/>.</summary>
    public static Signal<T> FromCopy(ArraySegment<T> segment, double samplingRate)
        => FromCopy(segment.AsSpan(), samplingRate);

    /// <summary>Copies <paramref name="samples"/>.</summary>
    public static Signal<T> FromCopy(ReadOnlySpan<T> samples, double samplingRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(samplingRate, 0d);
        if (samples.Length == 0)
            throw new ArgumentException("At least one sample is required.", nameof(samples));
        var signal = new Signal<T>(samples.Length, samplingRate);
        samples.CopyTo(signal._samples);
        return signal;
    }

    /// <summary>Sample storage. Callers that write it should call <see cref="NotifySamplesModified"/>.</summary>
    public Span<T> Samples => _samples;

    /// <summary>Number of samples.</summary>
    public int Length => _samples.Length;

    /// <summary>Sampling rate in hertz.</summary>
    public double SamplingRate => _samplingRate;

    /// <summary>Duration at <see cref="SamplingRate"/>.</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds(_samples.Length / _samplingRate);

    /// <summary>Drops cached statistics after an in-place edit.</summary>
    public void NotifySamplesModified()
    {
        _amplitude = null;
        _totalPower = null;
        _rms = null;
        _zeroCrossingRate = null;
        _entropy = null;
    }

    /// <summary>Sampling period in seconds.</summary>
    public double Period => 1d / _samplingRate;

    /// <summary>Peak-to-peak amplitude. <see cref="float"/> reads <see cref="TimeDomainCharacteristicOps"/>.</summary>
    public T Amplitude => _amplitude ??= ComputeAmplitude();

    /// <summary>Sum of squares. <see cref="float"/> reads <see cref="TimeDomainCharacteristicOps"/>.</summary>
    public T TotalPower => _totalPower ??= ComputeTotalPower();

    /// <summary>Mean square.</summary>
    public T AveragePower => TotalPower / T.CreateTruncating(Length);

    /// <summary>Same as <see cref="TotalPower"/>.</summary>
    public T TotalEnergy => TotalPower;

    /// <summary>Same as <see cref="AveragePower"/>.</summary>
    public T AverageEnergy => AveragePower;

    /// <summary>
    /// Root-mean-square.
    /// </summary>
    /// <remarks>
    /// <see cref="float"/> goes through <see cref="TimeDomainCharacteristicOps"/> with <see cref="ComputingContext.Auto"/>, so the cached value does not depend on the ambient scope and a short record stays scalar.
    /// SIMD is not forced. Other types use <typeparamref name="T"/> and parallelize only past the reduction threshold.
    /// </remarks>
    public T Rms => _rms ??= T.Sqrt(AverageEnergy);

    /// <summary>Zero-crossing rate. Cached with <see cref="ComputingContext.Auto"/>.</summary>
    public T ZeroCrossingRate => _zeroCrossingRate ??= ComputeZeroCrossingRate();

    /// <summary>Normalized Shannon entropy. Cached with <see cref="ComputingContext.Auto"/>.</summary>
    public T Entropy => _entropy ??= GetEntropy();

    /// <summary>Normalized Shannon entropy with the given bin count.</summary>
    public T GetEntropy(int binCount = 32)
    {
        if (typeof(T) == typeof(float))
            return (T)(object)TimeDomainCharacteristicOps.GetEntropy((float[])(object)_samples, binCount, ComputingContext.Auto);
        if (typeof(T) == typeof(double))
            return (T)(object)TimeDomainCharacteristicOps.GetEntropy((double[])(object)_samples, binCount, ComputingContext.Auto);
        return ComputeEntropyGeneric(binCount);
    }

    /// <summary>Zero-copy view of a sample range.</summary>
    public SignalSegment<T>? this[int start, int length, bool throwException = false]
    {
        get
        {
            if (start < 0 || length < 0 || start + length > Length)
            {
                if (throwException)
                    throw new ArgumentOutOfRangeException(nameof(start));
                return null;
            }

            return new SignalSegment<T>(this, start, length);
        }
    }

    /// <summary>Zero-copy view of a range.</summary>
    public SignalSegment<T>? this[Range range, bool throwException = false]
    {
        get
        {
            var (offset, length) = range.GetOffsetAndLength(Length);
            return this[offset, length, throwException];
        }
    }

    /// <summary>Zero-copy view of a time range.</summary>
    public SignalSegment<T>? this[TimeSpan startTime, TimeSpan duration, bool throwException = false]
    {
        get
        {
            int start = (int)Math.Round(startTime.TotalSeconds * _samplingRate);
            int length = (int)Math.Round(duration.TotalSeconds * _samplingRate);
            return this[start, length, throwException];
        }
    }

    /// <summary>Sample at <paramref name="index"/>.</summary>
    public T this[int index]
    {
        get => _samples[index];
        set
        {
            _samples[index] = value;
            NotifySamplesModified();
        }
    }

    /// <summary>Zero-copy view.</summary>
    public SignalSegment<T> Slice(int start, int length) => new(this, start, length);

    /// <summary>Copy of the whole signal.</summary>
    public Signal<T> Clone() => FromCopy(_samples, _samplingRate);

    /// <summary>Copy of a range.</summary>
    public Signal<T> CloneRange(int start, int length) => FromCopy(_samples.AsSpan(start, length), _samplingRate);

    /// <summary>Copy of a range.</summary>
    public Signal<T> CloneRange(Range range)
    {
        var (offset, length) = range.GetOffsetAndLength(Length);
        return CloneRange(offset, length);
    }

    /// <summary>
    /// Fills this signal from <paramref name="shape"/>.
    /// </summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from a double phase or a double sum cast back to <c>float</c>. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public void GenerateWave(WaveShape shape, double frequency, Behaviour behaviour = Behaviour.Replace, ComputingContext? context = null)
    {
        Waveform.Fill(_samples, _samplingRate, shape, frequency, behaviour, context);
        NotifySamplesModified();
    }

    /// <summary>Real FFT of this signal. <see cref="float"/> and <see cref="double"/> are built in; other <typeparamref name="T"/> needs <c>FftBackend&lt;T&gt;.Register</c>.</summary>
    public FrequencyDomain<T> TransformToFrequencyDomain(ComputingContext? context = null, WindowType? window = null)
    {
        int n = window is null && _samples.Length.IsPowerOf2 ? _samples.Length : Math.Max(2, _samples.Length).NextPowerOf2;
        var frame = new T[n];
        _samples.AsSpan(0, Math.Min(_samples.Length, n)).CopyTo(frame);
        if (window is WindowType kind && kind != WindowType.Rectangular)
        {
            if (typeof(T) == typeof(double))
            {
                double[] weights = WindowBuilder64.OfType(kind, Math.Min(_samples.Length, n));
                for (int i = 0; i < weights.Length; i++)
                    frame[i] *= T.CreateTruncating(weights[i]);
            }
            else
            {
                float[] weights = WindowBuilder.OfType(kind, Math.Min(_samples.Length, n));
                for (int i = 0; i < weights.Length; i++)
                    frame[i] *= T.CreateTruncating((double)weights[i]);
            }
        }

        var real = new T[n / 2 + 1];
        var imag = new T[n / 2 + 1];
        FftBackend<T>.Open(n).Direct(frame, real, imag, context);
        var spectrum = new Complex<T>[n];
        spectrum[0] = new Complex<T>(real[0], T.Zero);
        for (int k = 1; k < n / 2; k++)
        {
            spectrum[k] = new Complex<T>(real[k], imag[k]);
            spectrum[n - k] = new Complex<T>(real[k], -imag[k]);
        }

        if (n > 1)
            spectrum[n / 2] = new Complex<T>(real[n / 2], T.Zero);
        return new FrequencyDomain<T>(0, n, _samples.Length, spectrum, _samplingRate, window, this);
    }

    /// <summary>Band-limited resample. Anti-alias filtering uses <see cref="FirFilter{T}"/> and <paramref name="context"/>.</summary>
    public Signal<T> Resample(double destinationSamplingRate, FirFilter<T>? filter = null, int order = 15, ComputingContext? context = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(destinationSamplingRate, 0d);
        if (destinationSamplingRate == _samplingRate)
            return Clone();

        double ratio = destinationSamplingRate / _samplingRate;
        T[] input = _samples;
        if (ratio < 1d && filter is null)
        {
            T cutoff = T.CreateTruncating(ratio / 2d);
            filter = new FirFilter<T>(DesignFilter.FirWinLp(101, cutoff));
        }

        if (filter is not null)
            input = filter.ProcessAllSamples(input, context);

        int outLength = Math.Max(1, (int)(input.Length * ratio));
        var output = new T[outLength];
        T step = T.CreateTruncating(1d / ratio);
        int taps = Math.Max(order, 1);
        ComputingContextExecution.ForEach(context, 0, outLength, n =>
        {
            T x = T.CreateTruncating(n) * step;
            T sum = T.Zero;
            int center = int.CreateTruncating(T.Floor(x));
            for (int i = -taps; i < taps; i++)
            {
                int j = center - i;
                if ((uint)j >= (uint)input.Length)
                    continue;
                T t = x - T.CreateTruncating(j);
                T window = T.CreateChecked(0.5) * (T.One + T.Cos(t / T.CreateTruncating(taps) * T.Pi));
                T sinc = T.Abs(t) > T.CreateTruncating(1e-20) ? T.Sin(T.Pi * t) / (T.Pi * t) : T.One;
                sum += window * sinc * input[j];
            }

            output[n] = sum;
        }, workPerItem: taps * 2L);

        var result = new Signal<T>(outLength, destinationSamplingRate);
        output.CopyTo(result._samples);
        return result;
    }

    /// <summary>Adds a constant.</summary>
    public static Signal<T> operator +(Signal<T> left, T right) => Map(left, value => value + right);

    /// <summary>Adds two signals of the same length and rate.</summary>
    public static Signal<T> operator +(Signal<T> left, Signal<T> right)
    {
        SameShape(left, right);
        return Map(left, (value, index) => value + right._samples[index]);
    }

    /// <summary>Subtracts a constant.</summary>
    public static Signal<T> operator -(Signal<T> left, T right) => Map(left, value => value - right);

    /// <summary>Subtracts two signals.</summary>
    public static Signal<T> operator -(Signal<T> left, Signal<T> right)
    {
        SameShape(left, right);
        return Map(left, (value, index) => value - right._samples[index]);
    }

    /// <summary>Scales a signal.</summary>
    public static Signal<T> operator *(Signal<T> left, T right) => Map(left, value => value * right);

    /// <summary>Multiplies two signals sample by sample.</summary>
    public static Signal<T> operator *(Signal<T> left, Signal<T> right)
    {
        SameShape(left, right);
        return Map(left, (value, index) => value * right._samples[index]);
    }

    /// <summary>Divides by a constant.</summary>
    public static Signal<T> operator /(Signal<T> left, T right) => Map(left, value => value / right);

    T ComputeAmplitude()
    {
        if (typeof(T) == typeof(float))
            return (T)(object)TimeDomainCharacteristicOps.GetAmplitude((float[])(object)_samples, ComputingContext.Auto);
        if (typeof(T) == typeof(double))
            return (T)(object)TimeDomainCharacteristicOps.GetAmplitude((double[])(object)_samples, ComputingContext.Auto);
        if (_samples.Length == 0)
            return T.Zero;
        T min = _samples[0];
        T max = _samples[0];
        for (int i = 1; i < _samples.Length; i++)
        {
            if (_samples[i] < min) min = _samples[i];
            if (_samples[i] > max) max = _samples[i];
        }

        return max - min;
    }

    T ComputeTotalPower()
    {
        if (typeof(T) == typeof(float))
            return (T)(object)TimeDomainCharacteristicOps.GetTotalPower((float[])(object)_samples, ComputingContext.Auto);
        if (typeof(T) == typeof(double))
            return (T)(object)TimeDomainCharacteristicOps.GetTotalPower((double[])(object)_samples, ComputingContext.Auto);
        return SampleKernels.SumOfSquares(_samples, 0, _samples.Length, ComputingContext.Auto);
    }

    T ComputeZeroCrossingRate()
    {
        if (typeof(T) == typeof(float))
            return (T)(object)TimeDomainCharacteristicOps.GetZeroCrossingRate((float[])(object)_samples, ComputingContext.Auto);
        if (typeof(T) == typeof(double))
            return (T)(object)TimeDomainCharacteristicOps.GetZeroCrossingRate((double[])(object)_samples, ComputingContext.Auto);
        int crossings = 0;
        for (int i = 1; i < _samples.Length; i++)
        {
            if ((_samples[i - 1] >= T.Zero) != (_samples[i] >= T.Zero))
                crossings++;
        }

        return _samples.Length <= 1 ? T.Zero : T.CreateTruncating(crossings) / T.CreateTruncating(_samples.Length - 1);
    }

    T ComputeEntropyGeneric(int binCount)
    {
        if (_samples.Length == 0 || binCount <= 0)
            return T.Zero;
        T min = _samples[0];
        T max = _samples[0];
        for (int i = 1; i < _samples.Length; i++)
        {
            if (_samples[i] < min) min = _samples[i];
            if (_samples[i] > max) max = _samples[i];
        }

        T span = max - min;
        if (span == T.Zero)
            return T.Zero;
        var bins = new int[binCount];
        for (int i = 0; i < _samples.Length; i++)
        {
            int bin = int.CreateTruncating((_samples[i] - min) / span * T.CreateTruncating(binCount));
            if (bin >= binCount) bin = binCount - 1;
            if (bin < 0) bin = 0;
            bins[bin]++;
        }

        T entropy = T.Zero;
        T n = T.CreateTruncating(_samples.Length);
        for (int i = 0; i < binCount; i++)
        {
            if (bins[i] == 0)
                continue;
            T p = T.CreateTruncating(bins[i]) / n;
            entropy -= p * T.Log2(p);
        }

        return entropy;
    }

    /// <inheritdoc />
    public bool Equals(Signal<T>? other)
    {
        if (other is null || Length != other.Length || _samplingRate != other._samplingRate)
            return false;
        return _samples.AsSpan().SequenceEqual(other._samples);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Signal<T> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_samplingRate);
        hash.Add(Length);
        int step = Math.Max(1, Length / 16);
        for (int i = 0; i < Length; i += step)
            hash.Add(_samples[i]);
        return hash.ToHashCode();
    }

    /// <inheritdoc />
    public override string ToString() => $"Signal<{typeof(T).Name}> Length={Length} Rate={_samplingRate}";

    /// <summary>Value equality.</summary>
    public static bool operator ==(Signal<T>? left, Signal<T>? right)
        => left is null ? right is null : left.Equals(right);

    /// <summary>Value inequality.</summary>
    public static bool operator !=(Signal<T>? left, Signal<T>? right) => !(left == right);

    static Signal<T> Map(Signal<T> source, Func<T, T> map)
    {
        var result = new Signal<T>(source.Length, source._samplingRate);
        for (int i = 0; i < source.Length; i++)
            result._samples[i] = map(source._samples[i]);
        return result;
    }

    static Signal<T> Map(Signal<T> source, Func<T, int, T> map)
    {
        var result = new Signal<T>(source.Length, source._samplingRate);
        for (int i = 0; i < source.Length; i++)
            result._samples[i] = map(source._samples[i], i);
        return result;
    }

    static void SameShape(Signal<T> left, Signal<T> right)
    {
        if (left.Length != right.Length || left._samplingRate != right._samplingRate)
            throw new ArgumentException("Signals must have the same length and sampling rate.");
    }
}

/// <summary>View of a <see cref="Signal{T}"/> range.</summary>
public readonly struct SignalSegment<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    readonly Signal<T> _signal;
    readonly int _start;

    internal SignalSegment(Signal<T> signal, int start, int length)
    {
        if ((uint)start > (uint)signal.Length || length < 0 || start + length > signal.Length)
            throw new ArgumentOutOfRangeException(nameof(start));
        _signal = signal;
        _start = start;
        Length = length;
    }

    /// <summary>Parent signal.</summary>
    public Signal<T> Signal => _signal;

    /// <summary>Start index.</summary>
    public int Start => _start;

    /// <summary>Number of samples in the view.</summary>
    public int Length { get; }

    /// <summary>Samples in the view.</summary>
    public Span<T> Samples => _signal.Samples.Slice(_start, Length);

    /// <summary>Parent sampling rate.</summary>
    public double SamplingRate => _signal.SamplingRate;

    /// <summary>Start time of the view.</summary>
    public TimeSpan StartTime => TimeSpan.FromSeconds(_start / SamplingRate);

    /// <summary>Duration of the view.</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds(Length / SamplingRate);

    /// <summary>Peak-to-peak amplitude of the view.</summary>
    public T Amplitude => TimeDomainCharacteristicOps.GetAmplitude(Samples);

    /// <summary>Sum of squares of the view.</summary>
    public T TotalPower => TimeDomainCharacteristicOps.GetTotalPower(Samples);

    /// <summary>Mean square of the view.</summary>
    public T AveragePower => Length == 0 ? T.Zero : TotalPower / T.CreateTruncating(Length);

    /// <summary>Same as <see cref="TotalPower"/>.</summary>
    public T TotalEnergy => TotalPower;

    /// <summary>Same as <see cref="AveragePower"/>.</summary>
    public T AverageEnergy => AveragePower;

    /// <summary>RMS of the view.</summary>
    public T Rms => T.Sqrt(AverageEnergy);

    /// <summary>Zero-crossing rate of the view.</summary>
    public T ZeroCrossingRate => TimeDomainCharacteristicOps.GetZeroCrossingRate(Samples);

    /// <summary>Entropy of the view.</summary>
    public T Entropy => GetEntropy();

    /// <summary>Entropy of the view with the given bin count.</summary>
    public T GetEntropy(int binCount = 32) => TimeDomainCharacteristicOps.GetEntropy(Samples, binCount);

    /// <summary>Independent copy of the view.</summary>
    public Signal<T> Decouple() => Signal<T>.FromCopy(Samples, SamplingRate);

    /// <summary>FFT of the view.</summary>
    public FrequencyDomain<T> TransformToFrequencyDomain(ComputingContext? context = null, WindowType? window = null)
        => Decouple().TransformToFrequencyDomain(context, window);

    /// <summary>Resamples the view.</summary>
    public Signal<T> Resample(double destinationSamplingRate, FirFilter<T>? filter = null, int order = 15, ComputingContext? context = null)
        => Decouple().Resample(destinationSamplingRate, filter, order, context);
}

/// <summary>Complex spectrum of a <see cref="Signal{T}"/>.</summary>
public readonly struct FrequencyDomain<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    readonly Complex<T>[] _spectrum;
    readonly double _samplingRate;
    readonly Signal<T>? _signal;
    readonly int _offset;

    internal FrequencyDomain(int transformLength, int actualLength, Complex<T>[] spectrum, double samplingRate, WindowType? window)
        : this(0, transformLength, actualLength, spectrum, samplingRate, window, null)
    {
    }

    internal FrequencyDomain(int offset, int transformLength, int actualLength, Complex<T>[] spectrum, double samplingRate, WindowType? window, Signal<T>? signal)
    {
        _offset = offset;
        TransformLength = transformLength;
        ActualLength = actualLength;
        _spectrum = spectrum;
        _samplingRate = samplingRate;
        WindowApplied = window;
        Resolution = T.CreateTruncating(samplingRate / transformLength);
        _signal = signal;
    }

    /// <summary>Start index in the time signal.</summary>
    public int Offset => _offset;

    /// <summary>FFT length.</summary>
    public int TransformLength { get; }

    /// <summary>Length of the time signal before padding.</summary>
    public int ActualLength { get; }

    /// <summary>Window that was applied, if any.</summary>
    public WindowType? WindowApplied { get; }

    /// <summary>Bin spacing in hertz.</summary>
    public T Resolution { get; }

    /// <summary>Full spectrum, length <see cref="TransformLength"/>.</summary>
    public Complex<T>[] Result => _spectrum;

    /// <summary>Onesided magnitudes.</summary>
    public T[] Magnitudes
    {
        get
        {
            int n = TransformLength / 2 + 1;
            var values = new T[n];
            for (int i = 0; i < n; i++)
                values[i] = _spectrum[i].Magnitude;
            return values;
        }
    }

    /// <summary>Spectral centroid in hertz.</summary>
    public T Centroid
    {
        get
        {
            T[] magnitudes = Magnitudes;
            if (typeof(T) == typeof(float))
            {
                var values = new float[magnitudes.Length];
                for (int i = 0; i < magnitudes.Length; i++)
                    values[i] = (float)(object)magnitudes[i]!;
                return (T)(object)IFrequencyDomainCharacteristicsFp32.GetCentroid(values, (float)_samplingRate, TransformLength, ComputingContext.Auto);
            }

            if (typeof(T) == typeof(double))
            {
                var values = new double[magnitudes.Length];
                for (int i = 0; i < magnitudes.Length; i++)
                    values[i] = (double)(object)magnitudes[i]!;
                return (T)(object)FrequencyDomainCharacteristics.GetCentroid(values, _samplingRate, TransformLength, ComputingContext.Auto);
            }

            T bin = T.CreateTruncating(_samplingRate / TransformLength);
            T numerator = T.Zero;
            T denominator = T.Zero;
            for (int i = 0; i < magnitudes.Length; i++)
            {
                numerator += T.CreateTruncating(i) * bin * magnitudes[i];
                denominator += magnitudes[i];
            }

            return denominator > T.CreateTruncating(1e-30) ? numerator / denominator : T.Zero;
        }
    }

    /// <summary>Frequency of the peak magnitude, skipping DC when more than one bin exists.</summary>
    public T Frequency
    {
        get
        {
            T[] magnitudes = Magnitudes;
            int start = magnitudes.Length > 1 ? 1 : 0;
            int peak = start;
            for (int i = start + 1; i < magnitudes.Length; i++)
            {
                if (magnitudes[i] > magnitudes[peak])
                    peak = i;
            }

            return T.CreateTruncating(peak) * Resolution;
        }
    }

    /// <summary>Onesided phases.</summary>
    public T[] Phases
    {
        get
        {
            int n = TransformLength / 2 + 1;
            var values = new T[n];
            for (int i = 0; i < n; i++)
                values[i] = T.Atan2(_spectrum[i].Imaginary, _spectrum[i].Real);
            return values;
        }
    }

    /// <summary>Successive phase differences multiplied by the sampling rate.</summary>
    public T[] AngularVelocities
    {
        get
        {
            T[] phases = Phases;
            if (phases.Length < 2)
                return [];
            var values = new T[phases.Length - 1];
            T rate = T.CreateTruncating(_samplingRate);
            for (int i = 1; i < phases.Length; i++)
                values[i - 1] = (phases[i] - phases[i - 1]) * rate;
            return values;
        }
    }

    /// <summary>Onesided power spectral density.</summary>
    public T[] PowerSpectralDensity
    {
        get
        {
            T[] magnitudes = Magnitudes;
            var values = new T[magnitudes.Length];
            T scale = T.CreateTruncating(_samplingRate * TransformLength);
            for (int i = 0; i < magnitudes.Length; i++)
            {
                T power = magnitudes[i] * magnitudes[i] / scale;
                if (i > 0 && i < magnitudes.Length - 1)
                    power *= T.CreateTruncating(2);
                values[i] = power;
            }

            return values;
        }
    }

    /// <summary>Maps a bin index to frequency.</summary>
    public static T IndexToFrequency(int index, T samplingRate, int fftLen)
    {
        if (index < 0 || index > fftLen)
            return T.Zero;
        if (index <= fftLen / 2)
            return T.CreateTruncating(index) * samplingRate / T.CreateTruncating(fftLen);
        return -T.CreateTruncating(fftLen - index) / T.CreateTruncating(fftLen) * samplingRate;
    }

    /// <summary>Maps a bin index on this spectrum to frequency.</summary>
    public T IndexToFrequency(int index) => IndexToFrequency(index, T.CreateTruncating(_samplingRate), TransformLength);

    /// <summary>Frequency divided by bin spacing, truncated toward zero.</summary>
    public int FrequencyToIndex(T frequency) => int.CreateTruncating(frequency / Resolution);

    /// <summary>Inverse FFT written back into the parent signal magnitudes.</summary>
    public void Inverse()
    {
        if (_signal is null)
            throw new InvalidOperationException("This spectrum is not attached to a time-domain signal.");
        int bins = TransformLength / 2 + 1;
        var real = new T[bins];
        var imag = new T[bins];
        for (int i = 0; i < bins; i++)
        {
            real[i] = _spectrum[i].Real;
            imag[i] = _spectrum[i].Imaginary;
        }

        var recovered = new T[TransformLength];
        FftBackend<T>.Open(TransformLength).Inverse(real, imag, recovered, null);
        var samples = _signal.Samples;
        for (int i = 0; i < ActualLength && _offset + i < samples.Length; i++)
            samples[_offset + i] = recovered[i];
        _signal.NotifySamplesModified();
    }
}
