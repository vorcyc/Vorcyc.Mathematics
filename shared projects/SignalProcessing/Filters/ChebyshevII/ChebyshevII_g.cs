using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.ChebyshevII;

/// <summary>
/// Lowpass Chebyshev-II in <typeparamref name="T"/>. The frequency is the stopband edge in range (0, 0.5), the end points excluded:
/// the gain first reaches <c>-Ripple</c> dB there (like in SciPy's <c>cheby2</c>).
/// </summary>
public class LowPassFilter<T> : ZiFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the normalized cutoff frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; private set; }
    /// <summary>
    /// Gets the stopband attenuation in decibels. Construction uses 20 when the argument is omitted.
    /// </summary>
    public T Ripple { get; private set; }
    /// <summary>
    /// Gets the filter order, which is one less than the denominator length.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs a lowpass Chebyshev type II filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public LowPassFilter(T frequency, int order, T? ripple = null)
        : base(MakeTf(frequency, order, ripple ?? T.CreateChecked(20)))
    {
        Frequency = frequency;
        Ripple = ripple ?? T.CreateChecked(20);
    }

    /// <summary>
    /// Redesigns the lowpass Chebyshev type II cutoff and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="ripple">Stopband attenuation in decibels. Null uses 20, not the attenuation stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public void Change(T frequency, T? ripple = null)
    {
        var rp = ripple ?? T.CreateChecked(20);
        Change(MakeTf(frequency, _a.Length - 1, rp));
        Frequency = frequency;
        Ripple = rp;
    }

    private static TransferFunction<T> MakeTf(T frequency, int order, T ripple)
        => DesignFilter.IirLpTf(frequency, PrototypeChebyshevII.Poles<T>(order, ripple), PrototypeChebyshevII.Zeros<T>(order));
}

/// <summary>
/// Double-precision lowpass Chebyshev type II filter. It is <see cref="LowPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class LowPassFilterFp64 : LowPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="order"/>, <paramref name="ripple"/> to <see cref="LowPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public LowPassFilterFp64(double frequency, int order, double ripple = 20) : base(frequency, order, ripple) { }
}

/// <summary>
/// Highpass Chebyshev-II in <typeparamref name="T"/>. The frequency is the stopband edge in range (0, 0.5), the end points excluded:
/// the gain first reaches <c>-Ripple</c> dB there (like in SciPy's <c>cheby2</c>).
/// </summary>
public class HighPassFilter<T> : ZiFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the normalized cutoff frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; private set; }
    /// <summary>
    /// Gets the stopband attenuation in decibels. Construction uses 20 when the argument is omitted.
    /// </summary>
    public T Ripple { get; private set; }
    /// <summary>
    /// Gets the filter order, which is one less than the denominator length.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs a highpass Chebyshev type II filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public HighPassFilter(T frequency, int order, T? ripple = null)
        : base(MakeTf(frequency, order, ripple ?? T.CreateChecked(20)))
    {
        Frequency = frequency;
        Ripple = ripple ?? T.CreateChecked(20);
    }

    /// <summary>
    /// Redesigns the highpass Chebyshev type II cutoff and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="ripple">Stopband attenuation in decibels. Null uses 20, not the attenuation stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public void Change(T frequency, T? ripple = null)
    {
        var rp = ripple ?? T.CreateChecked(20);
        Change(MakeTf(frequency, _a.Length - 1, rp));
        Frequency = frequency;
        Ripple = rp;
    }

    private static TransferFunction<T> MakeTf(T frequency, int order, T ripple)
        => DesignFilter.IirHpTf(frequency, PrototypeChebyshevII.Poles<T>(order, ripple), PrototypeChebyshevII.Zeros<T>(order));
}

/// <summary>
/// Double-precision highpass Chebyshev type II filter. It is <see cref="HighPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class HighPassFilterFp64 : HighPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="order"/>, <paramref name="ripple"/> to <see cref="HighPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public HighPassFilterFp64(double frequency, int order, double ripple = 20) : base(frequency, order, ripple) { }
}

