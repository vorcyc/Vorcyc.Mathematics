namespace Vorcyc.Mathematics;
using System.Numerics;
using System.Runtime.CompilerServices;
using static MathF;
public static partial class VMath
{
    /// <summary>
    /// Converts an angle from radians to degrees.
    /// </summary>
    /// <param name="a">An angle, measured in radians.</param>
    /// <returns>The angle in degrees.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double RadiansToDegrees(double a)
    {
        return 180.0 * a / Math.PI;
    }
    /// <summary>
    /// Converts an angle from radians to degrees.
    /// </summary>
    /// <param name="radians">An angle, measured in radians.</param>
    /// <returns>The angle in degrees.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float RadiansToDegrees(float radians)
    {
        return (radians * 57.29578f);
    }
    /// <summary>
    /// Converts an angle from radians to degrees.
    /// </summary>
    /// <typeparam name="T">IEEE-754 floating-point type.</typeparam>
    /// <param name="radians">An angle, measured in radians.</param>
    /// <returns>The angle in degrees, using <c>180 / π</c>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T RadiansToDegrees<T>(T radians)
        where T : IFloatingPointIeee754<T>
        => T.CreateTruncating(180) * radians / T.Pi;
    /// <summary>
    /// Converts an angle from degrees to radians.
    /// </summary>
    /// <param name="a">An angle, measured in degrees.</param>
    /// <returns>The angle in radians.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double DegreesToRadians(double a)
    {
        return a * Math.PI / 180.0;
    }
    /// <summary>
    /// Converts an angle from degrees to radians.
    /// </summary>
    /// <param name="degrees">An angle, measured in degrees.</param>
    /// <returns>The angle in radians.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float DegreesToRadians(float degrees)
    {
        return (degrees * 0.01745329f);
    }
    /// <summary>
    /// Converts an angle from degrees to radians.
    /// </summary>
    /// <typeparam name="T">IEEE-754 floating-point type.</typeparam>
    /// <param name="degrees">An angle, measured in degrees.</param>
    /// <returns>The angle in radians, using <c>π / 180</c>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T DegreesToRadians<T>(T degrees)
        where T : IFloatingPointIeee754<T>
        => degrees * T.Pi / T.CreateTruncating(180);
    /// <summary>
    /// Gets the difference between two angles, measured in radians.
    /// </summary>
    /// <param name="radianAngle1">The first angle, measured in radians.</param>
    /// <param name="radianAngle2">The second angle, measured in radians.</param>
    /// <returns>The difference between the two angles, measured in radians.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float GetAngleDifference(float radianAngle1, float radianAngle2)
    {
        radianAngle1 = RadianMin(radianAngle1);
        radianAngle2 = RadianMin(radianAngle2);
        float num = radianAngle1 - radianAngle2;
        if (Abs(num) > 3.1415926535897931f)
        {
            num -= (float)((2 * Math.Sign(num)) * 3.1415926535897931f);
        }
        return num;
    }
    /// <summary>
    /// Gets the difference between two angles, measured in radians.
    /// </summary>
    /// <param name="radianAngle1">The first angle, measured in radians.</param>
    /// <param name="radianAngle2">The second angle, measured in radians.</param>
    /// <returns>The difference between the two angles, measured in radians.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double GetAngleDifference(double radianAngle1, double radianAngle2)
    {
        radianAngle1 = RadianMin(radianAngle1);
        radianAngle2 = RadianMin(radianAngle2);
        double num = radianAngle1 - radianAngle2;
        if (Math.Abs(num) > Math.PI)
        {
            num -= (2 * Math.Sign(num)) * Math.PI;
        }
        return num;
    }
    /// <summary>
    /// Gets the difference between two angles, measured in radians.
    /// </summary>
    /// <typeparam name="T">IEEE-754 floating-point type.</typeparam>
    /// <param name="radianAngle1">The first angle, measured in radians.</param>
    /// <param name="radianAngle2">The second angle, measured in radians.</param>
    /// <returns>The difference between the two angles, measured in radians.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T GetAngleDifference<T>(T radianAngle1, T radianAngle2)
        where T : IFloatingPointIeee754<T>
    {
        radianAngle1 = RadianMin(radianAngle1);
        radianAngle2 = RadianMin(radianAngle2);
        T num = radianAngle1 - radianAngle2;
        if (T.Abs(num) > T.Pi)
        {
            T signedTurn = T.IsNegative(num) ? -T.CreateTruncating(2) : T.CreateTruncating(2);
            num -= signedTurn * T.Pi;
        }
        return num;
    }
    /// <summary>
    /// Reduces an angle to its equivalent between -π and π.
    /// </summary>
    /// <param name="radianAngle">An angle, measured in radians.</param>
    /// <returns>The equivalent angle between -π and π.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float RadianMin(float radianAngle)
    {
        if (Math.Abs(radianAngle) > 6.283185f)
        {
            while (Math.Abs(radianAngle) > 3.141593f)
            {
                radianAngle -= Math.Sign(radianAngle) * 6.283185f;
            }
            return radianAngle;
        }
        if (Math.Abs(radianAngle) > 3.141593f)
        {
            radianAngle -= Math.Sign(radianAngle) * 6.283185f;
            if (Math.Abs(radianAngle) > 3.141593f)
            {
                radianAngle -= Math.Sign(radianAngle) * 6.283185f;
            }
        }
        return radianAngle;
    }    
    /// <summary>
    /// Reduces an angle to its equivalent between -π and π.
    /// </summary>
    /// <param name="radianAngle">An angle, measured in radians.</param>
    /// <returns>The equivalent angle between -π and π.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double RadianMin(double radianAngle)
    {
        if (Math.Abs(radianAngle) > 6.283185)
        {
            while (Math.Abs(radianAngle) > 3.141593)
            {
                radianAngle -= Math.Sign(radianAngle) * 6.283185;
            }
            return radianAngle;
        }
        if (Math.Abs(radianAngle) > 3.141593f)
        {
            radianAngle -= Math.Sign(radianAngle) * 6.283185;
            if (Math.Abs(radianAngle) > 3.141593)
            {
                radianAngle -= Math.Sign(radianAngle) * 6.283185;
            }
        }
        return radianAngle;
    }
    /// <summary>
    /// Reduces an angle to its equivalent between -π and π.
    /// </summary>
    /// <typeparam name="T">IEEE-754 floating-point type.</typeparam>
    /// <param name="radianAngle">An angle, measured in radians.</param>
    /// <returns>The equivalent angle between -π and π.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T RadianMin<T>(T radianAngle)
        where T : IFloatingPointIeee754<T>
    {
        T pi = T.Pi;
        T twoPi = pi + pi;
        if (T.Abs(radianAngle) > twoPi)
        {
            while (T.Abs(radianAngle) > pi)
                radianAngle -= Signed(twoPi, radianAngle);
            return radianAngle;
        }
        if (T.Abs(radianAngle) > pi)
        {
            radianAngle -= Signed(twoPi, radianAngle);
            if (T.Abs(radianAngle) > pi)
                radianAngle -= Signed(twoPi, radianAngle);
        }
        return radianAngle;

        static T Signed(T magnitude, T signSource)
            => T.IsNegative(signSource) ? -magnitude : magnitude;
    }

