using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Framework.DataHelper;


/// <summary>
/// Provides extension methods for <see cref="DataTable{T}"/>.
/// </summary>
public static class DataTableExtensions
{
    /// <summary>
    /// Converts a <see cref="DataTable{T}"/> to a <see cref="Matrix{T}"/>.
    /// </summary>
    /// <typeparam name="T">The element type. It must implement <see cref="INumber{T}"/> and <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
    /// <param name="table">The <see cref="DataTable{T}"/> to convert.</param>
    /// <returns>The converted <see cref="Matrix{T}"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="table"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="table"/> has no rows or no columns.</exception>
    public static Matrix<T> ToMatrix<T>(this DataTable<T> table)
        where T : struct, INumber<T>, IFloatingPointIeee754<T>
    {
        if (table == null)
            throw new ArgumentNullException(nameof(table));
        if (table.RowCount == 0 || table.ColumnCount == 0)
            throw new InvalidOperationException("The data table is empty; it cannot be converted to a matrix.");

        int rows = table.RowCount;
        int cols = table.ColumnCount;
        var matrix = new Matrix<T>(rows, cols);
        var tableData = table.GetInternalData(); // T[,]
        var matrixData = matrix.GetInternalData(); // T[]

        // 逐行复制，使用临时一维数组
        var tempRow = new T[cols];
        for (int i = 0; i < rows; i++)
        {
            // 从二维数组的第 i 行复制到临时数组
            for (int j = 0; j < cols; j++)
            {
                tempRow[j] = tableData[i, j];
            }
            // 将临时数组复制到矩阵的对应位置
            Array.Copy(tempRow, 0, matrixData, i * cols, cols);
        }

        return matrix;
    }
}