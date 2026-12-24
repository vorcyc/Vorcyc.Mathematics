using System.Runtime.InteropServices;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>
/// A 16-bit bfloat16 value. Arithmetic in this package promotes it to <see cref="float"/> and rounds back.
/// </summary>
/// <remarks>
/// <see cref="FromSingle"/> rounds to nearest, ties to even. Using this type as a kernel element requires compute capability 8.0.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct BFloat16 : IEquatable<BFloat16>
{
    readonly ushort _bits;

    BFloat16(ushort bits) => _bits = bits;

    /// <summary>Rounds <paramref name="value"/> to the nearest bfloat16 value, ties to even.</summary>
    public static BFloat16 FromSingle(float value)
    {
        uint bits = BitConverter.SingleToUInt32Bits(value);
        if ((bits & 0x7fff_ffffu) > 0x7f80_0000u)
            return new BFloat16((ushort)((bits >> 16) | 0x0040));

        uint lsb = (bits >> 16) & 1u;
        uint rounded = bits + 0x7fffu + lsb;
        return new BFloat16((ushort)(rounded >> 16));
    }

    /// <summary>Widens this value to <see cref="float"/> without rounding.</summary>
    public float ToSingle() => BitConverter.UInt32BitsToSingle((uint)_bits << 16);

    /// <inheritdoc />
    public bool Equals(BFloat16 other) => _bits == other._bits;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is BFloat16 other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _bits;

    /// <summary>Compares the stored bits.</summary>
    public static bool operator ==(BFloat16 left, BFloat16 right) => left.Equals(right);

    /// <summary>Compares the stored bits.</summary>
    public static bool operator !=(BFloat16 left, BFloat16 right) => !left.Equals(right);
}
