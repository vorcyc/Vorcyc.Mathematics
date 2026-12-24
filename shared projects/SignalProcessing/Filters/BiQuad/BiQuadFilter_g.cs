using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.BiQuad;

/// <summary>
/// BiQuad IIR in <typeparamref name="T"/> (RBJ audio EQ cookbook).
/// </summary>
public class BiQuadFilter<T> : IirFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private T _in1, _in2, _out1, _out2;

    protected BiQuadFilter() : base([T.One, T.Zero, T.Zero], [T.One, T.Zero, T.Zero])
    {
    }

    /// <summary>
    /// Constructs a biquad from the numerator b0, b1, b2 and the denominator a0, a1, a2.
    /// </summary>
    /// <param name="b0">Numerator coefficient of the current sample.</param>
    /// <param name="b1">Numerator coefficient of the previous sample.</param>
    /// <param name="b2">Numerator coefficient two samples back.</param>
    /// <param name="a0">Leading denominator coefficient.</param>
    /// <param name="a1">Denominator coefficient of the previous output.</param>
    /// <param name="a2">Denominator coefficient two outputs back.</param>
    public BiQuadFilter(T b0, T b1, T b2, T a0, T a1, T a2)
        : base([b0, b1, b2], [a0, a1, a2])
    {
    }

    /// <summary>
    /// Filters one sample with b0*x + b1*x1 + b2*x2 - a1*y1 - a2*y2 and shifts the four delays.
    /// </summary>
    /// <param name="sample">Input sample.</param>
    /// <returns>The filtered sample.</returns>
    public override T Process(T sample)
    {
        var output = _b[0] * sample + _b[1] * _in1 + _b[2] * _in2 - _a[1] * _out1 - _a[2] * _out2;
        _in2 = _in1;
        _in1 = sample;
        _out2 = _out1;
        _out1 = output;
        return output;
    }

    /// <summary>
    /// Sets the two input delays and the two output delays to zero.
    /// </summary>
    public override void Reset() => _in1 = _in2 = _out1 = _out2 = T.Zero;

    /// <summary>
    /// Divides b0, b1, b2, a1, and a2 by a0, leaves the stored a0 unchanged, and keeps the delays.
    /// </summary>
    /// <param name="b0">New numerator coefficient of the current sample.</param>
    /// <param name="b1">New numerator coefficient of the previous sample.</param>
    /// <param name="b2">New numerator coefficient two samples back.</param>
    /// <param name="a0">Divisor. The stored leading denominator coefficient is not replaced.</param>
    /// <param name="a1">New denominator coefficient of the previous output.</param>
    /// <param name="a2">New denominator coefficient two outputs back.</param>
    /// <exception cref="ArgumentException">The absolute value of a0 is less than 1e-30.</exception>
    public void Change(T b0, T b1, T b2, T a0, T a1, T a2)
    {
        if (T.Abs(a0) < T.CreateChecked(1e-30))
            throw new ArgumentException("The coefficient a0 can not be zero!");
        _b[0] = b0 / a0;
        _b[1] = b1 / a0;
        _b[2] = b2 / a0;
        _a[1] = a1 / a0;
        _a[2] = a2 / a0;
    }
}

/// <summary>
/// Double-precision biquad. It is <see cref="BiQuadFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class BiQuadFilterFp64 : BiQuadFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="b0"/>, <paramref name="b1"/>, <paramref name="b2"/>, <paramref name="a0"/>, <paramref name="a1"/>, <paramref name="a2"/> to <see cref="BiQuadFilter{T}"/>.
    /// </summary>
    /// <param name="b0">Coefficient b0.</param>
    /// <param name="b1">Coefficient b1.</param>
    /// <param name="b2">Coefficient b2.</param>
    /// <param name="a0">Coefficient a0.</param>
    /// <param name="a1">Coefficient a1.</param>
    /// <param name="a2">Coefficient a2.</param>
    public BiQuadFilterFp64(double b0, double b1, double b2, double a0, double a1, double a2)
        : base(b0, b1, b2, a0, a1, a2)
    {
    }
}

