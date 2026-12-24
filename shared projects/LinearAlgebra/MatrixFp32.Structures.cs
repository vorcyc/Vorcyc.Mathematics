namespace Vorcyc.Mathematics.LinearAlgebra;

public partial class MatrixFp32
{
    /// <summary>Forms the Kronecker product by forwarding to <see cref="Matrix{T}"/>.</summary>
    /// <param name="left">Left factor.</param>
    /// <param name="right">Right factor.</param>
    /// <param name="context">Execution policy. Null uses the ambient context.</param>
    /// <returns>Kronecker product.</returns>
    public static MatrixFp32 Kronecker(MatrixFp32 left, MatrixFp32 right, ComputingContext? context = null)
        => FromGeneric(MatrixAdvanced.Kronecker(left.ToGeneric(), right.ToGeneric(), context));

    /// <summary>Builds a Toeplitz matrix by forwarding to <see cref="Matrix{T}"/>.</summary>
    /// <param name="column">First column.</param>
    /// <param name="row">First row. An empty span uses <paramref name="column"/>.</param>
    /// <param name="context">Execution policy. Null uses the ambient context.</param>
    /// <returns>Toeplitz matrix.</returns>
    public static MatrixFp32 Toeplitz(ReadOnlySpan<float> column, ReadOnlySpan<float> row = default, ComputingContext? context = null)
        => FromGeneric(MatrixAdvanced.Toeplitz(column, row, context));

    /// <summary>Builds a Hankel matrix by forwarding to <see cref="Matrix{T}"/>.</summary>
    /// <param name="column">First column.</param>
    /// <param name="row">Last row. An empty span pads with zero.</param>
    /// <param name="context">Execution policy. Null uses the ambient context.</param>
    /// <returns>Hankel matrix.</returns>
    public static MatrixFp32 Hankel(ReadOnlySpan<float> column, ReadOnlySpan<float> row = default, ComputingContext? context = null)
        => FromGeneric(MatrixAdvanced.Hankel(column, row, context));

    /// <summary>Builds a Vandermonde design matrix by forwarding to <see cref="Matrix{T}"/>.</summary>
    /// <param name="values">Sample abscissae.</param>
    /// <param name="degree">Highest power.</param>
    /// <param name="context">Execution policy. Null uses the ambient context.</param>
    /// <returns>Design matrix.</returns>
    public static MatrixFp32 Vandermonde(ReadOnlySpan<float> values, int degree, ComputingContext? context = null)
        => FromGeneric(MatrixAdvanced.Vandermonde(values, degree, context));

    /// <summary>Builds a convolution matrix by forwarding to <see cref="Matrix{T}"/>.</summary>
    /// <param name="kernel">Convolution kernel.</param>
    /// <param name="length">Length of the multiplied vector.</param>
    /// <param name="context">Execution policy. Null uses the ambient context.</param>
    /// <returns>Convolution matrix.</returns>
    public static MatrixFp32 ConvolutionMatrix(ReadOnlySpan<float> kernel, int length, ComputingContext? context = null)
        => FromGeneric(MatrixAdvanced.ConvolutionMatrix(kernel, length, context));

    /// <summary>Returns the numerical rank by forwarding to <see cref="Matrix{T}"/>.</summary>
    /// <param name="tolerance">Singular-value cutoff. Null selects the scale-aware default.</param>
    /// <param name="context">Execution policy for the singular-value decomposition. Null uses the ambient context.</param>
    /// <returns>Numerical rank.</returns>
    public int NumericalRank(float? tolerance = null, ComputingContext? context = null)
        => MatrixAdvanced.NumericalRank(ToGeneric(), tolerance, context);

    /// <summary>Returns a null-space basis by forwarding to <see cref="Matrix{T}"/>.</summary>
    /// <param name="tolerance">Singular-value cutoff. Null selects the scale-aware default.</param>
    /// <param name="context">Execution policy for the singular-value decomposition. Null uses the ambient context.</param>
    /// <returns>Null-space basis.</returns>
    public MatrixFp32 NullSpace(float? tolerance = null, ComputingContext? context = null)
        => FromGeneric(MatrixAdvanced.NullSpace(ToGeneric(), tolerance, context));

    /// <summary>Returns a column-space basis by forwarding to <see cref="Matrix{T}"/>.</summary>
    /// <param name="tolerance">Singular-value cutoff. Null selects the scale-aware default.</param>
    /// <param name="context">Execution policy for the singular-value decomposition. Null uses the ambient context.</param>
    /// <returns>Orthonormal basis of the column space.</returns>
    public MatrixFp32 OrthogonalBasis(float? tolerance = null, ComputingContext? context = null)
        => FromGeneric(MatrixAdvanced.OrthogonalBasis(ToGeneric(), tolerance, context));

    /// <summary>Reduces this matrix to Hessenberg form by forwarding to <see cref="Matrix{T}"/>.</summary>
    /// <param name="context">Execution policy for independent Hessenberg updates. Null uses the ambient context.</param>
    /// <returns>Hessenberg form and the orthogonal factor.</returns>
    public (MatrixFp32 Form, MatrixFp32 Q) Hessenberg(ComputingContext? context = null)
    {
        var (form, q) = MatrixAdvanced.Hessenberg(ToGeneric(), context);
        return (FromGeneric(form), FromGeneric(q));
    }

    /// <summary>Computes a Householder QR factorization by forwarding to <see cref="Matrix{T}"/>.</summary>
    /// <param name="columnPivoting">When true, columns are ordered by decreasing remaining norm.</param>
    /// <param name="context">Execution policy for independent reflector columns and rows. Null uses the ambient context.</param>
    /// <returns>Factors Q and R, and the column permutation.</returns>
    public (MatrixFp32 Q, MatrixFp32 R, int[] Pivot) HouseholderQr(bool columnPivoting = false, ComputingContext? context = null)
    {
        var qr = MatrixAdvanced.HouseholderQr(ToGeneric(), columnPivoting, context);
        return (FromGeneric(qr.Q), FromGeneric(qr.R), qr.Pivot);
    }
}
