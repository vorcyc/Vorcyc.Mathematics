using System.Diagnostics.CodeAnalysis;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;


/// <summary>
/// Represents a read-only view over a contiguous segment of a <see cref="SignalFp32"/>,
/// providing lazily computed time-domain characteristics and frequency-domain transforms.
/// </summary>
public readonly struct SignalSegmentFp32 : ITimeDomainSignalFp32, ISingleThreadTimeDomainSignalFp32
{

    private readonly SignalFp32 _signal;
    private readonly int _start, _length;
    private readonly TimeSpan _startTime, _duration;
    private readonly Lazy<float> _lazyAmplitude;
    private readonly Lazy<float> _lazyTotalPower;
    private readonly Lazy<float> _lazyAveragePower;
    private readonly Lazy<float> _lazyTotalEnergy;
    private readonly Lazy<float> _lazyAverageEnergy;
    private readonly Lazy<float> _lazyRms;
    private readonly Lazy<float> _lazyZeroCrossingRate;
    private readonly Lazy<float> _lazyEntropy;

    internal SignalSegmentFp32(SignalFp32 signal, int start, int length)
    {
        _signal = signal;
        _start = start; _length = length;
        _startTime = ITimeDomainSignalFp32.ArrayIndexOrLengthToTime(_start, _signal.SamplingRate);
        _duration = ITimeDomainSignalFp32.ArrayIndexOrLengthToTime(_length, _signal.SamplingRate);

        //var span = signal._baseSamples!.AsSpan(_start, _length);
        _lazyAmplitude = new Lazy<float>(() => TimeDomainCharacteristicOps.GetAmplitude(signal.GetSegmentSamples(start, length), ComputingContext.Auto), isThreadSafe: true);
        _lazyTotalPower = new Lazy<float>(() => TimeDomainCharacteristicOps.GetTotalPower(signal.GetSegmentSamples(start, length), ComputingContext.Auto), isThreadSafe: true);
        _lazyAveragePower = new Lazy<float>(() => TimeDomainCharacteristicOps.GetAveragePower(signal.GetSegmentSamples(start, length), ComputingContext.Auto), isThreadSafe: true);
        _lazyTotalEnergy = new Lazy<float>(() => TimeDomainCharacteristicOps.GetTotalEnergy(signal.GetSegmentSamples(start, length), ComputingContext.Auto), isThreadSafe: true);
        _lazyAverageEnergy = new Lazy<float>(() => TimeDomainCharacteristicOps.GetAverageEnergy(signal.GetSegmentSamples(start, length), ComputingContext.Auto), isThreadSafe: true);
        _lazyRms = new Lazy<float>(() => TimeDomainCharacteristicOps.GetRms(signal.GetSegmentSamples(start, length), ComputingContext.Auto), isThreadSafe: true);
        _lazyZeroCrossingRate = new Lazy<float>(() => TimeDomainCharacteristicOps.GetZeroCrossingRate(signal.GetSegmentSamples(start, length), ComputingContext.Auto), isThreadSafe: true);
        _lazyEntropy = new Lazy<float>(() => TimeDomainCharacteristicOps.GetEntropy(signal.GetSegmentSamples(start, length), ComputingContext.Auto), isThreadSafe: true);

    }

    /// <summary>
    /// Gets the parent <see cref="Signals.SignalFp32"/> that this segment belongs to.
    /// </summary>
    public SignalFp32 SignalFp32 => _signal;

    /// <summary>
    /// Gets the starting index of this segment within the parent signal's sample buffer.
    /// </summary>
    public int Start => _start;

    /// <summary>
    /// Gets the start time of this segment relative to the beginning of the parent signal.
    /// </summary>
    public TimeSpan StartTime => _startTime;


    #region SignalFp32 Properties


    /// <summary>
    /// Gets a <see cref="Span{T}"/> view over the sample data of this segment.
    /// </summary>
    public Span<float> Samples => _signal.GetSegmentSamples(_start, _length);

    /// <inheritdoc cref="ITimeDomainSignalFp32.Length"/>
    public int Length => _length;

    /// <inheritdoc cref="ITimeDomainSignalFp32.SamplingRate"/>
    public float SamplingRate => _signal.SamplingRate;

    /// <inheritdoc cref="ITimeDomainSignalFp32.Duration"/>
    public TimeSpan Duration => _duration;

    /// <inheritdoc cref="ITimeDomainSignalFp32.NotifySamplesModified"/>
    public void NotifySamplesModified()
    {
        // 清除所有延迟计算缓存
        _signal.NotifySamplesModified();
    }

    #endregion


    #region Time-Domain Characteristics

    ///// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Amplitude"/>
    //public float Amplitude => ITimeDomainCharacteristicsFp32.GetAmplitude_SIMD(Samples);

    ///// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Period"/>
    //public float Period => _signal.Period;

    ///// <inheritdoc cref="ITimeDomainCharacteristicsFp32.TotalPower"/>
    //public float TotalPower => ITimeDomainCharacteristicsFp32.GetTotalPower_SIMD(Samples);

    ///// <inheritdoc cref="ITimeDomainCharacteristicsFp32.AveragePower"/>
    //public float AveragePower => ITimeDomainCharacteristicsFp32.GetAveragePower_SIMD(Samples);

    ///// <inheritdoc cref="ITimeDomainCharacteristicsFp32.TotalEnergy"/>
    //public float TotalEnergy => ITimeDomainCharacteristicsFp32.GetTotalEnergy_SIMD(Samples);

    ///// <inheritdoc cref="ITimeDomainCharacteristicsFp32.AverageEnergy"/>
    //public float AverageEnergy => ITimeDomainCharacteristicsFp32.GetAverageEnergy_SIMD(Samples);

    ///// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Rms"/>
    //public float Rms => ITimeDomainCharacteristicsFp32.GetRms_SIMD(Samples);

    ///// <inheritdoc cref="ITimeDomainCharacteristicsFp32.ZeroCrossingRate"/>
    //public float ZeroCrossingRate => ITimeDomainCharacteristicsFp32.GetZeroCrossingRate_NEWSIMD_Grok(Samples);

    ///// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Entropy"/>
    //public float Entropy => ITimeDomainCharacteristicsFp32.GetEntropy_SIMD(Samples);

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Amplitude"/>
    public float Amplitude => _lazyAmplitude.Value;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Period"/>
    public float Period => _signal.Period;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.TotalPower"/>
    public float TotalPower => _lazyTotalPower.Value;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.AveragePower"/>
    public float AveragePower => _lazyAveragePower.Value;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.TotalEnergy"/>
    public float TotalEnergy => _lazyTotalEnergy.Value;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.AverageEnergy"/>
    public float AverageEnergy => _lazyAverageEnergy.Value;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Rms"/>
    public float Rms => _lazyRms.Value;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.ZeroCrossingRate"/>
    public float ZeroCrossingRate => _lazyZeroCrossingRate.Value;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.Entropy"/>
    public float Entropy => _lazyEntropy.Value;

    /// <inheritdoc cref="ITimeDomainCharacteristicsFp32.GetEntropy(int)"/>
    public float GetEntropy(int binCount = 32) => TimeDomainCharacteristicOps.GetEntropy(Samples, binCount);


    #endregion


    #region Decouple
    
    /// <summary>
    /// Decouples this segment from its parent signal and returns an independent <see cref="SignalFp32"/>
    /// containing a copy of the segment's sample data.
    /// </summary>
    /// <returns>A new standalone <see cref="SignalFp32"/> instance.</returns>
    public SignalFp32 Decouple()
    {
        var result = new SignalFp32(this._length, this._signal.SamplingRate);
        this.Samples.CopyTo(result.Samples);
        return result;
    }

    #endregion


    #region To Frequency-domain    

    /// <inheritdoc/>
    public FrequencyDomainFp32 TransformToFrequencyDomain(ComputingContext? context = null, WindowType? window = null)
    {
        if (window is null && _length.IsPowerOf2)
        {
            var result = new Vorcyc.Mathematics.Numerics.ComplexFp32[_length];
            FastFourierTransform.Forward(Samples, result, context);
            return new FrequencyDomainFp32(_start, _length, _length, result, this, null);
        }

        var windowedSamples = ITimeDomainSignalFp32.PadZerosAndWindowing(Samples, _length.NextPowerOf2, window);
        FastFourierTransform.Forward(windowedSamples, 0, out var resultPadded, windowedSamples.Length, context);
        return new FrequencyDomainFp32(_start, windowedSamples.Length, _length, resultPadded, this, window);
    }

    #endregion


    #region Resample    

    /// <summary>
    /// Resamples this segment to the specified sampling rate and returns a new independent <see cref="SignalFp32"/>.
    /// </summary>
    /// <param name="destnationSamplingRate">The target sampling rate in Hz.</param>
    /// <param name="filter">An optional FIR anti-aliasing filter. If <see langword="null"/>, one is created automatically when downsampling.</param>
    /// <param name="order">The sinc interpolation kernel half-width. Defaults to 15.</param>
    /// <returns>A new <see cref="SignalFp32"/> resampled at the target rate.</returns>
    public SignalFp32 Resample(
            float destinationSamplingRate,
            FirFilterFp32? filter = null,
            int order = 15)
    {
        return SignalResamplingExtension.Resample(this, destinationSamplingRate, filter, order);
    }

    #endregion


    #region overrides

    /// <summary>
    /// Determines whether the specified object is equal to the current SignalSegmentFp32 instance.
    /// </summary>
    /// <param name="obj">The object to compare with the current SignalSegmentFp32 instance.</param>
    /// <returns>true if the specified object is a SignalSegmentFp32 and has the same signal, start, and length as the current
    /// instance; otherwise, false.</returns>
    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        return obj is SignalSegmentFp32 segment &&
               EqualityComparer<SignalFp32>.Default.Equals(_signal, segment._signal) &&
               _start == segment._start &&
               _length == segment._length;
    }

    /// <summary>
    /// Returns a string that represents the current object, including a comma-separated list of sample values and the total
    /// item count.
    /// </summary>
    /// <remarks>If the collection contains more than 50 items, only the first 50 are included in the output, followed
    /// by an ellipsis to indicate additional items.</remarks>
    /// <returns>A string representation of the object that lists up to 50 sample values, followed by the total number of items in
    /// the collection.</returns>
    public override string ToString()
    {
        const int Max = 50;
        var sb = new System.Text.StringBuilder("[");
        int count = Math.Min(_length, Max);
        for (int i = 0; i < count; i++)
        {
            sb.Append(Samples[i]);
            if (i < count - 1) sb.Append(", ");
        }
        if (_length > Max) sb.Append("... ");
        sb.Append($"({_length} items)]");
        return sb.ToString();
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        //return (_signal.GetHashCode(), _start, _length).GetHashCode();
        return HashCode.Combine(_signal.GetHashCode(), _start, _length);
    }

    #endregion

}