    /// <summary>
    /// Gets the angle formed by the vector [x,y].
    /// </summary>
    /// <param name="x">The x-coordinate of the vector.</param>
    /// <param name="y">The y-coordinate of the vector.</param>
    /// <returns>The angle formed by the vector, measured in radians.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Angle(float x, float y)
        => Angle<float>(x, y);
    /// <summary>
    /// Gets the angle formed by the vector [x,y].
    /// </summary>
    /// <param name="x">The x-coordinate of the vector.</param>
    /// <param name="y">The y-coordinate of the vector.</param>
    /// <returns>The angle formed by the vector, measured in radians.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Angle(double x, double y)
        => Angle<double>(x, y);
    /// <summary>
    /// Gets the angle formed by the vector [<paramref name="x"/>, <paramref name="y"/>].
    /// </summary>
    /// <typeparam name="T">IEEE-754 floating-point type.</typeparam>
    /// <param name="x">The x-coordinate of the vector.</param>
    /// <param name="y">The y-coordinate of the vector.</param>
    /// <returns>The angle formed by the vector, measured in radians.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Angle<T>(T x, T y)
        where T : IFloatingPointIeee754<T>
    {
        if (y >= T.Zero)
        {
            if (x >= T.Zero)
                return T.Atan2(y, x);
            return T.Pi - T.Atan(-y / x);
        }
        if (x >= T.Zero)
            return T.CreateTruncating(2) * T.Pi - T.Atan2(-y, x);
        return T.Pi + T.Atan(y / x);
    }
    /// <summary>
    /// Returns the hyperbolic arc cosine of the specified value.
    /// </summary>
    /// <param name="x">A value.</param>
    /// <returns>The hyperbolic arc cosine of the specified value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Acosh(double x)
        => Acosh<double>(x);
    /// <summary>
    /// Returns the hyperbolic arc cosine of the specified value.
    /// </summary>
    /// <param name="x">A value.</param>
    /// <returns>The hyperbolic arc cosine of the specified value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Acosh(float x)
        => Acosh<float>(x);
    /// <summary>
    /// Returns the hyperbolic arc cosine of the specified value.
    /// </summary>
    /// <typeparam name="T">IEEE-754 floating-point type.</typeparam>
    /// <param name="x">A value greater than or equal to 1.</param>
    /// <returns>The hyperbolic arc cosine of <paramref name="x"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="x"/> is less than 1.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Acosh<T>(T x)
        where T : IFloatingPointIeee754<T>
    {
        if (x < T.One)
            throw new ArgumentOutOfRangeException(nameof(x));
        return T.Log(x + T.Sqrt(x * x - T.One));
    }