/// <summary>
/// Bandpass Chebyshev-II in <typeparamref name="T"/>. The frequencies are the stopband edges in range (0, 0.5), the end points excluded:
/// the gain first reaches <c>-Ripple</c> dB there (like in SciPy's <c>cheby2</c>).
/// The order is the order of the lowpass prototype, the transfer function has degree <c>2 * order</c>.
/// </summary>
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
    /// Gets the stopband attenuation in decibels. Construction uses 20 when the argument is omitted.
    /// </summary>
    public T Ripple { get; private set; }
    /// <summary>
    /// Gets the prototype order. The transfer function has twice this order.
    /// </summary>
    public int Order => (_a.Length - 1) / 2;

    /// <summary>
    /// Constructs a bandpass Chebyshev type II filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public BandPassFilter(T frequencyLow, T frequencyHigh, int order, T? ripple = null)
        : base(MakeTf(frequencyLow, frequencyHigh, order, ripple ?? T.CreateChecked(20)))
    {
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        Ripple = ripple ?? T.CreateChecked(20);
    }

    /// <summary>
    /// Redesigns the bandpass Chebyshev type II band edges and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="ripple">Stopband attenuation in decibels. Null uses 20, not the attenuation stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public void Change(T frequencyLow, T frequencyHigh, T? ripple = null)
    {
        var rp = ripple ?? T.CreateChecked(20);
        Change(MakeTf(frequencyLow, frequencyHigh, (_a.Length - 1) / 2, rp));
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        Ripple = rp;
    }

    private static TransferFunction<T> MakeTf(T frequencyLow, T frequencyHigh, int order, T ripple)
        => DesignFilter.IirBpTf(frequencyLow, frequencyHigh,
            PrototypeChebyshevII.Poles<T>(order, ripple), PrototypeChebyshevII.Zeros<T>(order));
}

/// <summary>
/// Double-precision bandpass Chebyshev type II filter. It is <see cref="BandPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class BandPassFilterFp64 : BandPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequencyLow"/>, <paramref name="frequencyHigh"/>, <paramref name="order"/>, <paramref name="ripple"/> to <see cref="BandPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public BandPassFilterFp64(double frequencyLow, double frequencyHigh, int order, double ripple = 20)
        : base(frequencyLow, frequencyHigh, order, ripple) { }
}

/// <summary>
/// Bandstop Chebyshev-II in <typeparamref name="T"/>. The frequencies are the stopband edges in range (0, 0.5), the end points excluded:
/// the gain first reaches <c>-Ripple</c> dB there (like in SciPy's <c>cheby2</c>).
/// The order is the order of the lowpass prototype, the transfer function has degree <c>2 * order</c>.
/// </summary>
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
    /// Gets the stopband attenuation in decibels. Construction uses 20 when the argument is omitted.
    /// </summary>
    public T Ripple { get; private set; }
    /// <summary>
    /// Gets the prototype order. The transfer function has twice this order.
    /// </summary>
    public int Order => (_a.Length - 1) / 2;

    /// <summary>
    /// Constructs a bandstop Chebyshev type II filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public BandStopFilter(T frequencyLow, T frequencyHigh, int order, T? ripple = null)
        : base(MakeTf(frequencyLow, frequencyHigh, order, ripple ?? T.CreateChecked(20)))
    {
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        Ripple = ripple ?? T.CreateChecked(20);
    }

    /// <summary>
    /// Redesigns the bandstop Chebyshev type II band edges and keeps the filter memory. A null ripple uses the construction default, not the value stored on this filter.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="ripple">Stopband attenuation in decibels. Null uses 20, not the attenuation stored on this filter.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public void Change(T frequencyLow, T frequencyHigh, T? ripple = null)
    {
        var rp = ripple ?? T.CreateChecked(20);
        Change(MakeTf(frequencyLow, frequencyHigh, (_a.Length - 1) / 2, rp));
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
        Ripple = rp;
    }

    private static TransferFunction<T> MakeTf(T frequencyLow, T frequencyHigh, int order, T ripple)
        => DesignFilter.IirBsTf(frequencyLow, frequencyHigh,
            PrototypeChebyshevII.Poles<T>(order, ripple), PrototypeChebyshevII.Zeros<T>(order));
}

/// <summary>
/// Double-precision bandstop Chebyshev type II filter. It is <see cref="BandStopFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class BandStopFilterFp64 : BandStopFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequencyLow"/>, <paramref name="frequencyHigh"/>, <paramref name="order"/>, <paramref name="ripple"/> to <see cref="BandStopFilter{T}"/>.
    /// </summary>
    /// <param name="frequencyLow">Lower normalized band edge in cycles per sample.</param>
    /// <param name="frequencyHigh">Upper normalized band edge in cycles per sample.</param>
    /// <param name="order">Prototype order. It must be at least 1.</param>
    /// <param name="ripple">Stopband attenuation in decibels. The default is 20.</param>
    /// <exception cref="ArgumentOutOfRangeException">order is less than 1, or the stopband attenuation is not positive or is too large to evaluate.</exception>
    public BandStopFilterFp64(double frequencyLow, double frequencyHigh, int order, double ripple = 20)
        : base(frequencyLow, frequencyHigh, order, ripple) { }
}
