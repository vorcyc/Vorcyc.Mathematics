using System.Numerics;
namespace Vorcyc.Mathematics.Statistics;
public static partial class Basic
{

    #region Sum

    /// <summary>
    /// Calculates the sum of the elements in an <see cref="ArraySegment{System.Single}"/> of floats.
    /// </summary>
    /// <param name="arraySegment">The array segment of floats.</param>
    /// <returns>The sum of the elements in the array segment.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Sum(this ArraySegment<float> arraySegment)
        => Sum(arraySegment.AsSpan(), context: null);
    /// <summary>
    /// Calculates the sum of the elements in an <see cref="ArraySegment{System.Double}"/> of floats.
    /// </summary>
    /// <param name="arraySegment">The array segment of floats.</param>
    /// <returns>The sum of the elements in the array segment.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Sum(this ArraySegment<double> arraySegment)
        => Sum(arraySegment.AsSpan(), context: null);
    /// <summary>
    /// Calculates the sum of the elements in the given span using SIMD for optimization.
    /// </summary>
    /// <param name="values">A span of float values to calculate the sum from.</param>
    /// <returns>The sum of the elements in the span.</returns>
    /// <exception cref="ArgumentException">Thrown when the span is empty.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Sum(this Span<float> values)
        => Sum(values, context: null);
    /// <summary>
    /// Calculates the sum of a specified range of elements in an array of floats.
    /// </summary>
    /// <param name="array">The array of floats.</param>
    /// <param name="start">The starting index of the range to sum.</param>
    /// <param name="length">The number of elements to include in the sum.</param>
    /// <returns>The sum of the specified range of elements in the array.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Sum(this float[] array, int start, int length) => Sum(new Span<float>(array, start, length));
    /// <summary>
    /// Calculates the sum of the elements in an array of floats.
    /// </summary>
    /// <param name="values">The array of float values to calculate the sum from.</param>
    /// <returns>The sum of the elements in the array.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Sum(this float[] values) => Sum(new Span<float>(values));

    /// <summary>
    /// Calculates the sum of the elements in the given span using SIMD for optimization.
    /// </summary>
    /// <param name="values">A span of double values to calculate the sum from.</param>
    /// <returns>The sum of the elements in the span.</returns>
    /// <exception cref="ArgumentException">Thrown when the span is empty.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Sum(this Span<double> values)
        => Sum(values, context: null);
    /// <summary>
    /// Calculates the sum of the elements in an array of doubles.
    /// </summary>
    /// <param name="values">The array of double values to calculate the sum from.</param>
    /// <returns>The sum of the elements in the array.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Sum(this double[] values) => Sum(new Span<double>(values));
    /// <summary>
    /// Calculates the sum of a specified range of elements in an array of doubles.
    /// </summary>
    /// <param name="values">The array of double values.</param>
    /// <param name="start">The starting index of the range to sum.</param>
    /// <param name="length">The number of elements to include in the sum.</param>
    /// <returns>The sum of the specified range of elements in the array.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Sum(this double[] values, int start, int length) => Sum(new Span<double>(values, start, length));
    #endregion

    #region Average
    /// <summary>
    /// Calculates the average of the elements in an array of floats.
    /// </summary>
    /// <param name="array">The array of floats to calculate the average of.</param>
    /// <returns>The average of the elements in the array.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the <paramref name="array"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the <paramref name="array"/> is empty.</exception>    
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Average(this float[] array)
    {
        if (array == null)
            throw new ArgumentNullException(nameof(array), "Array cannot be null.");
        return Average(array.AsSpan(), context: null);
    }

    /// <summary>
    /// Calculates the average of the elements in a subarray of floats.
    /// </summary>
    /// <param name="array">The array of floats to calculate the average of.</param>
    /// <param name="start">The starting index of the subarray.</param>
    /// <param name="length">The length of the subarray.</param>
    /// <returns>The average of the elements in the specified subarray.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the <paramref name="array"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="start"/> or <paramref name="length"/> is out of range.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Average(this float[] array, int start, int length)
    {
        if (array is null)
            throw new ArgumentNullException(nameof(array), "Array cannot be null.");
        if (start < 0 || length < 0 || start + length > array.Length)
            throw new ArgumentOutOfRangeException("Start or length is out of range.");
        return Average(new Span<float>(array, start, length), context: null);
    }

    /// <summary>
    /// Calculates the average of the elements in an array of bytes.
    /// </summary>
    /// <param name="array">The array of bytes to calculate the average of.</param>
    /// <returns>The average of the elements in the array as a double.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the <paramref name="array"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the <paramref name="array"/> is empty.</exception>
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Average(this byte[] array)
    {
        if (array == null)
            throw new ArgumentNullException(nameof(array), "Array cannot be null.");
        if (array.Length == 0)
            throw new ArgumentException("Array cannot be empty.", nameof(array));
        long sum = 0;
        for (int i = 0; i < array.Length; i++)
        {
            sum += array[i];
        }
        return (double)sum / array.Length;
    }

