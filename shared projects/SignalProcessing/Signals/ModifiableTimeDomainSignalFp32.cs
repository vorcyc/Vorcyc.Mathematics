using System.Threading.Channels;
using Vorcyc.Mathematics.Buffers;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>
/// A time-domain signal implementation that supports safe runtime sample modification,
/// providing lock-protected writable and read-only views, asynchronous sample appending
/// with batch flush, and frequency-domain transformation with cached statistical characteristics.
/// </summary>
public class ModifiableTimeDomainSignalFp32 : IModifiableTimeDomainSignalFp32, IDisposable
{
    private readonly Channel<float[]> _channel;
    private POHBuffer<float>? _buffer;
    private volatile int _length;
    private readonly float _samplingRate;
    private readonly object _viewLock = new();

    #region Constructors

    /// <summary>
    /// Initializes a new signal with the specified sample count and sampling rate.
    /// </summary>
    /// <param name="sampleCount">The number of samples. Must be greater than 0.</param>
    /// <param name="samplingRate">The sampling rate in Hz.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="sampleCount"/> is less than or equal to 0.
    /// </exception>
    public ModifiableTimeDomainSignalFp32(int sampleCount, float samplingRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleCount, 0, nameof(sampleCount));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(samplingRate, 0, nameof(samplingRate));
        _length = sampleCount;
        _samplingRate = samplingRate;
        _buffer = new(sampleCount);
        var options = new UnboundedChannelOptions()
        {
            SingleReader = true,
            SingleWriter = true,
            AllowSynchronousContinuations = false,
        };
        _channel = Channel.CreateUnbounded<float[]>(options);
    }

    /// <summary>
    /// Initializes a new signal with the specified duration and sampling rate.
    /// </summary>
    /// <param name="duration">The signal duration.</param>
    /// <param name="samplingRate">The sampling rate in Hz.</param>
    public ModifiableTimeDomainSignalFp32(TimeSpan duration, float samplingRate)
        : this(ITimeDomainSignalFp32.TimeToArrayIndexOrLength(duration, samplingRate), samplingRate)
    {
    }
    #endregion

    #region SignalFp32 Properties

    /// <summary>
    /// Gets the underlying pinned buffer.
    /// </summary>
    public POHBuffer<float> UnderlyingBuffer
    {
        get
        {
            ThrowIfDisposed();
            return _buffer!;
        }
    }
    /// <summa
    /// ry>
    /// Gets a lock-holding view for safe, direct access to the sample <see cref="Span{T}"/>.
    /// Must be used with a <c>using</c> statement to ensure the lock is properly released.
    /// <example><code>
    /// using var view = signal.Samples;
    /// Span&lt;float&gt; span = view.Span;
    /// // Use span here...
    /// // Lock is released when Dispose is called (end of using block).
    /// </code></example>
    /// </summary>
    public LockedSamplesView Samples
    {
        get
        {
            ThrowIfDisposed();
            return new(this);
        }
    }

    /// <inheritdoc cref="ITimeDomainSignalFp32.Length"/>
    public int Length => _length;

    /// <inheritdoc cref="ITimeDomainSignalFp32.SamplingRate"/>
    public float SamplingRate => _samplingRate;

    /// <inheritdoc cref="ITimeDomainSignalFp32.Duration"/>
    public TimeSpan Duration => ITimeDomainSignalFp32.ArrayIndexOrLengthToTime(_length, _samplingRate);

    /// <inheritdoc />
    public void NotifySamplesModified()
    {
        ClearAllCaches();
    }
    /// <summary>
    /// Called when the sample collection has been modified.
    /// Derived classes can override this to perform additional logic or refresh dependent data.
    /// </summary>
    protected virtual void OnSamplesModified()
    {
        ClearAllCaches();
    }
    #endregion

    #region LockedSamplesView
    /// <summary>
    /// Represents a lock-protected writable view of the samples, ensuring safe modification
    /// in concurrent scenarios. Call <see cref="Dispose"/> to release the lock.
    /// </summary>
    public readonly ref struct LockedSamplesView : IDisposable
    {
        private readonly ModifiableTimeDomainSignalFp32 _signal;
        private readonly bool _lockTaken;
        /// <summary>
        /// Gets the writable sample span.
        /// </summary>
        public readonly Span<float> Span;
        internal LockedSamplesView(ModifiableTimeDomainSignalFp32 signal)
        {
            _signal = signal;
            _lockTaken = false;
            Monitor.Enter(signal._viewLock, ref _lockTaken);
            if (signal._buffer is null || signal._buffer.IsDisposed)
            {
                if (_lockTaken) Monitor.Exit(signal._viewLock);
                _lockTaken = false;
                Span = default;
                throw new ObjectDisposedException(nameof(ModifiableTimeDomainSignalFp32));
            }
            Span = signal._buffer.Span;
        }
        /// <summary>
        /// Releases the lock, ending safe access to the samples.
        /// </summary>
        public void Dispose()
        {
            if (_lockTaken)
            {
                Monitor.Exit(_signal._viewLock);
            }
        }
    }
    #endregion

    #region Time-Domain Characteristics
    private float? _amplitude = null;
    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Amplitude"/>
    public float Amplitude
    {
        get
        {
            ThrowIfDisposed();
            var cached = _amplitude;
            if (cached is null)
            {
                using var samples = Samples;
                cached = TimeDomainCharacteristicOps.GetAmplitude(samples.Span, ComputingContext.Auto);
                _amplitude = cached;
            }
            return cached.Value;
        }
    }
    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Period"/>
    public float Period => 1f / _samplingRate;
    private float? _totalPower = null;
    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.TotalPower"/>
    public float TotalPower
    {
        get
        {
            ThrowIfDisposed();
            var cached = _totalPower;
            if (cached is null)
            {
                using var view = Samples;
                cached = TimeDomainCharacteristicOps.GetTotalPower(view.Span, ComputingContext.Auto);
                _totalPower = cached;
            }
            return cached.Value;
        }
    }
    private float? _averagePower = null;
    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.AveragePower"/>
    public float AveragePower
    {
        get
        {
            ThrowIfDisposed();
            var cached = _averagePower;
            if (cached is null)
            {
                using var view = Samples;
                cached = TimeDomainCharacteristicOps.GetAveragePower(view.Span, ComputingContext.Auto);
                _averagePower = cached;
            }
            return cached.Value;
        }
    }
    private float? _totalEnergy = null;
    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.TotalEnergy"/>
    public float TotalEnergy
    {
        get
        {
            ThrowIfDisposed();
            var cached = _totalEnergy;
            if (cached is null)
            {
                using var view = Samples;
                cached = TimeDomainCharacteristicOps.GetTotalEnergy(view.Span, ComputingContext.Auto);
                _totalEnergy = cached;
            }
            return cached.Value;
        }
    }
    private float? _averageEnergy = null;
    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.AverageEnergy"/>
    public float AverageEnergy
    {
        get
        {
            ThrowIfDisposed();
            var cached = _averageEnergy;
            if (cached is null)
            {
                using var view = Samples;
                cached = TimeDomainCharacteristicOps.GetAverageEnergy(view.Span, ComputingContext.Auto);
                _averageEnergy = cached;
            }
            return cached.Value;
        }
    }
    private float? _rms = null;
    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Rms"/>
    public float Rms
    {
        get
        {
            ThrowIfDisposed();
            var cached = _rms;
            if (cached is null)
            {
                using var view = Samples;
                cached = TimeDomainCharacteristicOps.GetRms(view.Span, ComputingContext.Auto);
                _rms = cached;
            }
            return cached.Value;
        }
    }
    private float? _zeroCrossingRate = null;
    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.ZeroCrossingRate"/>
    public float ZeroCrossingRate
    {
        get
        {
            ThrowIfDisposed();
            var cached = _zeroCrossingRate;
            if (cached is null)
            {
                using var view = Samples;
                cached = TimeDomainCharacteristicOps.GetZeroCrossingRate(view.Span, ComputingContext.Auto);
                _zeroCrossingRate = cached;
            }
            return cached.Value;
        }
    }
    private float? _entropy = null;
    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Entropy"/>
    public float Entropy
    {
        get
        {
            ThrowIfDisposed();
            var cached = _entropy;
            if (cached is null)
            {
                using var view = Samples;
                cached = TimeDomainCharacteristicOps.GetEntropy(view.Span, ComputingContext.Auto);
                _entropy = cached;
            }
            return cached.Value;
        }
    }
    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.GetEntropy(int)"/>
    public float GetEntropy(int binCount = 32)
    {
        ThrowIfDisposed();
        using var view = Samples;
        return TimeDomainCharacteristicOps.GetEntropy(view.Span, binCount);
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

    #region Clone
    /// <summary>
    /// Creates a deep copy of the current signal, including the sample buffer and metadata.
    /// </summary>
    /// <returns>A new <see cref="ModifiableTimeDomainSignalFp32"/> instance.</returns>
    public ModifiableTimeDomainSignalFp32 Clone()
    {
        using var view = Samples;
        var result = new ModifiableTimeDomainSignalFp32(_length, _samplingRate);
        view.Span.CopyTo(result._buffer!.Span);
        return result;
    }
    #endregion

    #region Frequency-Domain Transformation
    /// <inheritdoc/>
    public FrequencyDomainFp32 TransformToFrequencyDomain(ComputingContext? context = null, WindowType? window = null)
    {
        using var samples = Samples;
        if (window is null && _length.IsPowerOf2)
        {
            var result = new Vorcyc.Mathematics.Numerics.ComplexFp32[_length];
            FastFourierTransform.Forward(samples.Span, result, context);
            return new FrequencyDomainFp32(0, _length, _length, result, this, window);
        }
        var windowedSamples = ITimeDomainSignalFp32.PadZerosAndWindowing(samples.Span, _length.NextPowerOf2, window);
        FastFourierTransform.Forward(windowedSamples, 0, out var resultPadded, windowedSamples.Length, context);
        return new FrequencyDomainFp32(0, windowedSamples.Length, _length, resultPadded, this, window);
    }

    #endregion

    #region Resampling
    /// <inheritdoc cref="IModifiableTimeDomainSignalFp32.Resample(float, FirFilterFp32?, int)"/>
    public ModifiableTimeDomainSignalFp32 Resample(float destinationSamplingRate, FirFilterFp32? filter = null, int order = 15)
    {
        return SignalResamplingExtension.Resample(this, destinationSamplingRate, filter, order);
    }
    #endregion

    #region Modify (Append / Insert / Remove)

    /// <summary>
    /// Asynchronously appends a block of sample data. Intended to be called from sensor or
    /// acquisition threads. The data is buffered in a channel and merged into the main buffer
    /// when <see cref="FlushPendingAppends"/> is called.
    /// </summary>
    /// <param name="samples">The sample block to append.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
    public async ValueTask AppendAsync(float[] samples, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (samples is null || samples.Length == 0)
        {
            return;
        }
        if (_channel.Writer.TryWrite(samples))
        {
            return;
        }
        await _channel.Writer.WriteAsync(samples, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Merges all pending append blocks from the channel into the main buffer in a single batch,
    /// reducing copy overhead and lock contention.
    /// </summary>
    /// <returns>The number of new samples merged in this call.</returns>
    public int FlushPendingAppends()
    {
        var blocks = new List<float[]>();
        int totalAdded = 0;
        while (_channel.Reader.TryRead(out var block))
        {
            if (block is { Length: > 0 })
            {
                blocks.Add(block);
                totalAdded += block.Length;
            }
        }
        if (totalAdded == 0) return 0;
        lock (_viewLock)
        {
            ThrowIfDisposed();
            var oldLen = _length;
            var newLen = checked(oldLen + totalAdded);
            var merged = new POHBuffer<float>(newLen);
            if (oldLen > 0)
            {
                _buffer[0, oldLen].CopyTo(merged[0, oldLen]);
            }
            int offset = oldLen;
            foreach (var b in blocks)
            {
                b.AsSpan().CopyTo(merged[offset, b.Length]);
                offset += b.Length;
            }
            _buffer.Dispose();
            _buffer = merged;
            _length = newLen;
        }
        OnSamplesModified();
        return totalAdded;
    }

    /// <summary>
    /// Inserts a block of samples at the specified index.
    /// An index equal to <see cref="Length"/> appends to the end.
    /// </summary>
    /// <param name="index">The insertion index.</param>
    /// <param name="samples">The sample array to insert. Must have a length greater than 0.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="samples"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="samples"/> has zero length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> exceeds the current signal length.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the internal buffer is unavailable.</exception>
    public void Insert(int index, float[] samples)
    {
        if (samples is null)
            throw new ArgumentNullException(nameof(samples));
        if (samples.Length == 0)
            throw new ArgumentException("samples must not be empty.", nameof(samples));
        if ((uint)index > (uint)_length)
            throw new ArgumentOutOfRangeException(nameof(index), "index is out of range.");
        lock (_viewLock)
        {
            if (_buffer is null || _buffer.IsDisposed)
                throw new ObjectDisposedException(nameof(_buffer), "The internal buffer has been disposed.");
            var newLen = checked(_length + samples.Length);
            var result = new POHBuffer<float>(newLen);
            if (index > 0)
            {
                _buffer[0, index].CopyTo(result[0, index]);
            }
            samples.AsSpan().CopyTo(result[index, samples.Length]);
            var rightCount = _length - index;
            if (rightCount > 0)
            {
                _buffer[index, rightCount].CopyTo(result[index + samples.Length, rightCount]);
            }
            _buffer.Dispose();
            _buffer = result;
            _length = newLen;
        }
        OnSamplesModified();
    }

    /// <summary>
    /// Inserts a block of samples at the position corresponding to the specified time point.
    /// </summary>
    /// <param name="timePoint">The time point for the insertion position.</param>
    /// <param name="samples">The sample array to insert.</param>
    public void Insert(TimeSpan timePoint, float[] samples)
    {
        var index = ITimeDomainSignalFp32.TimeToArrayIndexOrLength(timePoint, _samplingRate);
        Insert(index, samples);
    }

    /// <summary>
    /// Removes a range of samples starting at the specified index.
    /// </summary>
    /// <param name="index">The starting index. An index equal to <see cref="Length"/> with count 0 is a no-op.</param>
    /// <param name="count">The number of samples to remove. Must be non-negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the index or count is out of range.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the internal buffer is unavailable.</exception>
    /// <exception cref="InvalidOperationException">Thrown when removal would result in an empty sequence.</exception>
    public void RemoveRange(int index, int count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), "count must be non-negative.");
        if ((uint)index > (uint)_length)
            throw new ArgumentOutOfRangeException(nameof(index), "index is out of range.");
        if (count == 0 || index == _length)
            return;
        if (index + count > _length)
            throw new ArgumentOutOfRangeException(nameof(count), "The specified range exceeds the signal length.");
        lock (_viewLock)
        {
            if (_buffer is null || _buffer.IsDisposed)
                throw new ObjectDisposedException(nameof(_buffer), "The internal buffer has been disposed.");
            var newLen = _length - count;
            if (newLen <= 0) throw new InvalidOperationException("Removal would result in an empty signal.");
            var result = new POHBuffer<float>(newLen);
            if (index > 0)
            {
                _buffer[0, index].CopyTo(result[0, index]);
            }
            var rightStart = index + count;
            var rightCount = _length - rightStart;
            if (rightCount > 0)
            {
                _buffer[rightStart, rightCount].CopyTo(result[index, rightCount]);
            }
            _buffer.Dispose();
            _buffer = result;
            _length = newLen;
        }
        OnSamplesModified();
    }

    /// <summary>
    /// Removes a range of samples corresponding to the specified time interval.
    /// </summary>
    /// <param name="startTimePoint">The start time of the removal range.</param>
    /// <param name="duration">The duration of the removal range.</param>
    public void RemoveRange(TimeSpan startTimePoint, TimeSpan duration)
    {
        var index = ITimeDomainSignalFp32.TimeToArrayIndexOrLength(startTimePoint, _samplingRate);
        var count = ITimeDomainSignalFp32.TimeToArrayIndexOrLength(duration, _samplingRate);
        RemoveRange(index, count);
    }
    #endregion

    #region Dispose

    /// <summary>
    /// Throws <see cref="ObjectDisposedException"/> if the object has been disposed,
    /// preventing access to released resources.
    /// </summary>
    internal void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_buffer is null || _buffer.IsDisposed || _isDisposed, nameof(ModifiableTimeDomainSignalFp32));
    }
    private volatile bool _isDisposed = false;
    /// <summary>
    /// Releases managed and unmanaged resources and suppresses finalization.
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }
    /// <summary>
    /// Releases resources. When <paramref name="disposing"/> is <see langword="true"/>,
    /// managed resources (buffer and channel) are released.
    /// </summary>
    /// <param name="disposing">
    /// <see langword="true"/> to release managed resources; <see langword="false"/> for
    /// the finalizer path (unmanaged resources only).
    /// </param>
    protected virtual void Dispose(bool disposing)
    {
        if (_isDisposed)
            return;
        if (disposing)
        {
            _channel.Writer.Complete();
            while (_channel.Reader.TryRead(out _)) { }
            lock (_viewLock)
            {
                if (_buffer is not null)
                {
                    _buffer.Dispose();
                    _buffer = null;
                }
                _length = 0;
            }
        }
        _isDisposed = true;
    }
    /// <summary>
    /// Destructor. Ensures resources are released if the consumer forgets to call <see cref="Dispose()"/>.
    /// </summary>
    ~ModifiableTimeDomainSignalFp32()
    {
        Dispose(false);
    }
    #endregion
}
