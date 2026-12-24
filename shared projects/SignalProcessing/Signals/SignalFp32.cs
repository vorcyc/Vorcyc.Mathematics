using System.Runtime.CompilerServices;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Buffers;
using Vorcyc.Mathematics.Helpers;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>
/// Represents a single-threaded time-domain signal with pinned sample storage,
/// cached time-domain statistics, frequency-domain transforms, and resampling.
/// </summary>
public class SignalFp32 : ISingleThreadTimeDomainSignalFp32, ICloneable<SignalFp32>, IDisposable, IEquatable<SignalFp32>
{
    internal POHBuffer<float>? _buffer;

    private volatile int _length;
    private readonly float _samplingRate;

    /// <summary>
    /// Initializes a signal with the specified sample count and sampling rate.
    /// </summary>
    /// <param name="sampleCount">The number of samples. Must be greater than 0.</param>
    /// <param name="samplingRate">The sampling rate in Hz. Must be greater than 0.</param>
    public SignalFp32(int sampleCount, float samplingRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleCount, 0, nameof(sampleCount));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(samplingRate, 0f, nameof(samplingRate));

        _length = sampleCount;
        _samplingRate = samplingRate;
        _buffer = new(sampleCount);
    }

    /// <summary>
    /// Creates a signal whose float buffer is optional.
    /// A subclass that stores samples elsewhere passes <paramref name="allocateBuffer"/> false.
    /// </summary>
    protected SignalFp32(int sampleCount, float samplingRate, bool allocateBuffer)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleCount, 0, nameof(sampleCount));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(samplingRate, 0f, nameof(samplingRate));

        _length = sampleCount;
        _samplingRate = samplingRate;
        _buffer = allocateBuffer ? new(sampleCount) : null;
    }

    /// <summary>
    /// Initializes a signal with the specified duration and sampling rate.
    /// </summary>
    /// <param name="duration">The signal duration.</param>
    /// <param name="samplingRate">The sampling rate in Hz. Must be greater than 0.</param>
    public SignalFp32(TimeSpan duration, float samplingRate)
        : this(ITimeDomainSignalFp32.TimeToArrayIndexOrLength(duration, samplingRate), samplingRate)
    {
    }

    /// <summary>
    /// Creates a unit impulse signal (first sample 1, remainder 0).
    /// </summary>
    public static SignalFp32 Unit(int length, float samplingRate = 1f)
    {
        var signal = new SignalFp32(length, samplingRate);
        if (length > 0)
        {
            signal.Samples[0] = 1f;
        }

        return signal;
    }

    /// <summary>
    /// Creates a constant-valued signal.
    /// </summary>
    public static SignalFp32 Constant(float value, int length, float samplingRate = 1f)
    {
        var signal = new SignalFp32(length, samplingRate);
        signal.Samples.Fill(value);
        return signal;
    }

    /// <summary>
    /// Creates a signal by copying samples into a new owned buffer.
    /// </summary>
    public static SignalFp32 FromCopy(ReadOnlySpan<float> samples, float samplingRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(samplingRate, 0f, nameof(samplingRate));
        if (samples.Length == 0)
        {
            throw new ArgumentException("At least one sample is required.", nameof(samples));
        }

        var signal = new SignalFp32(samples.Length, samplingRate);
        samples.CopyTo(signal.Samples);
        return signal;
    }

    /// <summary>
    /// Creates a signal by copying samples from an array.
    /// </summary>
    public static SignalFp32 FromCopy(float[] samples, float samplingRate)
    {
        ArgumentNullException.ThrowIfNull(samples);
        return FromCopy(samples.AsSpan(), samplingRate);
    }

    /// <summary>
    /// Creates a signal by copying samples from an array segment.
    /// </summary>
    public static SignalFp32 FromCopy(ArraySegment<float> segment, float samplingRate)
        => FromCopy(segment.AsSpan(), samplingRate);

    #region SignalFp32 Properties

    /// <summary>
    /// Gets the underlying pinned buffer.
    /// </summary>
    public virtual POHBuffer<float> UnderlyingBuffer
    {
        get
        {
            ThrowIfDisposed();
            EnsureSampleBuffer();
            return _buffer!;
        }
    }

    /// <summary>
    /// Gets a <see cref="Span{T}"/> view over the sample data.
    /// </summary>
    public virtual Span<float> Samples
    {
        get
        {
            ThrowIfDisposed();
            EnsureSampleBuffer();
            if (_buffer is null)
                throw new InvalidOperationException("This signal does not keep a float sample buffer.");
            return _buffer.Span;
        }
    }

    /// <summary>
    /// Ensures a float sample buffer exists. A subclass that stores samples elsewhere fills the buffer here.
    /// </summary>
    protected virtual void EnsureSampleBuffer()
    {
    }

    /// <summary>
    /// Float samples of <c>[start, start + length)</c>. The default view is the pinned buffer.
    /// </summary>
    internal virtual Span<float> GetSegmentSamples(int start, int length)
    {
        ThrowIfDisposed();
        EnsureSampleBuffer();
        return _buffer![start, length];
    }

    /// <inheritdoc cref="ITimeDomainSignalFp32.Length"/>
    public int Length => _length;

    /// <inheritdoc cref="ITimeDomainSignalFp32.SamplingRate"/>
    public float SamplingRate => _samplingRate;

    /// <inheritdoc cref="ITimeDomainSignalFp32.Duration"/>
    public TimeSpan Duration => ITimeDomainSignalFp32.ArrayIndexOrLengthToTime(_length, _samplingRate);

    /// <inheritdoc cref="ITimeDomainSignalFp32.NotifySamplesModified"/>
    public virtual void NotifySamplesModified()
    {
        ThrowIfDisposed();
        ClearAllCaches();
    }

    #endregion

    #region Time-Domain Characteristics

    private float? _amplitude;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Amplitude"/>
    public float Amplitude => _amplitude ??= TimeDomainCharacteristicOps.GetAmplitude(Samples, ComputingContext.Auto);

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Period"/>
    public float Period => 1f / _samplingRate;

    private float? _totalPower;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.TotalPower"/>
    public float TotalPower => _totalPower ??= TimeDomainCharacteristicOps.GetTotalPower(Samples, ComputingContext.Auto);

    private float? _averagePower;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.AveragePower"/>
    public float AveragePower => _averagePower ??= TimeDomainCharacteristicOps.GetAveragePower(Samples, ComputingContext.Auto);

    private float? _totalEnergy;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.TotalEnergy"/>
    public float TotalEnergy => _totalEnergy ??= TimeDomainCharacteristicOps.GetTotalEnergy(Samples, ComputingContext.Auto);

    private float? _averageEnergy;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.AverageEnergy"/>
    public float AverageEnergy => _averageEnergy ??= TimeDomainCharacteristicOps.GetAverageEnergy(Samples, ComputingContext.Auto);

    private float? _rms;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Rms"/>
    /// <summary>Root-mean-square of the samples.</summary>
    /// <remarks>
    /// Uses <see cref="TimeDomainCharacteristicOps"/> with <see cref="ComputingContext.Auto"/>, so the cached value does not depend on the ambient scope.
    /// A short record stays on the scalar kernel. Use <c>GetRms(context)</c> to choose the execution policy.
    /// </remarks>
    public float Rms => _rms ??= TimeDomainCharacteristicOps.GetRms(Samples, ComputingContext.Auto);

    private float? _zeroCrossingRate;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.ZeroCrossingRate"/>
    public float ZeroCrossingRate => _zeroCrossingRate ??= TimeDomainCharacteristicOps.GetZeroCrossingRate(Samples, ComputingContext.Auto);

    private float? _entropy;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Entropy"/>
    public float Entropy => _entropy ??= TimeDomainCharacteristicOps.GetEntropy(Samples, ComputingContext.Auto);

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.GetEntropy(int)"/>
    public float GetEntropy(int binCount = 32)
    {
        ThrowIfDisposed();
        return TimeDomainCharacteristicOps.GetEntropy(Samples, binCount);
    }

    /// <summary>
    /// Clears all lazily computed cached characteristic values.
    /// </summary>
    protected void ClearAllCaches()
    {
        _amplitude = null;
        _totalPower = null;
        _averagePower = null;
        _totalEnergy = null;
        _averageEnergy = null;
        _rms = null;
        _zeroCrossingRate = null;
        _entropy = null;
    }

    #endregion

    #region IClone<T>

    /// <summary>
    /// Creates a deep copy of this signal, including its sample buffer and metadata.
    /// </summary>
    public virtual SignalFp32 Clone()
    {
        ThrowIfDisposed();
        EnsureSampleBuffer();
        var result = new SignalFp32(_length, _samplingRate);
        _buffer!.Span.CopyTo(result._buffer!.Span);
        return result;
    }

    /// <summary>
    /// Creates an owning copy of the sample range <c>[start, start + length)</c>.
    /// </summary>
    public SignalFp32 CloneRange(int start, int length)
    {
        ThrowIfDisposed();
        ValidateSegmentRange(start, length, throwOnError: true);

        var result = new SignalFp32(length, _samplingRate);
        GetSegmentSamples(start, length).CopyTo(result.Samples);
        return result;
    }

    /// <summary>
    /// Creates an owning copy of the sample range described by <paramref name="range"/>.
    /// </summary>
    public SignalFp32 CloneRange(Range range)
    {
        ThrowIfDisposed();
        var (offset, length) = range.GetOffsetAndLength(_length);
        return CloneRange(offset, length);
    }

    #endregion

    #region To Frequency-domain

    /// <inheritdoc/>
    public virtual FrequencyDomainFp32 TransformToFrequencyDomain(ComputingContext? context = null, WindowType? window = null)
    {
        ThrowIfDisposed();
        EnsureSampleBuffer();

        if (window is null && _length.IsPowerOf2)
        {
            var result = new ComplexFp32[_length];
            FastFourierTransform.Forward(_buffer!.Span, result, context);
            return new FrequencyDomainFp32(0, _length, _length, result, this, window);
        }

        var windowedSamples = ITimeDomainSignalFp32.PadZerosAndWindowing(_buffer!.Span, _length.NextPowerOf2, window);
        FastFourierTransform.Forward(windowedSamples, 0, out var resultPadded, windowedSamples.Length, context);
        return new FrequencyDomainFp32(0, windowedSamples.Length, _length, resultPadded, this, window);
    }

    #endregion

    #region Resample

    /// <inheritdoc cref="ISingleThreadTimeDomainSignalFp32.Resample(float, FirFilterFp32?, int)"/>
    public SignalFp32 Resample(float destinationSamplingRate, FirFilterFp32? filter = null, int order = 15)
    {
        ThrowIfDisposed();
        return SignalResamplingExtension.Resample(this, destinationSamplingRate, filter, order);
    }

    #endregion

    #region Indexer

    /// <summary>
    /// Gets or sets the sample value at the specified index.
    /// </summary>
    public float this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            ThrowIfDisposed();
            return Samples[index];
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            ThrowIfDisposed();
            Samples[index] = value;
            NotifySamplesModified();
        }
    }

    /// <summary>
    /// Gets a zero-copy <see cref="SignalSegmentFp32"/> by start index and length.
    /// </summary>
    public virtual SignalSegmentFp32? this[int start, int length, bool throwException = false]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            ThrowIfDisposed();

            if (!ValidateSegmentRange(start, length, throwException))
            {
                return null;
            }

            EnsureSampleBuffer();
            return new SignalSegmentFp32(this, start, length);
        }
    }

    /// <summary>
    /// Gets a zero-copy <see cref="SignalSegmentFp32"/> for a <see cref="Range"/> of samples.
    /// </summary>
    public SignalSegmentFp32? this[Range range, bool throwException = false]
    {
        get
        {
            var (offset, length) = range.GetOffsetAndLength(_length);
            return this[offset, length, throwException];
        }
    }

    /// <summary>
    /// Gets a zero-copy <see cref="SignalSegmentFp32"/> by start time and duration.
    /// </summary>
    public SignalSegmentFp32? this[TimeSpan startTime, TimeSpan duration, bool throwException = false]
        => this
        [
            ITimeDomainSignalFp32.TimeToArrayIndexOrLength(startTime, _samplingRate),
            ITimeDomainSignalFp32.TimeToArrayIndexOrLength(duration, _samplingRate),
            throwException
        ];

    /// <summary>Checks that <paramref name="start"/> and <paramref name="length"/> lie inside this signal.</summary>
    protected bool ValidateSegmentRange(int start, int length, bool throwOnError)
    {
        if (throwOnError)
        {
            if (start < 0 || start >= _length)
            {
                throw new ArgumentOutOfRangeException(nameof(start), "Start index is out of range.");
            }

            if (length <= 0 || length > _length || (start + length) > _length)
            {
                throw new ArgumentOutOfRangeException(nameof(length), "Length is out of range.");
            }

            return true;
        }

        if (start < 0 || start >= _length)
        {
            return false;
        }

        if (length <= 0 || length > _length || (start + length) > _length)
        {
            return false;
        }

        return true;
    }

    #endregion

    #region IEquatable<SignalFp32>

    /// <summary>
    /// Returns true when other is not null, has the same length, uses the same unmanaged buffer, and has the same sampling rate. Sample values are not compared.
    /// </summary>
    /// <param name="other">Signal to compare. Null returns false.</param>
    /// <returns>True when both signals share a buffer and a sampling rate.</returns>
    public unsafe bool Equals(SignalFp32? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        if (_length != other._length) return false;
        if (_buffer is null || other._buffer is null)
            return false;

        return _buffer.UnmanagedPointer == other._buffer.UnmanagedPointer &&
               _samplingRate == other._samplingRate;
    }

    /// <summary>
    /// Returns true when both sides are the same reference, or when both are non-null signals that share a buffer and a sampling rate.
    /// </summary>
    /// <param name="left">Left signal. Null is allowed.</param>
    /// <param name="right">Right signal. Null is allowed.</param>
    /// <returns>True when the signals are equal by buffer identity.</returns>
    public static bool operator ==(SignalFp32? left, SignalFp32? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;
        return left.Equals(right);
    }

    /// <summary>
    /// Returns the opposite of the equality operator.
    /// </summary>
    /// <param name="left">Left signal. Null is allowed.</param>
    /// <param name="right">Right signal. Null is allowed.</param>
    /// <returns>True when the signals are not equal.</returns>
    public static bool operator !=(SignalFp32? left, SignalFp32? right) => !(left == right);

    #endregion

    #region overrides

    /// <summary>
    /// Returns true when obj is a signal that shares this buffer and sampling rate.
    /// </summary>
    /// <param name="obj">Object to compare.</param>
    /// <returns>True when obj is an equal signal.</returns>
    public override bool Equals(object? obj) => obj is SignalFp32 other && Equals(other);

    /// <summary>
    /// Combines the buffer pointer, the length, and the sampling rate.
    /// </summary>
    /// <returns>The hash code.</returns>
    /// <exception cref="ObjectDisposedException">This signal has been disposed.</exception>
    public override unsafe int GetHashCode()
    {
        ThrowIfDisposed();
        if (_buffer is null)
            return HashCode.Combine(_length, _samplingRate, RuntimeHelpers.GetHashCode(this));
        return ((nint)_buffer.UnmanagedPointer, _length, _samplingRate).GetHashCode();
    }

    /// <summary>
    /// Returns the buffer text.
    /// </summary>
    /// <returns>The buffer text.</returns>
    /// <exception cref="ObjectDisposedException">This signal has been disposed.</exception>
    public override string ToString()
    {
        ThrowIfDisposed();
        return _buffer?.ToString() ?? $"SignalFp32 Length={_length}, SamplingRate={_samplingRate}";
    }

    #endregion

    #region Operators

    /// <summary>
    /// Clones left and adds right to every sample. The operands are not modified.
    /// </summary>
    /// <param name="left">Signal to clone.</param>
    /// <param name="right">Constant applied to every sample.</param>
    /// <returns>The new signal.</returns>
    /// <exception cref="ObjectDisposedException">left has been disposed.</exception>
    public static SignalFp32 operator +(SignalFp32 left, float right)
    {
        var result = left.Clone();
        result.Samples.Add(right);
        result.NotifySamplesModified();
        return result;
    }

    /// <summary>
    /// Clones left and adds the samples of right. Both signals must have the same length and sampling rate.
    /// </summary>
    /// <param name="left">Signal to clone.</param>
    /// <param name="right">Signal combined sample by sample.</param>
    /// <returns>The new signal.</returns>
    /// <exception cref="ArgumentException">The signals differ in length or sampling rate.</exception>
    /// <exception cref="ObjectDisposedException">left has been disposed.</exception>
    public static SignalFp32 operator +(SignalFp32 left, SignalFp32 right)
    {
        EnsureSameShape(left, right);
        var result = left.Clone();
        result.Samples.Add(right.Samples);
        result.NotifySamplesModified();
        return result;
    }

    /// <summary>
    /// Clones left and subtracts right to every sample. The operands are not modified.
    /// </summary>
    /// <param name="left">Signal to clone.</param>
    /// <param name="right">Constant applied to every sample.</param>
    /// <returns>The new signal.</returns>
    /// <exception cref="ObjectDisposedException">left has been disposed.</exception>
    public static SignalFp32 operator -(SignalFp32 left, float right)
    {
        var result = left.Clone();
        result.Samples.Subtract(right);
        result.NotifySamplesModified();
        return result;
    }

    /// <summary>
    /// Clones left and subtracts the samples of right. Both signals must have the same length and sampling rate.
    /// </summary>
    /// <param name="left">Signal to clone.</param>
    /// <param name="right">Signal combined sample by sample.</param>
    /// <returns>The new signal.</returns>
    /// <exception cref="ArgumentException">The signals differ in length or sampling rate.</exception>
    /// <exception cref="ObjectDisposedException">left has been disposed.</exception>
    public static SignalFp32 operator -(SignalFp32 left, SignalFp32 right)
    {
        EnsureSameShape(left, right);
        var result = left.Clone();
        result.Samples.Subtract(right.Samples);
        result.NotifySamplesModified();
        return result;
    }

    /// <summary>
    /// Clones left and multiplies right to every sample. The operands are not modified.
    /// </summary>
    /// <param name="left">Signal to clone.</param>
    /// <param name="right">Constant applied to every sample.</param>
    /// <returns>The new signal.</returns>
    /// <exception cref="ObjectDisposedException">left has been disposed.</exception>
    public static SignalFp32 operator *(SignalFp32 left, float right)
    {
        var result = left.Clone();
        result.Samples.Multiply(right);
        result.NotifySamplesModified();
        return result;
    }

    /// <summary>
    /// Clones left and multiplies the samples of right. Both signals must have the same length and sampling rate.
    /// </summary>
    /// <param name="left">Signal to clone.</param>
    /// <param name="right">Signal combined sample by sample.</param>
    /// <returns>The new signal.</returns>
    /// <exception cref="ArgumentException">The signals differ in length or sampling rate.</exception>
    /// <exception cref="ObjectDisposedException">left has been disposed.</exception>
    public static SignalFp32 operator *(SignalFp32 left, SignalFp32 right)
    {
        EnsureSameShape(left, right);
        var result = left.Clone();
        result.Samples.Multiply(right.Samples);
        result.NotifySamplesModified();
        return result;
    }

    /// <summary>
    /// Clones left and divides right to every sample. The operands are not modified.
    /// </summary>
    /// <param name="left">Signal to clone.</param>
    /// <param name="right">Constant applied to every sample.</param>
    /// <returns>The new signal.</returns>
    /// <exception cref="ObjectDisposedException">left has been disposed.</exception>
    public static SignalFp32 operator /(SignalFp32 left, float right)
    {
        var result = left.Clone();
        result.Samples.Divide(right);
        result.NotifySamplesModified();
        return result;
    }

    private static void EnsureSameShape(SignalFp32 left, SignalFp32 right)
    {
        if (left.Length != right.Length || left.SamplingRate != right.SamplingRate)
        {
            throw new ArgumentException("Signals must have the same length and sampling rate.");
        }
    }

    #endregion

    #region Dispose pattern

    private bool _isDisposed;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_isDisposed)
        {
            if (disposing)
            {
                _buffer?.Dispose();
                _buffer = null;
            }

            _isDisposed = true;
        }
    }

    /// <summary>
    /// Releases the sample buffer and suppresses finalization.
    /// </summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    ~SignalFp32()
    {
        Dispose(disposing: false);
    }

    #endregion
}
