using System.Numerics;
namespace Vorcyc.Mathematics.MachineLearning.CurveFitting;

/// <summary>
/// One observation made of one or more columns.
/// </summary>
/// <typeparam name="T">IEEE 754 floating-point type stored in the row.</typeparam>
public readonly struct CurveFitRow<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly T[] _columns;
    /// <summary>
    /// Creates a row from the supplied column values.
    /// </summary>
    /// <param name="columns">Column values. The row keeps this array.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="columns"/> is empty.</exception>
    public CurveFitRow(params T[] columns)
    {
        _columns = columns ?? throw new ArgumentNullException(nameof(columns));
        if (columns.Length == 0)
            throw new ArgumentException("Row must contain at least one column.");
    }
    /// <summary>
    /// Gets the value of the column at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">Zero-based column index.</param>
    /// <exception cref="IndexOutOfRangeException"><paramref name="index"/> is outside the row.</exception>
    public T this[int index] => _columns[index];
    /// <summary>
    /// Gets the number of columns.
    /// </summary>
    public int ColumnCount => _columns.Length;
    /// <summary>
    /// Copies the column values into a new array.
    /// </summary>
    /// <returns>A copy of the column values.</returns>
    public T[] ToArray() => _columns.ToArray();
}
