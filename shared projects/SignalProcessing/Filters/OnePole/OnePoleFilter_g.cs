using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.OnePole;

/// <summary>
/// One-pole IIR in <typeparamref name="T"/>.
/// </summary>
public class OnePoleFilter<T> : IirFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private T _prev;

    protected OnePoleFilter() : base([T.One], [T.One, T.Zero])
    {
    }

    /// <summary>
    /// Constructs a one-pole section with numerator b and denominator 1, a.
    /// </summary>
    /// <param name="b">Numerator coefficient.</param>
    /// <param name="a">Pole coefficient stored as the second denominator term.</param>
    public OnePoleFilter(T b, T a) : base([b], [T.One, a])
    {
    }

    /// <summary>
    /// Returns b0 * sample - a1 * previous output, then stores that output.
    /// </summary>
    /// <param name="sample">Input sample.</param>
    /// <returns>The filtered sample.</returns>
    public override T Process(T sample)
    {
        var output = _b[0] * sample - _a[1] * _prev;
        _prev = output;
        return output;
    }

    /// <summary>
    /// Sets the stored previous output to zero.
    /// </summary>
    public override void Reset() => _prev = T.Zero;
}

/// <summary>
/// Double-precision one-pole filter. It is <see cref="OnePoleFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class OnePoleFilterFp64 : OnePoleFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="b"/> and <paramref name="a"/> to <see cref="OnePoleFilter{T}"/>.
    /// </summary>
    /// <param name="b">Numerator coefficient.</param>
    /// <param name="a">Pole coefficient.</param>
    public OnePoleFilterFp64(double b, double a) : base(b, a) { }
}

/// <summary>One-pole lowpass in <typeparamref name="T"/>.</summary>
public class LowPassFilter<T> : OnePoleFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the cutoff frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; protected set; }

    /// <summary>
    /// Constructs a one-pole lowpass. The pole is -exp(-2 * pi * frequency) and the DC gain is 1.
    /// </summary>
    /// <param name="frequency">Cutoff frequency in cycles per sample.</param>
    public LowPassFilter(T frequency) => SetCoefficients(frequency);

    /// <summary>
    /// Redesigns the one-pole lowpass at frequency.
    /// </summary>
    /// <param name="frequency">New cutoff frequency in cycles per sample.</param>
    public void Change(T frequency) => SetCoefficients(frequency);

    private void SetCoefficients(T frequency)
    {
        Frequency = frequency;
        _a[0] = T.One;
        _a[1] = -T.Exp(T.CreateChecked(-2) * T.Pi * frequency);
        _b[0] = T.One + _a[1];
    }
}

/// <summary>
/// Double-precision one-pole lowpass filter. It is <see cref="LowPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class LowPassFilterFp64 : LowPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/> to <see cref="LowPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Cutoff frequency in cycles per sample.</param>
    public LowPassFilterFp64(double frequency) : base(frequency) { }
}

/// <summary>One-pole highpass in <typeparamref name="T"/>.</summary>
public class HighPassFilter<T> : OnePoleFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Gets the cutoff frequency in cycles per sample.
    /// </summary>
    public T Frequency { get; protected set; }

    /// <summary>
    /// Constructs a one-pole highpass. The pole is exp(-2 * pi * (0.5 - frequency)) and the Nyquist gain is 1.
    /// </summary>
    /// <param name="frequency">Cutoff frequency in cycles per sample.</param>
    public HighPassFilter(T frequency) => SetCoefficients(frequency);

    /// <summary>
    /// Redesigns the one-pole highpass at frequency.
    /// </summary>
    /// <param name="frequency">New cutoff frequency in cycles per sample.</param>
    public void Change(T frequency) => SetCoefficients(frequency);

    private void SetCoefficients(T frequency)
    {
        Frequency = frequency;
        _a[0] = T.One;
        _a[1] = T.Exp(T.CreateChecked(-2) * T.Pi * (T.CreateChecked(0.5) - frequency));
        _b[0] = T.One - _a[1];
    }
}

/// <summary>
/// Double-precision one-pole highpass filter. It is <see cref="HighPassFilter{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class HighPassFilterFp64 : HighPassFilter<double>
{
    /// <summary>
    /// Constructs the filter by forwarding <paramref name="frequency"/> to <see cref="HighPassFilter{T}"/>.
    /// </summary>
    /// <param name="frequency">Cutoff frequency in cycles per sample.</param>
    public HighPassFilterFp64(double frequency) : base(frequency) { }
}