/// <summary>BiQuad lowpass in <typeparamref name="T"/>.</summary>
public class LowPassFilter<T> : BiQuadFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; protected set; }
    /// <summary>
    /// Gets the quality factor. An omitted constructor value is 1.
    /// </summary>
    public T Q { get; protected set; }

    /// <summary>
    /// Constructs a lowpass biquad from the RBJ cookbook formulas and normalizes it.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public LowPassFilter(T frequency, T? q = null) => SetCoefficients(frequency, q ?? T.One);

    /// <summary>
    /// Redesigns the lowpass biquad and keeps the delays. A null q uses 1, not the current Q.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public void Change(T frequency, T? q = null) => SetCoefficients(frequency, q ?? T.One);

    private void SetCoefficients(T frequency, T q)
    {
        Frequency = frequency;
        Q = q;
        var omega = T.CreateChecked(2) * T.Pi * frequency;
        var alpha = T.Sin(omega) / (T.CreateChecked(2) * q);
        var cosw = T.Cos(omega);
        _b[0] = (T.One - cosw) / T.CreateChecked(2);
        _b[1] = T.One - cosw;
        _b[2] = _b[0];
        _a[0] = T.One + alpha;
        _a[1] = T.CreateChecked(-2) * cosw;
        _a[2] = T.One - alpha;
        Normalize();
    }
}

/// <summary>
/// Double-precision lowpass biquad. It is <see cref="LowPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class LowPassFilterFp64 : LowPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="q"/> to <see cref="LowPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. The default is 1.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public LowPassFilterFp64(double frequency, double q = 1) : base(frequency, q) { }
}

/// <summary>BiQuad highpass in <typeparamref name="T"/>.</summary>
public class HighPassFilter<T> : BiQuadFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; protected set; }
    /// <summary>
    /// Gets the quality factor. An omitted constructor value is 1.
    /// </summary>
    public T Q { get; protected set; }

    /// <summary>
    /// Constructs a highpass biquad from the RBJ cookbook formulas and normalizes it.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public HighPassFilter(T frequency, T? q = null) => SetCoefficients(frequency, q ?? T.One);

    /// <summary>
    /// Redesigns the highpass biquad and keeps the delays. A null q uses 1, not the current Q.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public void Change(T frequency, T? q = null) => SetCoefficients(frequency, q ?? T.One);

    private void SetCoefficients(T frequency, T q)
    {
        Frequency = frequency;
        Q = q;
        var omega = T.CreateChecked(2) * T.Pi * frequency;
        var alpha = T.Sin(omega) / (T.CreateChecked(2) * q);
        var cosw = T.Cos(omega);
        _b[0] = (T.One + cosw) / T.CreateChecked(2);
        _b[1] = -(T.One + cosw);
        _b[2] = _b[0];
        _a[0] = T.One + alpha;
        _a[1] = T.CreateChecked(-2) * cosw;
        _a[2] = T.One - alpha;
        Normalize();
    }
}

/// <summary>
/// Double-precision highpass biquad. It is <see cref="HighPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class HighPassFilterFp64 : HighPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="q"/> to <see cref="HighPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. The default is 1.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public HighPassFilterFp64(double frequency, double q = 1) : base(frequency, q) { }
}

/// <summary>BiQuad bandpass in <typeparamref name="T"/>.</summary>
public class BandPassFilter<T> : BiQuadFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; protected set; }
    /// <summary>
    /// Gets the quality factor. An omitted constructor value is 1.
    /// </summary>
    public T Q { get; protected set; }

    /// <summary>
    /// Constructs a bandpass biquad from the RBJ cookbook formulas and normalizes it.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public BandPassFilter(T frequency, T? q = null) => SetCoefficients(frequency, q ?? T.One);

    /// <summary>
    /// Redesigns the bandpass biquad and keeps the delays. A null q uses 1, not the current Q.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public void Change(T frequency, T? q = null) => SetCoefficients(frequency, q ?? T.One);

    private void SetCoefficients(T frequency, T q)
    {
        Frequency = frequency;
        Q = q;
        var omega = T.CreateChecked(2) * T.Pi * frequency;
        var alpha = T.Sin(omega) / (T.CreateChecked(2) * q);
        var cosw = T.Cos(omega);
        _b[0] = alpha;
        _b[1] = T.Zero;
        _b[2] = -_b[0];
        _a[0] = T.One + alpha;
        _a[1] = T.CreateChecked(-2) * cosw;
        _a[2] = T.One - alpha;
        Normalize();
    }
}

