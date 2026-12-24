namespace Vorcyc.Mathematics.Numbers;

/// <summary>Primality, prime lists, integer factorization, and permutations.</summary>
public static class NumberTheory
{
    /// <summary>Determines whether an integer is prime.</summary>
    /// <param name="value">Integer to test.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is prime.</returns>
    public static bool IsPrime(long value)
    {
        if (value < 2)
            return false;
        if (value % 2 == 0)
            return value == 2;
        for (long divisor = 3; divisor <= value / divisor; divisor += 2)
        {
            if (value % divisor == 0)
                return false;
        }

        return true;
    }

    /// <summary>Lists the primes less than or equal to a limit.</summary>
    /// <param name="limit">Inclusive upper bound.</param>
    /// <returns>Primes in ascending order.</returns>
    public static int[] Primes(int limit)
    {
        if (limit < 2)
            return [];
        var composite = new bool[limit + 1];
        var primes = new List<int>();
        for (int value = 2; value <= limit; value++)
        {
            if (composite[value])
                continue;
            primes.Add(value);
            if (value > limit / value)
                continue;
            for (int multiple = value * value; multiple <= limit; multiple += value)
                composite[multiple] = true;
        }

        return primes.ToArray();
    }

    /// <summary>Factors an integer into prime factors, repeated by multiplicity.</summary>
    /// <param name="value">Integer to factor. The absolute value is used.</param>
    /// <returns>Prime factors in ascending order.</returns>
    public static long[] Factor(long value)
    {
        value = Math.Abs(value);
        if (value <= 1)
            return [];
        var factors = new List<long>();
        while (value % 2 == 0)
        {
            factors.Add(2);
            value /= 2;
        }

        for (long divisor = 3; divisor <= value / divisor; divisor += 2)
        {
            while (value % divisor == 0)
            {
                factors.Add(divisor);
                value /= divisor;
            }
        }

        if (value > 1)
            factors.Add(value);
        return factors.ToArray();
    }

    /// <summary>Computes the greatest common divisor of two integers.</summary>
    /// <param name="left">First integer.</param>
    /// <param name="right">Second integer.</param>
    /// <returns>Nonnegative greatest common divisor. The divisor of zero and zero is zero.</returns>
    public static long GreatestCommonDivisor(long left, long right)
    {
        left = Math.Abs(left);
        right = Math.Abs(right);
        while (right != 0)
        {
            long remainder = left % right;
            left = right;
            right = remainder;
        }

        return left;
    }

    /// <summary>Computes the least common multiple of two integers.</summary>
    /// <param name="left">First integer.</param>
    /// <param name="right">Second integer.</param>
    /// <returns>Nonnegative least common multiple. The multiple is zero when either argument is zero.</returns>
    public static long LeastCommonMultiple(long left, long right)
    {
        if (left == 0 || right == 0)
            return 0;
        long divisor = GreatestCommonDivisor(left, right);
        return Math.Abs(checked(left / divisor * right));
    }

    /// <summary>Computes the binomial coefficient n choose k.</summary>
    /// <param name="n">Number of items.</param>
    /// <param name="k">Number of selected items.</param>
    /// <returns>Number of combinations. The result is zero when <paramref name="k"/> is outside 0 through <paramref name="n"/>.</returns>
    public static long Combinations(int n, int k)
    {
        if (n < 0)
            throw new ArgumentOutOfRangeException(nameof(n));
        if (k < 0 || k > n)
            return 0;
        k = Math.Min(k, n - k);
        long result = 1;
        for (int i = 1; i <= k; i++)
            result = checked(result * (n - k + i) / i);
        return result;
    }

    /// <summary>Lists every permutation of the integers from 0 to <paramref name="count"/> - 1.</summary>
    /// <param name="count">Number of elements. The value must be between 0 and 8.</param>
    /// <returns>Permutations in lexicographic order.</returns>
    public static int[][] Permutations(int count)
    {
        if (count < 0 || count > 8)
            throw new ArgumentOutOfRangeException(nameof(count));
        var items = new int[count];
        for (int i = 0; i < count; i++)
            items[i] = i;
        var result = new List<int[]>();
        Permute(items, 0, result);
        return result.ToArray();
    }

    static void Permute(int[] items, int start, List<int[]> result)
    {
        if (start == items.Length)
        {
            result.Add((int[])items.Clone());
            return;
        }

        for (int i = start; i < items.Length; i++)
        {
            (items[start], items[i]) = (items[i], items[start]);
            Permute(items, start + 1, result);
            (items[start], items[i]) = (items[i], items[start]);
        }
    }
}
