using System.Numerics;

namespace Vorcyc.Mathematics;

/// <summary>
/// Provides extension members for bitwise queries and power-of-two rounding.
/// </summary>
public static class BitMathExtension
{
    /// <summary>
    /// Power-of-two and parity queries for any binary integer.
    /// Negative values make <see cref="IsPowerOf2"/> throw; zero is not a power of two.
    /// </summary>
    extension<T>(T x) where T : IBinaryInteger<T>
    {
        /// <summary>
        /// Gets whether <paramref name="x"/> is a power of two (1, 2, 4, 8, 16, ...).
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
        public bool IsPowerOf2
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if (T.IsNegative(x))
                    throw new ArgumentOutOfRangeException(nameof(x), "Must be greater than or equal to zero");
                return T.IsPow2(x);
            }
        }

        /// <summary>Gets whether the value is odd.</summary>
        public bool IsOdd
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => (x & T.One) == T.One;
        }

        /// <summary>Gets whether the value is even.</summary>
        public bool IsEven
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => (x & T.One) != T.One;
        }
    }

    /// <summary>
    /// Signed power-of-two rounding. <c>2^30</c> is the largest power of two that fits in a positive <see cref="int"/>,
    /// so a value above it clamps there instead of overflowing.
    /// </summary>
    extension(int x)
    {
        /// <summary>
        /// Gets the next power of two greater than or equal to this value.
        /// Zero returns 1. A value that is already a power of two is returned unchanged.
        /// A value above <c>2^30</c> returns <c>2^30</c>.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
        public int NextPowerOf2
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if (x < 0)
                    throw new ArgumentOutOfRangeException(nameof(x), "Must be greater than or equal to zero");
                if (x == 0)
                    return 1;

                const int highest = 1 << 30;
                if (x > (highest >> 1))
                    return highest;

                int rounded = x - 1;
                rounded |= rounded >> 1;
                rounded |= rounded >> 2;
                rounded |= rounded >> 4;
                rounded |= rounded >> 8;
                rounded |= rounded >> 16;
                return rounded + 1;
            }
        }

        /// <summary>
        /// Gets the greatest power of two less than or equal to this value.
        /// A value of at least <c>2^30</c> returns <c>2^30</c>.
        /// </summary>
        public int PreviousPowerOf2
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if (x >= 1 << 30)
                    return 1 << 30;
                return (x + 1).NextPowerOf2 / 2;
            }
        }
    }

    /// <summary>
    /// Unsigned power-of-two rounding and bit counts. The width comes from the type,
    /// so <see cref="uint"/> clamps above <c>2^30</c> to <c>2^31</c> and <see cref="ulong"/> clamps above <c>2^62</c> to <c>2^63</c>.
    /// </summary>
    extension<T>(T value) where T : IBinaryInteger<T>, IUnsignedNumber<T>
    {
        /// <summary>
        /// Gets the next power of two greater than or equal to this value.
        /// Zero returns 1. A value above the highest power of two for the width is rounded down to that power of two.
        /// </summary>
        public T NextPowerOf2
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if (value == T.Zero)
                    return T.One;

                int width = int.CreateChecked(T.PopCount(T.AllBitsSet));
                T highest = T.One << (width - 1);
                if (value > (highest >> 1))
                    return highest;

                T rounded = value - T.One;
                for (int shift = 1; shift < width; shift <<= 1)
                    rounded |= rounded >> shift;
                return rounded + T.One;
            }
        }

        /// <summary>
        /// Gets the greatest power of two less than or equal to this value.
        /// Zero returns 1.
        /// </summary>
        public T PreviousPowerOf2
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if (value == T.Zero)
                    return T.One;
                int width = int.CreateChecked(T.PopCount(T.AllBitsSet));
                T highest = T.One << (width - 1);
                return highest >> value.CountLeadingZeros();
            }
        }

        /// <summary>Counts the bits that are set.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CountBitsSet() => int.CreateChecked(T.PopCount(value));

        /// <summary>Counts the bits that are clear.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CountBitsCleared() => int.CreateChecked(T.PopCount(~value));

        /// <summary>Counts consecutive zeros from the lowest bit upward. Zero returns the type width.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CountTrailingZeros() => int.CreateChecked(T.TrailingZeroCount(value));

        /// <summary>Counts consecutive zeros from the highest bit downward. Zero returns the type width.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CountLeadingZeros() => int.CreateChecked(T.LeadingZeroCount(value));

        /// <summary>Counts consecutive ones from the lowest bit upward.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CountTrailingOnes() => int.CreateChecked(T.TrailingZeroCount(~value));

        /// <summary>Counts consecutive ones from the highest bit downward.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CountLeadingOnes() => int.CreateChecked(T.LeadingZeroCount(~value));
    }

    /// <summary>
    /// Creates a bit mask for a number with the given number of bits.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong CreateBitMask(this int bitCount)
    {
        if (bitCount == 0)
            return 0;
        return ulong.MaxValue >> (64 - bitCount);
    }

    /// <summary>
    /// Returns the bit position for every bit that is set in the provided value.
    /// Bit positions are defined as 0-63.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<int> GetSetBitPositions(this ulong value)
    {
        for (int x = 0; value != 0; x++, value >>= 1)
        {
            if ((value & 1) == 1)
                yield return x;
        }
    }

    /// <summary>
    /// Returns the bit position for every bit that is set in the provided value.
    /// Bit positions are defined as 0-31.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<int> GetSetBitPositions(this uint value)
    {
        for (int x = 0; value != 0; x++, value >>= 1)
        {
            if ((value & 1) == 1)
                yield return x;
        }
    }

    /// <summary>
    /// Returns the bit position for every bit that is cleared in the provided value.
    /// Bit positions are defined as 0-31.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<int> GetClearedBitPositions(this uint value)
    {
        return GetSetBitPositions(~value);
    }

    /// <summary>
    /// Returns the bit position for every bit that is cleared in the provided value.
    /// Bit positions are defined as 0-63.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<int> GetClearedBitPositions(this ulong value)
    {
        return GetSetBitPositions(~value);
    }
}
