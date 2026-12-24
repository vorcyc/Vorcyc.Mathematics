using System.Numerics;
using Vorcyc.Mathematics.Calculus;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>
/// Solves a square nonlinear system F(x) = 0 by Newton's method.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class NewtonRaphsonSystem<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly VectorFieldFunction<T> _func;
    private readonly Jacobian<T> _jacobian;
    private readonly int _dimension;
    private readonly T _half;

    private T[]? _x;
    private T[]? _residual;
    private T[]? _trial;
    private T[]? _lsResidual;
    private T[]? _delta;
    private T[,]? _augmented;
    private Matrix<T>? _jacobianMatrix;

    /// <summary>
    /// Creates a Newton solver for a system of <paramref name="dimension"/> equations.
    /// </summary>
    /// <param name="func">The residual map F. It writes <paramref name="dimension"/> components.</param>
    /// <param name="dimension">The number of unknowns and residuals.</param>
    /// <param name="defaultH">The step used by the numerical Jacobian.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="dimension"/> is less than 1.</exception>
    public NewtonRaphsonSystem(VectorFieldFunction<T> func, int dimension, T defaultH)
    {
        _func = func ?? throw new ArgumentNullException(nameof(func));
        if (dimension < 1) throw new ArgumentException("Dimension must be greater than or equal to 1.", nameof(dimension));
        _dimension = dimension;
        _jacobian = new Jacobian<T>(func, dimension, defaultH);
        _half = T.CreateChecked(0.5);
    }

    /// <summary>
    /// Solves F(x) = 0 from <paramref name="initialGuess"/>.
    /// </summary>
    /// <param name="initialGuess">The starting vector. Its length must equal the system dimension.</param>
    /// <param name="maxIterations">The maximum number of Newton iterations.</param>
    /// <param name="tolerance">The tolerance on the squared residual norm. Null uses 1e-10.</param>
    /// <param name="useLineSearch"><see langword="true"/> to shorten a Newton step until the squared residual decreases.</param>
    /// <returns>An approximate root.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="initialGuess"/> has the wrong length.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the iteration does not converge.</exception>
    public T[] Solve(T[] initialGuess, int maxIterations = 50, T? tolerance = null, bool useLineSearch = false)
    {
        if (initialGuess.Length != _dimension)
            throw new ArgumentException("The initial guess dimension does not match the system dimension.", nameof(initialGuess));

        EnsureBuffers();
        initialGuess.AsSpan().CopyTo(_x!);
        T tol = tolerance ?? T.CreateChecked(1e-10);
        T tol2 = tol * tol;

        for (int iter = 0; iter < maxIterations; iter++)
        {
            _func(_x!, _residual!);
            if (CalculusVectorOps.Dot(_residual!, _residual!) < tol2)
                return (T[])_x!.Clone();

            _jacobianMatrix = _jacobian.Calculate(_x!, null, Derivative<T>.Method.Central, _jacobianMatrix);
            LinearEquationSolver.GaussianEliminationSolve(_jacobianMatrix!, _residual!, _delta!, _augmented);

            if (!useLineSearch)
            {
                for (int i = 0; i < _dimension; i++)
                    _x![i] -= _delta![i];
                continue;
            }

            T alpha = T.One;
            T currentNorm2 = CalculusVectorOps.Dot(_residual!, _residual!);
            for (int ls = 0; ls < 20; ls++)
            {
                for (int i = 0; i < _dimension; i++)
                    _trial![i] = _x![i] - alpha * _delta![i];
                _func(_trial!, _lsResidual!);
                T trialNorm2 = CalculusVectorOps.Dot(_lsResidual!, _lsResidual!);
                if (trialNorm2 < currentNorm2)
                {
                    _trial.AsSpan().CopyTo(_x!);
                    break;
                }

                alpha *= _half;
                if (ls == 19)
                {
                    for (int i = 0; i < _dimension; i++)
                        _x![i] -= alpha * _delta![i];
                }
            }
        }

        throw new InvalidOperationException("Multivariate Newton's method did not converge within the specified number of iterations.");
    }

    private void EnsureBuffers()
    {
        _x ??= new T[_dimension];
        _residual ??= new T[_dimension];
        _trial ??= new T[_dimension];
        _lsResidual ??= new T[_dimension];
        _delta ??= new T[_dimension];
        _augmented ??= new T[_dimension, _dimension + 1];
        _jacobianMatrix ??= new Matrix<T>(_dimension, _dimension);
    }
}
