using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Elliptic;

/// <summary>Lowpass elliptic in <typeparamref name="T"/>.</summary>
public class LowPassFilter<T> : ZiFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the normalized cutoff frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; private set; }
    /// <summary>
    /// Gets the passband ripple in decibels. Construction uses 1 when the argument is omitted.
    /// </summary>
    public T RipplePassband { get; private set; }
    /// <summary>
    /// Gets the stopband attenuation in decibels. Construction uses 20 when the argument is omitted.
    /// </summary>
    public T RippleStopband { get; private set; }
    /// <summary>
    /// Gets the filter order, which is one less than the denominator length.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs a lowpass elliptic filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripplePass">Passband ripple in decibels. Null uses 1.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. Null uses 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public LowPassFilter(T frequency, int order, T? ripplePass = null, T? rippleStop = null)
        : base(MakeTf(frequency, order, ripplePass ?? T.One, rippleStop ?? T.CreateChecked(20)))
    {
        Frequency = frequency;
        RipplePassband = ripplePass ?? T.One;
        RippleStopband = rippleStop ?? T.CreateChecked(20);
    }

    /// <summary>
    /// Redesigns the lowpass elliptic cutoff and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="ripplePass">Passband ripple in decibels. Null uses 1, not the ripple stored on this filter.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. Null uses 20, not the attenuation stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public void Change(T frequency, T? ripplePass = null, T? rippleStop = null)
    {
        var rp = ripplePass ?? T.One;
        var rs = rippleStop ?? T.CreateChecked(20);
        Change(MakeTf(frequency, _a.Length - 1, rp, rs));
        Frequency = frequency;
        RipplePassband = rp;
        RippleStopband = rs;
    }

    private static TransferFunction<T> MakeTf(T frequency, int order, T ripplePass, T rippleStop)
    {
        var transfer = DesignFilter.IirLpTf(frequency,
            PrototypeElliptic.Poles<T>(order, ripplePass, rippleStop),
            PrototypeElliptic.Zeros<T>(order, ripplePass, rippleStop));
        DesignFilter.ApplyEvenOrderPassbandPeak(transfer, order, ripplePass);
        return transfer;
    }
}

/// <summary>
/// Double-precision lowpass elliptic filter. It is <see cref="LowPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class LowPassFilterFp64 : LowPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="order"/>, <paramref name="ripplePass"/>, <paramref name="rippleStop"/> to <see cref="LowPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripplePass">Passband ripple in decibels. The default is 1.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public LowPassFilterFp64(double frequency, int order, double ripplePass = 1, double rippleStop = 20)
        : base(frequency, order, ripplePass, rippleStop) { }
}

/// <summary>Highpass elliptic in <typeparamref name="T"/>.</summary>
public class HighPassFilter<T> : ZiFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the normalized cutoff frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; private set; }
    /// <summary>
    /// Gets the passband ripple in decibels. Construction uses 1 when the argument is omitted.
    /// </summary>
    public T RipplePassband { get; private set; }
    /// <summary>
    /// Gets the stopband attenuation in decibels. Construction uses 20 when the argument is omitted.
    /// </summary>
    public T RippleStopband { get; private set; }
    /// <summary>
    /// Gets the filter order, which is one less than the denominator length.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs a highpass elliptic filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripplePass">Passband ripple in decibels. Null uses 1.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. Null uses 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public HighPassFilter(T frequency, int order, T? ripplePass = null, T? rippleStop = null)
        : base(MakeTf(frequency, order, ripplePass ?? T.One, rippleStop ?? T.CreateChecked(20)))
    {
        Frequency = frequency;
        RipplePassband = ripplePass ?? T.One;
        RippleStopband = rippleStop ?? T.CreateChecked(20);
    }

    /// <summary>
    /// Redesigns the highpass elliptic cutoff and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="ripplePass">Passband ripple in decibels. Null uses 1, not the ripple stored on this filter.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. Null uses 20, not the attenuation stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public void Change(T frequency, T? ripplePass = null, T? rippleStop = null)
    {
        var rp = ripplePass ?? T.One;
        var rs = rippleStop ?? T.CreateChecked(20);
        Change(MakeTf(frequency, _a.Length - 1, rp, rs));
        Frequency = frequency;
        RipplePassband = rp;
        RippleStopband = rs;
    }

    private static TransferFunction<T> MakeTf(T frequency, int order, T ripplePass, T rippleStop)
    {
        var transfer = DesignFilter.IirHpTf(frequency,
            PrototypeElliptic.Poles<T>(order, ripplePass, rippleStop),
            PrototypeElliptic.Zeros<T>(order, ripplePass, rippleStop));
        DesignFilter.ApplyEvenOrderPassbandPeak(transfer, order, ripplePass);
        return transfer;
    }
}

/// <summary>
/// Double-precision highpass elliptic filter. It is <see cref="HighPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class HighPassFilterFp64 : HighPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="order"/>, <paramref name="ripplePass"/>, <paramref name="rippleStop"/> to <see cref="HighPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripplePass">Passband ripple in decibels. The default is 1.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public HighPassFilterFp64(double frequency, int order, double ripplePass = 1, double rippleStop = 20)
        : base(frequency, order, ripplePass, rippleStop) { }
}

