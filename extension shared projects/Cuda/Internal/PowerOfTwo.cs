using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.Extensions.Cuda.Internal;

/// <summary>Power-of-two checks for device transforms.</summary>
/// <remarks>
/// <see cref="Next"/> throws when the value is above 2^30 before it reads <c>int.NextPowerOf2</c>.
/// <see cref="Require"/> rejects a length below 1 before <c>IsPowerOf2</c>, so a negative does not hit that property's own exception.
/// </remarks>
internal static class PowerOfTwo
{
    public static int Next(int value)
    {
        if (value > 1 << 30)
            throw new ArgumentOutOfRangeException(nameof(value), "Length is too large.");
        return value.NextPowerOf2;
    }

    public static void Require(int n, string name)
    {
        if (n < 1 || !n.IsPowerOf2)
            throw new ArgumentOutOfRangeException(name, "Length must be a power of two.");
    }
}