/// <summary>
/// Double-precision bandpass biquad. It is <see cref="BandPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class BandPassFilterFp64 : BandPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="q"/> to <see cref="BandPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. The default is 1.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public BandPassFilterFp64(double frequency, double q = 1) : base(frequency, q) { }
}

/// <summary>BiQuad notch in <typeparamref name="T"/>.</summary>
public class NotchFilter<T> : BiQuadFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; protected set; }
    /// <summary>
    /// Gets the quality factor. An omitted constructor value is 1.
    /// </summary>
    public T Q { get; protected set; }

    /// <summary>
    /// Constructs a notch biquad from the RBJ cookbook formulas and normalizes it.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public NotchFilter(T frequency, T? q = null) => SetCoefficients(frequency, q ?? T.One);

    /// <summary>
    /// Redesigns the notch biquad and keeps the delays. A null q uses 1, not the current Q.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public void Change(T frequency, T? q = null) => SetCoefficients(frequency, q ?? T.One);

    private void SetCoefficients(T frequency, T q)
    {
        Frequency = frequency;
        Q = q;
        var omega = T.CreateChecked(2) * T.Pi * frequency;
        var alpha = T.Sin(omega) / (T.CreateChecked(2) * q);
        var cosw = T.Cos(omega);
        _b[0] = T.One;
        _b[1] = T.CreateChecked(-2) * cosw;
        _b[2] = T.One;
        _a[0] = T.One + alpha;
        _a[1] = T.CreateChecked(-2) * cosw;
        _a[2] = T.One - alpha;
        Normalize();
    }
}

/// <summary>
/// Double-precision notch biquad. It is <see cref="NotchFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class NotchFilterFp64 : NotchFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="q"/> to <see cref="NotchFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. The default is 1.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public NotchFilterFp64(double frequency, double q = 1) : base(frequency, q) { }
}

/// <summary>BiQuad allpass in <typeparamref name="T"/>.</summary>
public class AllPassFilter<T> : BiQuadFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; protected set; }
    /// <summary>
    /// Gets the quality factor. An omitted constructor value is 1.
    /// </summary>
    public T Q { get; protected set; }

    /// <summary>
    /// Constructs a allpass biquad from the RBJ cookbook formulas and normalizes it.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public AllPassFilter(T frequency, T? q = null) => SetCoefficients(frequency, q ?? T.One);

    /// <summary>
    /// Redesigns the allpass biquad and keeps the delays. A null q uses 1, not the current Q.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public void Change(T frequency, T? q = null) => SetCoefficients(frequency, q ?? T.One);

    private void SetCoefficients(T frequency, T q)
    {
        Frequency = frequency;
        Q = q;
        var omega = T.CreateChecked(2) * T.Pi * frequency;
        var alpha = T.Sin(omega) / (T.CreateChecked(2) * q);
        var cosw = T.Cos(omega);
        _b[0] = T.One - alpha;
        _b[1] = T.CreateChecked(-2) * cosw;
        _b[2] = T.One + alpha;
        _a[0] = _b[2];
        _a[1] = _b[1];
        _a[2] = _b[0];
        Normalize();
    }
}

/// <summary>
/// Double-precision allpass biquad. It is <see cref="AllPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class AllPassFilterFp64 : AllPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="q"/> to <see cref="AllPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. The default is 1.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public AllPassFilterFp64(double frequency, double q = 1) : base(frequency, q) { }
}