/// <summary>Bandpass elliptic in <typeparamref name="T"/>.</summary>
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
    /// Gets the passband ripple in decibels. Construction uses 1 when the argument is omitted.
    /// </summary>
    public T RipplePassband { get; private set; }
    /// <summary>
    /// Gets the stopband attenuation in decibels. Construction uses 20 when the argument is omitted.
    /// </summary>
    public T RippleStopband { get; private set; }
    /// <summary>
    /// Gets the prototype order. The transfer function has twice this order.
    /// </summary>
    public int Order => (_a.Length - 1) / 2;

    /// <summary>
    /// Constructs a bandpass elliptic filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripplePass">Passband ripple in decibels. Null uses 1.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. Null uses 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public BandPassFilter(T frequencyLow, T frequencyHigh, int order, T? ripplePass = null, T? rippleStop = null)
        : base(MakeTf(frequencyLow, frequencyHigh, order, ripplePass ?? T.One, rippleStop ?? T.CreateChecked(20)))
    {
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        RipplePassband = ripplePass ?? T.One;
        RippleStopband = rippleStop ?? T.CreateChecked(20);
    }

    /// <summary>
    /// Redesigns the bandpass elliptic band edges and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="ripplePass">Passband ripple in decibels. Null uses 1, not the ripple stored on this filter.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. Null uses 20, not the attenuation stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public void Change(T frequencyLow, T frequencyHigh, T? ripplePass = null, T? rippleStop = null)
    {
        var rp = ripplePass ?? T.One;
        var rs = rippleStop ?? T.CreateChecked(20);
        Change(MakeTf(frequencyLow, frequencyHigh, (_a.Length - 1) / 2, rp, rs));
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        RipplePassband = rp;
        RippleStopband = rs;
    }

    private static TransferFunction<T> MakeTf(T frequencyLow, T frequencyHigh, int order, T ripplePass, T rippleStop)
    {
        var transfer = DesignFilter.IirBpTf(frequencyLow, frequencyHigh,
            PrototypeElliptic.Poles<T>(order, ripplePass, rippleStop),
            PrototypeElliptic.Zeros<T>(order, ripplePass, rippleStop));
        DesignFilter.ApplyEvenOrderPassbandPeak(transfer, order, ripplePass);
        return transfer;
    }
}

/// <summary>
/// Double-precision bandpass elliptic filter. It is <see cref="BandPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class BandPassFilterFp64 : BandPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequencyLow"/>, <paramref name="frequencyHigh"/>, <paramref name="order"/>, <paramref name="ripplePass"/>, <paramref name="rippleStop"/> to <see cref="BandPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripplePass">Passband ripple in decibels. The default is 1.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public BandPassFilterFp64(double frequencyLow, double frequencyHigh, int order, double ripplePass = 1, double rippleStop = 20)
        : base(frequencyLow, frequencyHigh, order, ripplePass, rippleStop) { }
}

/// <summary>Bandstop elliptic in <typeparamref name="T"/>.</summary>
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
    /// Gets the passband ripple in decibels. Construction uses 1 when the argument is omitted.
    /// </summary>
    public T RipplePassband { get; private set; }
    /// <summary>
    /// Gets the stopband attenuation in decibels. Construction uses 20 when the argument is omitted.
    /// </summary>
    public T RippleStopband { get; private set; }
    /// <summary>
    /// Gets the prototype order. The transfer function has twice this order.
    /// </summary>
    public int Order => (_a.Length - 1) / 2;

    /// <summary>
    /// Constructs a bandstop elliptic filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripplePass">Passband ripple in decibels. Null uses 1.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. Null uses 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public BandStopFilter(T frequencyLow, T frequencyHigh, int order, T? ripplePass = null, T? rippleStop = null)
        : base(MakeTf(frequencyLow, frequencyHigh, order, ripplePass ?? T.One, rippleStop ?? T.CreateChecked(20)))
    {
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        RipplePassband = ripplePass ?? T.One;
        RippleStopband = rippleStop ?? T.CreateChecked(20);
    }

    /// <summary>
    /// Redesigns the bandstop elliptic band edges and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="ripplePass">Passband ripple in decibels. Null uses 1, not the ripple stored on this filter.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. Null uses 20, not the attenuation stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public void Change(T frequencyLow, T frequencyHigh, T? ripplePass = null, T? rippleStop = null)
    {
        var rp = ripplePass ?? T.One;
        var rs = rippleStop ?? T.CreateChecked(20);
        Change(MakeTf(frequencyLow, frequencyHigh, (_a.Length - 1) / 2, rp, rs));
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        RipplePassband = rp;
        RippleStopband = rs;
    }

    private static TransferFunction<T> MakeTf(T frequencyLow, T frequencyHigh, int order, T ripplePass, T rippleStop)
    {
        var transfer = DesignFilter.IirBsTf(frequencyLow, frequencyHigh,
            PrototypeElliptic.Poles<T>(order, ripplePass, rippleStop),
            PrototypeElliptic.Zeros<T>(order, ripplePass, rippleStop));
        DesignFilter.ApplyEvenOrderPassbandPeak(transfer, order, ripplePass);
        return transfer;
    }
}

/// <summary>
/// Double-precision bandstop elliptic filter. It is <see cref="BandStopFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class BandStopFilterFp64 : BandStopFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequencyLow"/>, <paramref name="frequencyHigh"/>, <paramref name="order"/>, <paramref name="ripplePass"/>, <paramref name="rippleStop"/> to <see cref="BandStopFilter{T}"/>.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripplePass">Passband ripple in decibels. The default is 1.</param>
    /// <param name="rippleStop">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1.</exception>
    /// <exception cref="ArgumentException">The stopband attenuation is not greater than the passband ripple.</exception>
    public BandStopFilterFp64(double frequencyLow, double frequencyHigh, int order, double ripplePass = 1, double rippleStop = 20)
        : base(frequencyLow, frequencyHigh, order, ripplePass, rippleStop) { }
}
