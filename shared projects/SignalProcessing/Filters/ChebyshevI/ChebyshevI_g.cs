using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.ChebyshevI;

/// <summary>Lowpass Chebyshev-I in <typeparamref name="T"/>.</summary>
public class LowPassFilter<T> : ZiFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the normalized cutoff frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; private set; }
    /// <summary>
    /// Gets the passband ripple in decibels. Construction uses 0.1 when the argument is omitted.
    /// </summary>
    public T Ripple { get; private set; }
    /// <summary>
    /// Gets the filter order, which is one less than the denominator length.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs a lowpass Chebyshev type I filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Passband ripple in decibels. The default is 0.1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public LowPassFilter(T frequency, int order, T? ripple = null)
        : base(MakeTf(frequency, order, ripple ?? T.CreateChecked(0.1)))
    {
        Frequency = frequency;
        Ripple = ripple ?? T.CreateChecked(0.1);
    }

    /// <summary>
    /// Redesigns the lowpass Chebyshev type I cutoff and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="ripple">Passband ripple in decibels. Null uses 0.1, not the ripple stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public void Change(T frequency, T? ripple = null)
    {
        var rp = ripple ?? T.CreateChecked(0.1);
        Change(MakeTf(frequency, _a.Length - 1, rp));
        Frequency = frequency;
        Ripple = rp;
    }

    private static TransferFunction<T> MakeTf(T frequency, int order, T ripple)
    {
        var transfer = DesignFilter.IirLpTf(frequency, PrototypeChebyshevI.Poles<T>(order, ripple));
        DesignFilter.ApplyEvenOrderPassbandPeak(transfer, order, ripple);
        return transfer;
    }
}

/// <summary>
/// Double-precision lowpass Chebyshev type I filter. It is <see cref="LowPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class LowPassFilterFp64 : LowPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="order"/>, <paramref name="ripple"/> to <see cref="LowPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Passband ripple in decibels. The default is 0.1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public LowPassFilterFp64(double frequency, int order, double ripple = 0.1) : base(frequency, order, ripple) { }
}

/// <summary>Highpass Chebyshev-I in <typeparamref name="T"/>.</summary>
public class HighPassFilter<T> : ZiFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the normalized cutoff frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; private set; }
    /// <summary>
    /// Gets the passband ripple in decibels. Construction uses 0.1 when the argument is omitted.
    /// </summary>
    public T Ripple { get; private set; }
    /// <summary>
    /// Gets the filter order, which is one less than the denominator length.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs a highpass Chebyshev type I filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Passband ripple in decibels. The default is 0.1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public HighPassFilter(T frequency, int order, T? ripple = null)
        : base(MakeTf(frequency, order, ripple ?? T.CreateChecked(0.1)))
    {
        Frequency = frequency;
        Ripple = ripple ?? T.CreateChecked(0.1);
    }

    /// <summary>
    /// Redesigns the highpass Chebyshev type I cutoff and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="ripple">Passband ripple in decibels. Null uses 0.1, not the ripple stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public void Change(T frequency, T? ripple = null)
    {
        var rp = ripple ?? T.CreateChecked(0.1);
        Change(MakeTf(frequency, _a.Length - 1, rp));
        Frequency = frequency;
        Ripple = rp;
    }

    private static TransferFunction<T> MakeTf(T frequency, int order, T ripple)
    {
        var transfer = DesignFilter.IirHpTf(frequency, PrototypeChebyshevI.Poles<T>(order, ripple));
        DesignFilter.ApplyEvenOrderPassbandPeak(transfer, order, ripple);
        return transfer;
    }
}

/// <summary>
/// Double-precision highpass Chebyshev type I filter. It is <see cref="HighPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class HighPassFilterFp64 : HighPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="order"/>, <paramref name="ripple"/> to <see cref="HighPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Passband ripple in decibels. The default is 0.1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public HighPassFilterFp64(double frequency, int order, double ripple = 0.1) : base(frequency, order, ripple) { }
}

