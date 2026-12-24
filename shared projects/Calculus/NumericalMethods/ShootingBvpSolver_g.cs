using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>
/// Solves a second-order boundary-value problem by shooting on the equivalent first-order system.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class ShootingBvpSolver<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly RungeKuttaSystem<T> _rk;
    private readonly T _slopeStep;
    private readonly T _invSlopeStep;
    private readonly T _minJacobian;

    private T[]? _initial;
    private T[]? _state;
    private T[]? _perturbed;

    /// <summary>
    /// Creates a shooting solver for a first-order system of two components.
    /// </summary>
    /// <param name="firstOrderSystem">The system dy/dx = f(x, y). Component 0 is the function value and component 1 is its derivative.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="firstOrderSystem"/> is null.</exception>
    public ShootingBvpSolver(OdeSystemFunction<T> firstOrderSystem)
    {
        _rk = new RungeKuttaSystem<T>(firstOrderSystem);
        _slopeStep = T.CreateChecked(1e-5);
        _invSlopeStep = T.One / _slopeStep;
        _minJacobian = T.CreateChecked(1e-15);
    }

    /// <summary>
    /// Solves y(<paramref name="x0"/>) = <paramref name="yLeft"/> and y(<paramref name="xEnd"/>) = <paramref name="yRight"/> for the unknown initial slope.
    /// </summary>
    /// <param name="x0">The left endpoint.</param>
    /// <param name="xEnd">The right endpoint.</param>
    /// <param name="yLeft">The required value at <paramref name="x0"/>.</param>
    /// <param name="yRight">The required value at <paramref name="xEnd"/>.</param>
    /// <param name="initialSlopeGuess">The starting guess for y'(<paramref name="x0"/>).</param>
    /// <param name="steps">The number of RK4 steps in each shot.</param>
    /// <param name="maxNewton">The maximum number of Newton updates of the initial slope.</param>
    /// <param name="tolerance">The absolute tolerance on the right-end residual. Null uses 1e-8.</param>
    /// <returns>The final state of the accepted shot. Component 0 is y and component 1 is y' at <paramref name="xEnd"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the slope Jacobian is near singular or the Newton iteration does not converge.</exception>
    public T[] Solve(
        T x0, T xEnd,
        T yLeft, T yRight,
        T initialSlopeGuess,
        int steps = 200,
        int maxNewton = 30,
        T? tolerance = null)
    {
        EnsureBuffers();
        T tol = tolerance ?? T.CreateChecked(1e-8);
        T slope = initialSlopeGuess;

        for (int iter = 0; iter < maxNewton; iter++)
        {
            _initial![0] = yLeft;
            _initial[1] = slope;
            _initial.AsSpan().CopyTo(_state!);
            _rk.SolveInPlace(x0, _state!, xEnd, steps);

            T yEndValue = _state![0];
            T residual = yEndValue - yRight;
            if (T.Abs(residual) < tol)
                return (T[])_state.Clone();

            _initial[1] = slope + _slopeStep;
            _initial.AsSpan().CopyTo(_perturbed!);
            _rk.SolveInPlace(x0, _perturbed!, xEnd, steps);

            T derivative = (_perturbed![0] - yEndValue) * _invSlopeStep;
            if (T.Abs(derivative) < _minJacobian)
                throw new InvalidOperationException("The shooting method Jacobian is near singular.");

            slope -= residual / derivative;
        }

        throw new InvalidOperationException("The shooting method did not converge.");
    }

    private void EnsureBuffers()
    {
        if (_initial is not null)
            return;

        _initial = new T[2];
        _state = new T[2];
        _perturbed = new T[2];
    }
}
