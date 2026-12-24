using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.Optimization;

/// <summary>Result of a constrained or global optimizer.</summary>
/// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
public sealed class OptimizationResult<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Best point found. The length is the number of decision variables.</summary>
    public required T[] Point { get; init; }

    /// <summary>Objective value at <see cref="Point"/>. For nonnegative least squares this is the residual sum of squares.</summary>
    public T Objective { get; init; }

    /// <summary>Solver status: 1 optimal, 0 iteration limit, -2 infeasible, -3 unbounded, -6 nonconvex quadratic model.</summary>
    public int Status { get; init; }

    /// <summary>Pareto set for multiobjective search. Empty for single-objective results.</summary>
    public T[][] Pareto { get; init; } = [];

    /// <summary>Constraint residual at <see cref="Point"/>. Zero when the result does not report a residual.</summary>
    public T ConstraintResidual { get; init; }

    /// <summary>Dual variables of the active constraints. Empty when the solver does not report dual variables.</summary>
    public T[] DualVariables { get; init; } = [];
}