    /// <summary>
    /// Calculates the average of the elements in the given span using SIMD for optimization.
    /// </summary>
    /// <param name="values">A span of float values to calculate the average from.</param>
    /// <returns>The average of the elements in the span.</returns>
    /// <exception cref="ArgumentException">Thrown when the span is empty.</exception>
    [method: MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Average(this Span<float> values)
        => Average(values, context: null);
    /// <summary>
    /// Calculates the average of the elements in the given span using SIMD for optimization.
    /// </summary>
    /// <param name="values">A span of double values to calculate the average from.</param>
    /// <returns>The average of the elements in the span.</returns>
    /// <exception cref="ArgumentException">Thrown when the span is empty.</exception>
    [method: MethodImpl()]
    public static double Average(this Span<double> values)
        => Average(values, context: null);
    /// <summary>
    /// Calculates the sum of the elements in an <see cref="ArraySegment{T}"/> of floats.
    /// </summary>
    /// <param name="arraySegment">The array segment of floats.</param>
    /// <returns>The sum of the elements in the array segment.</returns>
    public static float Average(this ArraySegment<float> arraySegment)
    {
        return Sum(arraySegment) / arraySegment.Count;
    }
    /// <summary>
    /// Calculates the average of multiple <see cref="ArraySegment{T}"/> instances of floats.
    /// </summary>
    /// <param name="arraySegments">The enumerable of array segments of floats.</param>
    /// <returns>The average value of the elements in the array segments.</returns>
    public static float Average(this IEnumerable<ArraySegment<float>> arraySegments)
    {
        int count = 0;
        float avgSum = 0.0f;
        foreach (var segment in arraySegments)
        {
            avgSum += Average(segment);
            count++;
        }
        return avgSum / count;
    }
    #endregion

    #region Variance
    /// <summary>
    /// Calculates the average and variance of the elements in an array of floats.
    /// </summary>
    /// <param name="array">The array of floats to calculate the average and variance of.</param>
    /// <returns>A tuple containing the average and variance of the elements in the array.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the <paramref name="array"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the <paramref name="array"/> is empty.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (float average, float variance) Variance(this float[] array)
    {
        if (array == null)
            throw new ArgumentNullException(nameof(array), "Array cannot be null.");
        return Variance(array.AsSpan(), context: null);
    }

    /// <summary>
    /// Calculates the average and variance of the elements in a subarray of floats.
    /// </summary>
    /// <param name="array">The array of floats to calculate the average and variance of.</param>
    /// <param name="start">The starting index of the subarray.</param>
    /// <param name="length">The length of the subarray.</param>
    /// <returns>A tuple containing the average and variance of the elements in the specified subarray.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the <paramref name="array"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="start"/> or <paramref name="length"/> is out of range.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (float average, float variance) Variance(this float[] array, int start, int length)
    {
        if (array is null)
            throw new ArgumentNullException(nameof(array), "Array cannot be null.");
        if (start < 0 || length < 0 || start + length > array.Length)
            throw new ArgumentOutOfRangeException("Start or length is out of range.");
        return Variance(new Span<float>(array, start, length), context: null);
    }

    /// <summary>
    /// Calculates the average and variance of the elements in the given span using SIMD for optimization.
    /// </summary>
    /// <param name="values">A span of float values to calculate the average and variance from.</param>
    /// <returns>A tuple containing the average and variance of the elements in the span.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the span is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the span is empty.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (float average, float variance) Variance(this Span<float> values)
        => Variance(values, context: null);
    /// <summary>
    /// Calculates the average and variance of the elements in the given span using SIMD for optimization.
    /// </summary>
    /// <param name="values">A span of double values to calculate the average and variance from.</param>
    /// <returns>A tuple containing the average and variance of the elements in the span.</returns>
    /// <exception cref="ArgumentException">Thrown when the span is empty.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (double average, double variance) Variance(this Span<double> values)
        => Variance(values, context: null);
    #endregion

    #region Max min median
    /// <summary>
    /// Finds the maximum, minimum, and median values in an array of floats.
    /// </summary>
    /// <param name="array">The array of floats to analyze.</param>
    /// <returns>A tuple containing the maximum, minimum, and median values in the array.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the <paramref name="array"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the <paramref name="array"/> is empty.</exception>
    public static (float max, float min, float median) GetMaximumMinimumMedian(this float[] array)
    {
        if (array == null)
            throw new ArgumentNullException(nameof(array), "Array cannot be null.");
        if (array.Length == 0)
            throw new ArgumentException("Array cannot be empty.", nameof(array));
        var t = (float[])array.Clone();
        Array.Sort(t);
        return (t[array.Length - 1], t[0], t[array.Length / 2]);
    }
    /// <summary>
    /// Gets Max Min median
    /// </summary>
    /// <param name="array"></param>
    /// <returns></returns>
    public static (float max, float min, float median) Get3M(this float[] array)
    {
        var temp = (float[])array.Clone();
        Array.Sort(temp);
        return (temp[array.Length - 1], temp[0], temp[array.Length / 2]);
    }
    #endregion


}