/// <summary>BiQuad peaking EQ in <typeparamref name="T"/>.</summary>
public class PeakFilter<T> : BiQuadFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; protected set; }
    /// <summary>
    /// Gets the quality factor. An omitted constructor value is 1.
    /// </summary>
    public T Q { get; protected set; }
    /// <summary>
    /// Gets the gain in decibels. An omitted constructor value is 1, which is 1 dB rather than unity gain.
    /// </summary>
    public T Gain { get; protected set; }

    /// <summary>
    /// Constructs a peaking biquad from the RBJ cookbook formulas and normalizes it.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <param name="gain">Shelf or peak gain in decibels. Null uses 1, not the current gain. The value is in decibels, and 1 means 1 dB.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public PeakFilter(T frequency, T? q = null, T? gain = null)
        => SetCoefficients(frequency, q ?? T.One, gain ?? T.One);

    /// <summary>
    /// Redesigns the peaking biquad and keeps the delays. A null q uses 1, not the current Q. A null gain uses 1, not the current gain.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <param name="gain">Shelf or peak gain in decibels. Null uses 1, not the current gain. The value is in decibels, and 1 means 1 dB.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public void Change(T frequency, T? q = null, T? gain = null)
        => SetCoefficients(frequency, q ?? T.One, gain ?? T.One);

    private void SetCoefficients(T frequency, T q, T gain)
    {
        Frequency = frequency;
        Q = q;
        Gain = gain;
        var ga = T.Pow(T.CreateChecked(10), gain / T.CreateChecked(40));
        var omega = T.CreateChecked(2) * T.Pi * frequency;
        var alpha = T.Sin(omega) / (T.CreateChecked(2) * q);
        var cosw = T.Cos(omega);
        _b[0] = T.One + alpha * ga;
        _b[1] = T.CreateChecked(-2) * cosw;
        _b[2] = T.One - alpha * ga;
        _a[0] = T.One + alpha / ga;
        _a[1] = T.CreateChecked(-2) * cosw;
        _a[2] = T.One - alpha / ga;
        Normalize();
    }
}

/// <summary>
/// Double-precision peaking biquad. It is <see cref="PeakFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class PeakFilterFp64 : PeakFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="q"/>, <paramref name="gain"/> to <see cref="PeakFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. The default is 1.</param>
    /// <param name="gain">Shelf or peak gain in decibels. The default is 1 dB, not 0 dB.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public PeakFilterFp64(double frequency, double q = 1, double gain = 1) : base(frequency, q, gain) { }
}

/// <summary>BiQuad low shelf in <typeparamref name="T"/>.</summary>
public class LowShelfFilter<T> : BiQuadFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; protected set; }
    /// <summary>
    /// Gets the quality factor. An omitted constructor value is 1.
    /// </summary>
    public T Q { get; protected set; }
    /// <summary>
    /// Gets the gain in decibels. An omitted constructor value is 1, which is 1 dB rather than unity gain.
    /// </summary>
    public T Gain { get; protected set; }

    /// <summary>
    /// Constructs a low-shelf biquad from the RBJ cookbook formulas and normalizes it.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <param name="gain">Shelf or peak gain in decibels. Null uses 1, not the current gain. The value is in decibels, and 1 means 1 dB.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public LowShelfFilter(T frequency, T? q = null, T? gain = null)
        => SetCoefficients(frequency, q ?? T.One, gain ?? T.One);

    /// <summary>
    /// Redesigns the low-shelf biquad and keeps the delays. A null q uses 1, not the current Q. A null gain uses 1, not the current gain.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <param name="gain">Shelf or peak gain in decibels. Null uses 1, not the current gain. The value is in decibels, and 1 means 1 dB.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public void Change(T frequency, T? q = null, T? gain = null)
        => SetCoefficients(frequency, q ?? T.One, gain ?? T.One);

    private void SetCoefficients(T frequency, T q, T gain)
    {
        Frequency = frequency;
        Q = q;
        Gain = gain;
        var ga = T.Pow(T.CreateChecked(10), gain / T.CreateChecked(40));
        var asqrt = T.Sqrt(ga);
        var omega = T.CreateChecked(2) * T.Pi * frequency;
        var alpha = T.Sin(omega) / T.CreateChecked(2) * T.Sqrt((ga + T.One / ga) * (T.One / q - T.One) + T.CreateChecked(2));
        var cosw = T.Cos(omega);
        _b[0] = ga * (ga + T.One - (ga - T.One) * cosw + T.CreateChecked(2) * asqrt * alpha);
        _b[1] = T.CreateChecked(2) * ga * (ga - T.One - (ga + T.One) * cosw);
        _b[2] = ga * (ga + T.One - (ga - T.One) * cosw - T.CreateChecked(2) * asqrt * alpha);
        _a[0] = ga + T.One + (ga - T.One) * cosw + T.CreateChecked(2) * asqrt * alpha;
        _a[1] = T.CreateChecked(-2) * (ga - T.One + (ga + T.One) * cosw);
        _a[2] = ga + T.One + (ga - T.One) * cosw - T.CreateChecked(2) * asqrt * alpha;
        Normalize();
    }
}

