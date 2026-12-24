using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>Stops a scalar ODE integration when the callback returns <see langword="true"/>.</summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
/// <param name="x">The independent variable.</param>
/// <param name="y">The dependent variable.</param>
/// <returns><see langword="true"/> to stop the integration; otherwise <see langword="false"/>.</returns>
public delegate bool OdeEvent<T>(T x, T y) where T : struct, IFloatingPointIeee754<T>;

/// <summary>Stops an ODE system integration when the callback returns <see langword="true"/>.</summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
/// <param name="x">The independent variable.</param>
/// <param name="y">The state vector.</param>
/// <returns><see langword="true"/> to stop the integration; otherwise <see langword="false"/>.</returns>
public delegate bool OdeSystemEvent<T>(T x, ReadOnlySpan<T> y) where T : struct, IFloatingPointIeee754<T>;

/// <summary>Samples of a scalar ODE solution.</summary>
/// <typeparam name="T">The floating-point type of the samples. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class OdeTrajectory<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>The independent-variable samples, in integration order.</summary>
    public T[] X { get; }

    /// <summary>The dependent-variable samples, aligned with <see cref="X"/>.</summary>
    public T[] Y { get; }

    /// <summary>
    /// Creates a trajectory from parallel sample arrays.
    /// </summary>
    /// <param name="x">The independent-variable samples.</param>
    /// <param name="y">The dependent-variable samples. The length must equal the length of <paramref name="x"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="x"/> or <paramref name="y"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the array lengths differ.</exception>
    public OdeTrajectory(T[] x, T[] y)
    {
        X = x ?? throw new ArgumentNullException(nameof(x));
        Y = y ?? throw new ArgumentNullException(nameof(y));
        if (X.Length != Y.Length)
            throw new ArgumentException("Trajectory x/y lengths must match.");
    }

    /// <summary>The number of recorded samples.</summary>
    public int Count => X.Length;
}

/// <summary>Samples of an ODE system. <see cref="States"/> is indexed as [component][step].</summary>
/// <typeparam name="T">The floating-point type of the samples. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class OdeSystemTrajectory<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>The independent-variable samples, in integration order.</summary>
    public T[] X { get; }

    /// <summary>The state samples, indexed as [component][step].</summary>
    public T[][] States { get; }

    /// <summary>
    /// Creates a system trajectory from sample times and component histories.
    /// </summary>
    /// <param name="x">The independent-variable samples.</param>
    /// <param name="states">One array per component. The first component must have the same length as <paramref name="x"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="x"/> or <paramref name="states"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="states"/> has no components or the first component length differs from <paramref name="x"/>.</exception>
    public OdeSystemTrajectory(T[] x, T[][] states)
    {
        X = x ?? throw new ArgumentNullException(nameof(x));
        States = states ?? throw new ArgumentNullException(nameof(states));
        if (States.Length == 0) throw new ArgumentException("State dimension must be greater than 0.", nameof(states));
        if (States[0].Length != X.Length)
            throw new ArgumentException("Trajectory lengths must match.");
    }

    /// <summary>The number of state components.</summary>
    public int Dimension => States.Length;

    /// <summary>The number of recorded samples.</summary>
    public int Count => X.Length;
}
