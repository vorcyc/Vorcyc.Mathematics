using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus.Series;

/// <summary>
/// Reusable linear-algebra buffers for constructing a <see cref="PadeApproximant{T}"/>.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class PadeWorkspace<T> where T : struct, IFloatingPointIeee754<T>
{
    private Matrix<T>? _matrix;
    private T[]? _rhs;
    private T[]? _solution;
    private T[,]? _augmented;
    private T[]? _taylor;
    private int _capacity;

    internal void EnsureTaylor(int taylorLength)
    {
        if (_taylor is null || _taylor.Length < taylorLength)
            _taylor = new T[taylorLength];
    }

    internal void EnsureSolve(int n)
    {
        if (n <= 0)
            return;

        if (_matrix is not null && _capacity >= n)
            return;

        _capacity = n;
        _matrix = new Matrix<T>(n, n);
        _rhs = new T[n];
        _solution = new T[n];
        _augmented = new T[n, n + 1];
    }

    internal Matrix<T> Matrix(int n) => _matrix!;
    internal Span<T> Rhs(int n) => _rhs!.AsSpan(0, n);
    internal Span<T> Solution(int n) => _solution!.AsSpan(0, n);
    internal T[,] Augmented(int n) => _augmented!;
    internal Span<T> Taylor(int length) => _taylor!.AsSpan(0, length);
}

/// <summary>
/// A rational [m/n] Padé approximant built from Taylor coefficients, with the denominator constant term fixed at 1.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class PadeApproximant<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly T[] _pCoeffs;
    private readonly T[] _qCoeffs;

    /// <summary>
    /// Builds the [m/n] approximant from Taylor coefficients c0 through c(m + n).
    /// </summary>
    /// <param name="taylorCoefficients">The Taylor coefficients, starting at degree 0. At least m + n + 1 entries are required.</param>
    /// <param name="m">The numerator degree. It must be non-negative.</param>
    /// <param name="n">The denominator degree. It must be non-negative.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="m"/> or <paramref name="n"/> is negative, or when fewer than m + n + 1 coefficients are supplied.</exception>
    public PadeApproximant(ReadOnlySpan<T> taylorCoefficients, int m, int n) :
        this(taylorCoefficients, m, n, null)
    {
    }

    /// <summary>
    /// Builds the [m/n] approximant from Taylor coefficients c0 through c(m + n).
    /// </summary>
    /// <param name="taylorCoefficients">The Taylor coefficients, starting at degree 0. At least m + n + 1 entries are required.</param>
    /// <param name="m">The numerator degree. It must be non-negative.</param>
    /// <param name="n">The denominator degree. It must be non-negative.</param>
    /// <param name="workspace">Buffers reused for the Taylor copy and the denominator solve. Null allocates new buffers.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="m"/> or <paramref name="n"/> is negative, or when fewer than m + n + 1 coefficients are supplied.</exception>
    public PadeApproximant(ReadOnlySpan<T> taylorCoefficients, int m, int n, PadeWorkspace<T>? workspace)
    {
        if (m < 0 || n < 0) throw new ArgumentException("m and n must be non-negative.");
        if (taylorCoefficients.Length < m + n + 1)
            throw new ArgumentException("Insufficient number of Taylor coefficients.");

        _pCoeffs = new T[m + 1];
        _qCoeffs = new T[n + 1];
        _qCoeffs[0] = T.One;

        int taylorLen = m + n + 1;
        T[]? rentedTaylor = null;
        Span<T> c = workspace is not null
            ? PrepareTaylor(workspace, taylorLen, taylorCoefficients)
            : (rentedTaylor = new T[taylorLen]);

        if (rentedTaylor is not null)
            taylorCoefficients[..taylorLen].CopyTo(c);

        if (n == 0)
        {
            for (int i = 0; i <= m; i++)
                _pCoeffs[i] = c[i];
            return;
        }

        workspace?.EnsureSolve(n);
        Matrix<T> matrix = workspace is not null ? workspace.Matrix(n) : new Matrix<T>(n, n);
        Span<T> rhs = workspace is not null ? workspace.Rhs(n) : new T[n];
        Span<T> qTail = workspace is not null ? workspace.Solution(n) : new T[n];

        for (int i = 0; i < n; i++)
        {
            rhs[i] = -c[m + 1 + i];
            for (int j = 0; j < n; j++)
            {
                int cIndex = m + i - j;
                matrix[i, j] = cIndex >= 0 ? c[cIndex] : T.Zero;
            }
        }

        if (workspace is not null)
            LinearEquationSolver.GaussianEliminationSolve(matrix, rhs, qTail, workspace.Augmented(n));
        else
            LinearEquationSolver.GaussianEliminationSolve(matrix, rhs, qTail);

        for (int j = 0; j < n; j++)
            _qCoeffs[j + 1] = qTail[j];

        for (int i = 0; i <= m; i++)
        {
            T sum = T.Zero;
            for (int j = 0; j <= i && j <= n; j++)
                sum += _qCoeffs[j] * c[i - j];
            _pCoeffs[i] = sum;
        }
    }

    private static Span<T> PrepareTaylor(PadeWorkspace<T> workspace, int taylorLen, ReadOnlySpan<T> taylorCoefficients)
    {
        workspace.EnsureTaylor(taylorLen);
        Span<T> c = workspace.Taylor(taylorLen);
        taylorCoefficients[..taylorLen].CopyTo(c);
        return c;
    }

    /// <summary>
    /// Evaluates the rational approximant P(x) / Q(x).
    /// </summary>
    /// <param name="x">The evaluation point.</param>
    /// <returns>The value of the approximant at <paramref name="x"/>.</returns>
    public T Evaluate(T x) => Horner(_pCoeffs, x) / Horner(_qCoeffs, x);

    private static T Horner(ReadOnlySpan<T> coeffs, T x)
    {
        T sum = coeffs[^1];
        for (int i = coeffs.Length - 2; i >= 0; i--)
            sum = sum * x + coeffs[i];
        return sum;
    }
}
