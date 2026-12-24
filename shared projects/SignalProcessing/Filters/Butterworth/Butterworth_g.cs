using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Butterworth;

/// <summary>Lowpass Butterworth in <typeparamref name="T"/>.</summary>
public class LowPassFilter<T> : ZiFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the normalized cutoff frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; private set; }
    /// <summary>
    /// Gets the filter order, which is one less than the denominator length.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs a lowpass Butterworth filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public LowPassFilter(T frequency, int order) : base(MakeTf(frequency, order)) => Frequency = frequency;

    /// <summary>
    /// Redesigns the lowpass Butterworth cutoff and keeps the filter memory.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public void Change(T frequency)
    {
        Change(MakeTf(frequency, _a.Length - 1));
        Frequency = frequency;
    }

    private static TransferFunction<T> MakeTf(T frequency, int order)
        => DesignFilter.IirLpTf(frequency, PrototypeButterworth.Poles<T>(order));
}

/// <summary>
/// Double-precision lowpass Butterworth filter. It is <see cref="LowPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class LowPassFilterFp64 : LowPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="order"/> to <see cref="LowPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public LowPassFilterFp64(double frequency, int order) : base(frequency, order) { }
}

/// <summary>Highpass Butterworth in <typeparamref name="T"/>.</summary>
public class HighPassFilter<T> : ZiFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the normalized cutoff frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; private set; }
    /// <summary>
    /// Gets the filter order, which is one less than the denominator length.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs a highpass Butterworth filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public HighPassFilter(T frequency, int order) : base(MakeTf(frequency, order)) => Frequency = frequency;

    /// <summary>
    /// Redesigns the highpass Butterworth cutoff and keeps the filter memory.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public void Change(T frequency)
    {
        Change(MakeTf(frequency, _a.Length - 1));
        Frequency = frequency;
    }

    private static TransferFunction<T> MakeTf(T frequency, int order)
        => DesignFilter.IirHpTf(frequency, PrototypeButterworth.Poles<T>(order));
}

/// <summary>
/// Double-precision highpass Butterworth filter. It is <see cref="HighPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class HighPassFilterFp64 : HighPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="order"/> to <see cref="HighPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public HighPassFilterFp64(double frequency, int order) : base(frequency, order) { }
}

/// <summary>Bandpass Butterworth in <typeparamref name="T"/>.</summary>
public class BandPassFilter<T> : ZiFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the lower normalized band edge in cycles per sample.
    /// </summary>
    public T FrequencyLow { get; private set; }
    /// <summary>
    /// Gets the upper normalized band edge in cycles per sample.
    /// </summary>
    public T FrequencyHigh { get; private set; }
    /// <summary>
    /// Gets the prototype order. The transfer function has twice this order.
    /// </summary>
    public int Order => (_a.Length - 1) / 2;

    /// <summary>
    /// Constructs a bandpass Butterworth filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public BandPassFilter(T frequencyLow, T frequencyHigh, int order) : base(MakeTf(frequencyLow, frequencyHigh, order))
    {
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
    }

    /// <summary>
    /// Redesigns the bandpass Butterworth band edges and keeps the filter memory.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public void Change(T frequencyLow, T frequencyHigh)
    {
        Change(MakeTf(frequencyLow, frequencyHigh, (_a.Length - 1) / 2));
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
    }

    private static TransferFunction<T> MakeTf(T frequencyLow, T frequencyHigh, int order)
        => DesignFilter.IirBpTf(frequencyLow, frequencyHigh, PrototypeButterworth.Poles<T>(order));
}

/// <summary>
/// Double-precision bandpass Butterworth filter. It is <see cref="BandPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class BandPassFilterFp64 : BandPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequencyLow"/>, <paramref name="frequencyHigh"/>, <paramref name="order"/> to <see cref="BandPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public BandPassFilterFp64(double frequencyLow, double frequencyHigh, int order) : base(frequencyLow, frequencyHigh, order) { }
}

/// <summary>Bandstop Butterworth in <typeparamref name="T"/>.</summary>
public class BandStopFilter<T> : ZiFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the lower normalized band edge in cycles per sample.
    /// </summary>
    public T FrequencyLow { get; private set; }
    /// <summary>
    /// Gets the upper normalized band edge in cycles per sample.
    /// </summary>
    public T FrequencyHigh { get; private set; }
    /// <summary>
    /// Gets the prototype order. The transfer function has twice this order.
    /// </summary>
    public int Order => (_a.Length - 1) / 2;

    /// <summary>
    /// Constructs a bandstop Butterworth filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public BandStopFilter(T frequencyLow, T frequencyHigh, int order) : base(MakeTf(frequencyLow, frequencyHigh, order))
    {
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
    }

    /// <summary>
    /// Redesigns the bandstop Butterworth band edges and keeps the filter memory.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public void Change(T frequencyLow, T frequencyHigh)
    {
        Change(MakeTf(frequencyLow, frequencyHigh, (_a.Length - 1) / 2));
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
    }

    private static TransferFunction<T> MakeTf(T frequencyLow, T frequencyHigh, int order)
        => DesignFilter.IirBsTf(frequencyLow, frequencyHigh, PrototypeButterworth.Poles<T>(order));
}

/// <summary>
/// Double-precision bandstop Butterworth filter. It is <see cref="BandStopFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class BandStopFilterFp64 : BandStopFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequencyLow"/>, <paramref name="frequencyHigh"/>, <paramref name="order"/> to <see cref="BandStopFilter{T}"/>.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public BandStopFilterFp64(double frequencyLow, double frequencyHigh, int order) : base(frequencyLow, frequencyHigh, order) { }
}