/// <summary>Bandpass Chebyshev-I in <typeparamref name="T"/>.</summary>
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
    /// Gets the passband ripple in decibels. Construction uses 0.1 when the argument is omitted.
    /// </summary>
    public T Ripple { get; private set; }
    /// <summary>
    /// Gets the prototype order. The transfer function has twice this order.
    /// </summary>
    public int Order => (_a.Length - 1) / 2;

    /// <summary>
    /// Constructs a bandpass Chebyshev type I filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Passband ripple in decibels. The default is 0.1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public BandPassFilter(T frequencyLow, T frequencyHigh, int order, T? ripple = null)
        : base(MakeTf(frequencyLow, frequencyHigh, order, ripple ?? T.CreateChecked(0.1)))
    {
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        Ripple = ripple ?? T.CreateChecked(0.1);
    }

    /// <summary>
    /// Redesigns the bandpass Chebyshev type I band edges and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="ripple">Passband ripple in decibels. Null uses 0.1, not the ripple stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public void Change(T frequencyLow, T frequencyHigh, T? ripple = null)
    {
        var rp = ripple ?? T.CreateChecked(0.1);
        Change(MakeTf(frequencyLow, frequencyHigh, (_a.Length - 1) / 2, rp));
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        Ripple = rp;
    }

    private static TransferFunction<T> MakeTf(T frequencyLow, T frequencyHigh, int order, T ripple)
    {
        var transfer = DesignFilter.IirBpTf(frequencyLow, frequencyHigh, PrototypeChebyshevI.Poles<T>(order, ripple));
        DesignFilter.ApplyEvenOrderPassbandPeak(transfer, order, ripple);
        return transfer;
    }
}

/// <summary>
/// Double-precision bandpass Chebyshev type I filter. It is <see cref="BandPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class BandPassFilterFp64 : BandPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequencyLow"/>, <paramref name="frequencyHigh"/>, <paramref name="order"/>, <paramref name="ripple"/> to <see cref="BandPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Passband ripple in decibels. The default is 0.1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public BandPassFilterFp64(double frequencyLow, double frequencyHigh, int order, double ripple = 0.1)
        : base(frequencyLow, frequencyHigh, order, ripple) { }
}

/// <summary>Bandstop Chebyshev-I in <typeparamref name="T"/>.</summary>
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
    /// Gets the passband ripple in decibels. Construction uses 0.1 when the argument is omitted.
    /// </summary>
    public T Ripple { get; private set; }
    /// <summary>
    /// Gets the prototype order. The transfer function has twice this order.
    /// </summary>
    public int Order => (_a.Length - 1) / 2;

    /// <summary>
    /// Constructs a bandstop Chebyshev type I filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Passband ripple in decibels. The default is 0.1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public BandStopFilter(T frequencyLow, T frequencyHigh, int order, T? ripple = null)
        : base(MakeTf(frequencyLow, frequencyHigh, order, ripple ?? T.CreateChecked(0.1)))
    {
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        Ripple = ripple ?? T.CreateChecked(0.1);
    }

    /// <summary>
    /// Redesigns the bandstop Chebyshev type I band edges and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="ripple">Passband ripple in decibels. Null uses 0.1, not the ripple stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public void Change(T frequencyLow, T frequencyHigh, T? ripple = null)
    {
        var rp = ripple ?? T.CreateChecked(0.1);
        Change(MakeTf(frequencyLow, frequencyHigh, (_a.Length - 1) / 2, rp));
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        Ripple = rp;
    }

    private static TransferFunction<T> MakeTf(T frequencyLow, T frequencyHigh, int order, T ripple)
    {
        var transfer = DesignFilter.IirBsTf(frequencyLow, frequencyHigh, PrototypeChebyshevI.Poles<T>(order, ripple));
        DesignFilter.ApplyEvenOrderPassbandPeak(transfer, order, ripple);
        return transfer;
    }
}

/// <summary>
/// Double-precision bandstop Chebyshev type I filter. It is <see cref="BandStopFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class BandStopFilterFp64 : BandStopFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequencyLow"/>, <paramref name="frequencyHigh"/>, <paramref name="order"/>, <paramref name="ripple"/> to <see cref="BandStopFilter{T}"/>.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Passband ripple in decibels. The default is 0.1.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    public BandStopFilterFp64(double frequencyLow, double frequencyHigh, int order, double ripple = 0.1)
        : base(frequencyLow, frequencyHigh, order, ripple) { }
}
