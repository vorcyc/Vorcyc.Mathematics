namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Numerics;

/// <summary>
/// Argument checks of the adaptive filters. The general <see cref="Guard"/> helpers let NaN (and some of them infinity) pass, which ends as NaN
/// weights with the first sample, so the filters check their numeric arguments with these helpers.
/// </summary>
internal static class AdaptiveArgument
{
    /// <summary>
    /// The value must be a finite number greater than zero.
    /// </summary>
    public static void Positive(float value, string name)
    {
        if (!(float.IsFinite(value) && value > 0))
            throw new ArgumentOutOfRangeException(name, value, $"{name} must be a positive finite number.");
    }

    /// <summary>
    /// The value must be a finite number greater than zero.
    /// </summary>
    public static void Positive(double value, string name)
    {
        if (!(double.IsFinite(value) && value > 0))
            throw new ArgumentOutOfRangeException(name, value, $"{name} must be a positive finite number.");
    }

    /// <summary>
    /// The value must be a finite number that is not negative.
    /// </summary>
    public static void NonNegative(float value, string name)
    {
        if (!(float.IsFinite(value) && value >= 0))
            throw new ArgumentOutOfRangeException(name, value, $"{name} must be a finite number that is not negative.");
    }

    /// <summary>
    /// The value must be a finite number.
    /// </summary>
    public static void Finite(float value, string name)
    {
        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(name, value, $"{name} must be a finite number.");
    }

    /// <summary>
    /// The value must lie in [<paramref name="low"/>, <paramref name="high"/>] (NaN and infinity do not).
    /// </summary>
    public static void InRange(float value, float low, float high, string name)
    {
        if (!(value >= low && value <= high))
            throw new ArgumentOutOfRangeException(name, value, $"{name} must be in [{low}, {high}].");
    }

    /// <summary>
    /// Every value must be a finite number: weights that are not make every output, and so every error, non-finite, and the filter would never adapt (or recover) again.
    /// </summary>
    public static void AllFinite(ReadOnlySpan<float> values, string name)
    {
        foreach (var value in values)
        {
            if (!float.IsFinite(value))
                throw new ArgumentException($"{name} must contain finite numbers only.", name);
        }
    }

    /// <summary>
    /// Every real and imaginary part must be a finite number.
    /// </summary>
    public static void AllFinite(ReadOnlySpan<ComplexFp32> values, string name)
    {
        foreach (var value in values)
        {
            if (!float.IsFinite(value.Real) || !float.IsFinite(value.Imaginary))
                throw new ArgumentException($"{name} must contain finite numbers only.", name);
        }
    }

    /// <summary>
    /// The leakage must be finite and not negative, and the share of the weights that is forgotten per sample, leakage · <paramref name="mu"/>, must not exceed 1.
    /// </summary>
    public static void Leakage(float leakage, float mu)
    {
        NonNegative(leakage, nameof(leakage));
        if ((double)leakage * mu > 1)
            throw new ArgumentOutOfRangeException(nameof(leakage), leakage, "leakage · mu must not exceed 1: it is the share of the weights that is forgotten per sample.");
    }

    /// <summary>The value must be a finite number greater than zero.</summary>
    public static void Positive<T>(T value, string name)
        where T : IFloatingPointIeee754<T>
    {
        if (!(T.IsFinite(value) && value > T.Zero))
            throw new ArgumentOutOfRangeException(name, value, $"{name} must be a positive finite number.");
    }

    /// <summary>The value must be a finite number that is not negative.</summary>
    public static void NonNegative<T>(T value, string name)
        where T : IFloatingPointIeee754<T>
    {
        if (!(T.IsFinite(value) && value >= T.Zero))
            throw new ArgumentOutOfRangeException(name, value, $"{name} must be a finite number that is not negative.");
    }

    /// <summary>The value must be a finite number.</summary>
    public static void Finite<T>(T value, string name)
        where T : IFloatingPointIeee754<T>
    {
        if (!T.IsFinite(value))
            throw new ArgumentOutOfRangeException(name, value, $"{name} must be a finite number.");
    }