/// <summary>
/// Double-precision low-shelf biquad. It is <see cref="LowShelfFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class LowShelfFilterFp64 : LowShelfFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="q"/>, <paramref name="gain"/> to <see cref="LowShelfFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. The default is 1.</param>
    /// <param name="gain">Shelf or peak gain in decibels. The default is 1 dB, not 0 dB.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public LowShelfFilterFp64(double frequency, double q = 1, double gain = 1) : base(frequency, q, gain) { }
}

/// <summary>BiQuad high shelf in <typeparamref name="T"/>.</summary>
public class HighShelfFilter<T> : BiQuadFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; protected set; }
    /// <summary>
    /// Gets the quality factor. An omitted constructor value is 1.
    /// </summary>
    public T Q { get; protected set; }
    /// <summary>
    /// Gets the gain in decibels. An omitted constructor value is 1, which is 1 dB rather than unity gain.
    /// </summary>
    public T Gain { get; protected set; }

    /// <summary>
    /// Constructs a high-shelf biquad from the RBJ cookbook formulas and normalizes it.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <param name="gain">Shelf or peak gain in decibels. Null uses 1, not the current gain. The value is in decibels, and 1 means 1 dB.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public HighShelfFilter(T frequency, T? q = null, T? gain = null)
        => SetCoefficients(frequency, q ?? T.One, gain ?? T.One);

    /// <summary>
    /// Redesigns the high-shelf biquad and keeps the delays. A null q uses 1, not the current Q. A null gain uses 1, not the current gain.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. Null uses 1, not the current Q.</param>
    /// <param name="gain">Shelf or peak gain in decibels. Null uses 1, not the current gain. The value is in decibels, and 1 means 1 dB.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public void Change(T frequency, T? q = null, T? gain = null)
        => SetCoefficients(frequency, q ?? T.One, gain ?? T.One);

    private void SetCoefficients(T frequency, T q, T gain)
    {
        Frequency = frequency;
        Q = q;
        Gain = gain;
        var ga = T.Pow(T.CreateChecked(10), gain / T.CreateChecked(40));
        var asqrt = T.Sqrt(ga);
        var omega = T.CreateChecked(2) * T.Pi * frequency;
        var alpha = T.Sin(omega) / T.CreateChecked(2) * T.Sqrt((ga + T.One / ga) * (T.One / q - T.One) + T.CreateChecked(2));
        var cosw = T.Cos(omega);
        _b[0] = ga * (ga + T.One + (ga - T.One) * cosw + T.CreateChecked(2) * asqrt * alpha);
        _b[1] = T.CreateChecked(-2) * ga * (ga - T.One + (ga + T.One) * cosw);
        _b[2] = ga * (ga + T.One + (ga - T.One) * cosw - T.CreateChecked(2) * asqrt * alpha);
        _a[0] = ga + T.One - (ga - T.One) * cosw + T.CreateChecked(2) * asqrt * alpha;
        _a[1] = T.CreateChecked(2) * (ga - T.One - (ga + T.One) * cosw);
        _a[2] = ga + T.One - (ga - T.One) * cosw - T.CreateChecked(2) * asqrt * alpha;
        Normalize();
    }
}

/// <summary>
/// Double-precision high-shelf biquad. It is <see cref="HighShelfFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class HighShelfFilterFp64 : HighShelfFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/>, <paramref name="q"/>, <paramref name="gain"/> to <see cref="HighShelfFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Frequency in cycles per sample.</param>
    /// <param name="q">Quality factor. The default is 1.</param>
    /// <param name="gain">Shelf or peak gain in decibels. The default is 1 dB, not 0 dB.</param>
    /// <exception cref="ArgumentException">The leading denominator coefficient is too close to zero to normalize.</exception>
    public HighShelfFilterFp64(double frequency, double q = 1, double gain = 1) : base(frequency, q, gain) { }
}