    /// <summary>
    /// Returns the hyperbolic arc tangent of the specified value.
    /// </summary>
    /// <param name="d">A value.</param>
    /// <returns>The hyperbolic arc tangent of the specified value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Atanh(double d)
        => Atanh<double>(d);
    /// <summary>
    /// Returns the hyperbolic arc tangent of the specified value.
    /// </summary>
    /// <param name="d">A value.</param>
    /// <returns>The hyperbolic arc tangent of the specified value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Atanh(float d)
        => Atanh<float>(d);
    /// <summary>
    /// Returns the hyperbolic arc tangent of the specified value.
    /// </summary>
    /// <typeparam name="T">IEEE-754 floating-point type.</typeparam>
    /// <param name="d">A value in the closed interval from -1 through 1.</param>
    /// <returns>The hyperbolic arc tangent of <paramref name="d"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="d"/> is outside [-1, 1].</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Atanh<T>(T d)
        where T : IFloatingPointIeee754<T>
    {
        if (d > T.One || d < -T.One)
            throw new ArgumentOutOfRangeException(nameof(d));
        return (T.One / T.CreateTruncating(2)) * T.Log((T.One + d) / (T.One - d));
    }
    #region Sinc
    /// <summary>
    /// Returns Sinc of <paramref name="x"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Sinc(double x)
    {
        return Math.Abs(x) > 1e-20 ? Math.Sin(Math.PI * x) / (Math.PI * x) : 1.0;
    }
    /// <summary>
    /// Returns Sinc of <paramref name="x"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Sinc(float x)
    {
        return MathF.Abs(x) > 1e-20 ? MathF.Sin(ConstantsFp32.Pi * x) / (ConstantsFp32.Pi * x) : 1.0f;
    }
    /// <summary>
    /// Returns Sinc of <paramref name="x"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Sinc<T>(T x)
        where T : IFloatingPointIeee754<T>
    {
        return T.Abs(x) > T.CreateTruncating(1e-20) ? T.Sin(T.Pi * x) / (T.Pi * x) : T.One;
    }
    #endregion
    #region Asinh
    ///// <summary>
    ///// Computes Inverse Sinh of <paramref name="x"/>.
    ///// </summary>
    //[MethodImpl(MethodImplOptions.AggressiveInlining)]
    //public static double Asinh(double x)
    //{
    //    return Math.Log(x + Math.Sqrt(x * x + 1));
    //}
    ///// <summary>
    ///// Computes Inverse Sinh of <paramref name="x"/>.
    ///// </summary>
    //[MethodImpl(MethodImplOptions.AggressiveInlining)]
    //public static float Asinh(float x)
    //{
    //    return MathF.Log(x + MathF.Sqrt(x * x + 1));
    //}
    /// <summary>
    /// Returns the hyperbolic arc sine of the specified value.
    /// </summary>
    /// <param name="d">A value.</param>
    /// <returns>The hyperbolic arc sine of the specified value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Asinh(double d)
    {
        double x;
        int sign;
        if (d == 0.0)
            return d;
        if (d < 0.0)
        {
            sign = -1;
            x = -d;
        }
        else
        {
            sign = 1;
            x = d;
        }
        return sign * System.Math.Log(x + System.Math.Sqrt(x * x + 1));
    }
    /// <summary>
    /// Returns the hyperbolic arc sine of the specified value.
    /// </summary>
    /// <param name="d">A value.</param>
    /// <returns>The hyperbolic arc sine of the specified value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Asinh(float d)
    {
        float x;
        int sign;
        if (d == 0.0f)
            return d;
        if (d < 0.0f)
        {
            sign = -1;
            x = -d;
        }
        else
        {
            sign = 1;
            x = d;
        }
        return sign * Log(x + MathF.Sqrt(x * x + 1));
    }
    /// <summary>
    /// Computes Inverse Sinh of <paramref name="x"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Asinh<T>(T x)
        where T : struct, IFloatingPointIeee754<T>
    {
        return T.Log(x + T.Sqrt(x * x + T.One));
    }
    #endregion
}
