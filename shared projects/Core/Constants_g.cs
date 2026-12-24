#if NET7_0_OR_GREATER

namespace Vorcyc.Mathematics;

using System.Numerics;

/// <summary>
/// Generic counterparts of <see cref="ConstantsFp32"/>.
/// </summary>
/// <typeparam name="TNumber">The numeric type that implements <see cref="IFloatingPointIeee754{TNumber}"/>.</typeparam>
public static class Constants<TNumber>
    where TNumber : struct, IFloatingPointIeee754<TNumber>
{
    /// <summary>The mathematical constant e. Counterpart of <see cref="ConstantsFp32.E"/>.</summary>
    public static readonly TNumber E = TNumber.E;

    /// <summary>The base-2 logarithm of e. Counterpart of <see cref="ConstantsFp32.Log2E"/>.</summary>
    public static readonly TNumber Log2E = TNumber.Log2(TNumber.E);

    /// <summary>The base-10 logarithm of e. Counterpart of <see cref="ConstantsFp32.Log10E"/>.</summary>
    public static readonly TNumber Log10E = TNumber.Log10(TNumber.E);

    /// <summary>The constant value 2.</summary>
    public static readonly TNumber Two = TNumber.CreateTruncating(2);

    /// <summary>The natural logarithm of 2. Counterpart of <see cref="ConstantsFp32.Ln2"/>.</summary>
    public static readonly TNumber Ln2 = TNumber.Log(Two);

    /// <summary>The natural logarithm of 10. Counterpart of <see cref="ConstantsFp32.Ln10"/>.</summary>
    public static readonly TNumber Ln10 = TNumber.Log(TNumber.CreateTruncating(10));

    /// <summary>The mathematical constant π. Counterpart of <see cref="ConstantsFp32.Pi"/>.</summary>
    public static readonly TNumber Pi = TNumber.Pi;

    /// <summary>π / 2. Counterpart of <see cref="ConstantsFp32.Pi_2"/>.</summary>
    public static readonly TNumber Pi_2 = Pi / Two;

    /// <summary>π / 4. Counterpart of <see cref="ConstantsFp32.Pi_4"/>.</summary>
    public static readonly TNumber Pi_4 = Pi_2 / Two;

    /// <summary>1 / π. Counterpart of <see cref="ConstantsFp32.One_Pi"/>.</summary>
    public static readonly TNumber One_Pi = TNumber.One / Pi;

    /// <summary>2 / π. Counterpart of <see cref="ConstantsFp32.Two_Over_Pi"/>.</summary>
    public static readonly TNumber Two_Over_Pi = Two / Pi;

    /// <summary>2 / sqrt(π). Counterpart of <see cref="ConstantsFp32.Two_Sqrt_Pi"/>.</summary>
    public static readonly TNumber Two_Sqrt_Pi = Two / TNumber.Sqrt(Pi);

    /// <summary>sqrt(2). Counterpart of <see cref="ConstantsFp32.Sqrt2"/>.</summary>
    public static readonly TNumber Sqrt2 = TNumber.Sqrt(Two);

    /// <summary>1 / sqrt(2). Counterpart of <see cref="ConstantsFp32.Sqrt1_2"/>.</summary>
    public static readonly TNumber Sqrt1_2 = TNumber.One / Sqrt2;

    /// <summary>2π. Counterpart of <see cref="ConstantsFp32.Two_Pi"/>.</summary>
    public static readonly TNumber Two_Pi = Two * Pi;

    /// <summary>Absolute tolerance, 1e-9. Counterpart of <see cref="ConstantsFp32.Tolerance"/>.</summary>
    public static readonly TNumber Tolerance = TNumber.CreateTruncating(1e-9);

    /// <summary>Radians per degree, π / 180. Counterpart of <see cref="ConstantsFp32.RadiansPerDegree"/>.</summary>
    public static readonly TNumber RadiansPerDegree = Pi / TNumber.CreateTruncating(180);

    /// <summary>Degrees per radian, 180 / π. Counterpart of <see cref="ConstantsFp32.DegreesPerRadian"/>.</summary>
    public static readonly TNumber DegreesPerRadian = TNumber.CreateTruncating(180) / Pi;

    /// <summary>Comparison epsilon, 0.001. Counterpart of <see cref="ConstantsFp32.Epsilon"/>.</summary>
    public static readonly TNumber Epsilon = TNumber.CreateTruncating(0.001);
}

#endif