    /// <summary>The value must lie in [<paramref name="low"/>, <paramref name="high"/>].</summary>
    public static void InRange<T>(T value, T low, T high, string name)
        where T : IFloatingPointIeee754<T>
    {
        if (!(value >= low && value <= high))
            throw new ArgumentOutOfRangeException(name, value, $"{name} must be in [{low}, {high}].");
    }

    /// <summary>Every value must be a finite number.</summary>
    public static void AllFinite<T>(ReadOnlySpan<T> values, string name)
        where T : IFloatingPointIeee754<T>
    {
        foreach (var value in values)
        {
            if (!T.IsFinite(value))
                throw new ArgumentException($"{name} must contain finite numbers only.", name);
        }
    }

    /// <summary>Every real and imaginary part must be a finite number.</summary>
    public static void AllFinite<T>(ReadOnlySpan<Complex<T>> values, string name)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        foreach (var value in values)
        {
            if (!T.IsFinite(value.Real) || !T.IsFinite(value.Imaginary))
                throw new ArgumentException($"{name} must contain finite numbers only.", name);
        }
    }

    /// <summary>
    /// The leakage must be finite and not negative, and leakage · <paramref name="mu"/> must not exceed 1.
    /// </summary>
    public static void Leakage<T>(T leakage, T mu)
        where T : IFloatingPointIeee754<T>
    {
        NonNegative(leakage, nameof(leakage));
        var product = leakage * mu;
        if (!T.IsFinite(product) || product > T.One)
            throw new ArgumentOutOfRangeException(nameof(leakage), leakage, "leakage · mu must not exceed 1: it is the share of the weights that is forgotten per sample.");
    }

    /// <summary>
    /// A finite value <typeparamref name="T"/> can represent. Values that overflow or underflow use a nearby finite extreme.
    /// </summary>
    public static T Representable<T>(double value)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (double.IsNaN(value))
            return T.NaN;
        if (double.IsPositiveInfinity(value))
            return T.PositiveInfinity;
        if (double.IsNegativeInfinity(value))
            return T.NegativeInfinity;

        var created = T.CreateTruncating(value);
        if (value > 0 && !(created > T.Zero))
            return SmallestPositive<T>();
        if (value < 0 && !(created < T.Zero))
            return -SmallestPositive<T>();
        if (!T.IsFinite(created))
            return value > 0 ? T.MaxValue / T.CreateTruncating(16) : T.MinValue / T.CreateTruncating(16);
        return created;
    }

    /// <summary>Growth bound of an inverse correlation trace (the historical 1e16 factor, or a value <typeparamref name="T"/> can hold).</summary>
    public static T GrowthFactor<T>()
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        // float cannot form the rank-1 update once a diagonal reaches about 1e16: the product overflows.
        // The bound is therefore tighter in single precision and is reached sooner under weak excitation.
        double requested = typeof(T) == typeof(float) ? 1e8 : 1e16;
        var factor = T.CreateTruncating(requested);
        if (T.IsFinite(factor) && factor > T.One)
            return factor;
        return T.MaxValue / T.CreateTruncating(16);
    }

    static T SmallestPositive<T>()
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        double decade = 1e-30;
        for (var i = 0; i < 24; i++)
        {
            var v = T.CreateTruncating(decade);
            if (v > T.Zero && T.IsFinite(v))
                return v;
            decade *= 10;
        }

        return T.Epsilon > T.Zero ? T.Epsilon : T.One;
    }

    /// <summary>True when the resolved mode is SIMD or parallel, so a dot product or weight increment should use <see cref="SampleKernels"/>.</summary>
    public static bool Vectorized<T>(int count, ComputingContext? context = null)
        where T : IFloatingPointIeee754<T>
        => ComputingContextExecution.ResolveKernelMode(context, count, true) != CpuExecutionMode.Normal;

    /// <summary>
    /// The number of elements of an array that the filter needs (computed without overflow) must not exceed the maximum length of an array.
    /// </summary>
    /// <returns>The number of elements as an int</returns>
    public static int Count(long count, string name)
    {
        if (count > Array.MaxLength)
            throw new ArgumentOutOfRangeException(name, "The filter is too large: its state needs more elements than an array can hold.");

        return (int)count;
    }
}
