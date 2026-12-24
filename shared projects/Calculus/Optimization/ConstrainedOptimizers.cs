using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus.Optimization;

/// <summary>Constrained nonlinear optimization.</summary>
public static partial class ConstrainedOptimizers
{
    static T N<T>(double value) where T : INumberBase<T> => T.CreateTruncating(value);

    /// <summary>
    /// Minimizes a nonlinear objective by sequential quadratic programming.
    /// The Lagrangian Hessian is a damped BFGS matrix. Each step solves a quadratic model, and the step length follows an L1 merit line search.
    /// Nonlinear inequalities are c(x) &lt;= 0. Linear inequalities are A x &lt;= b.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="initial">Starting point. The length is the number of variables.</param>
    /// <param name="inequalities">Nonlinear inequalities c(x). A positive component is a violation. Null means none.</param>
    /// <param name="maxIterations">Maximum sequential quadratic iterations.</param>
    /// <param name="context">Execution policy for independent work. Null uses the ambient context.</param>
    /// <param name="equalities">Nonlinear equalities. Null means none.</param>
    /// <param name="linearInequality">Linear inequality matrix, one constraint per row. Null means none.</param>
    /// <param name="linearInequalityRhs">Right-hand side of the linear inequalities.</param>
    /// <param name="linearEquality">Linear equality matrix, one constraint per row. Null means none.</param>
    /// <param name="linearEqualityRhs">Right-hand side of the linear equalities.</param>
    /// <param name="lower">Lower bounds. Null means unbounded below.</param>
    /// <param name="upper">Upper bounds. Null means unbounded above.</param>
    /// <returns>Best point found, its objective value, and status.</returns>
    public static OptimizationResult<T> SequentialQuadratic<T>(
        MultiVariableFunction<T> objective,
        T[] initial,
        Func<T[], T[]>? inequalities = null,
        int maxIterations = 40,
        ComputingContext? context = null,
        Func<T[], T[]>? equalities = null,
        Matrix<T>? linearInequality = null,
        T[]? linearInequalityRhs = null,
        Matrix<T>? linearEquality = null,
        T[]? linearEqualityRhs = null,
        T[]? lower = null,
        T[]? upper = null)
        where T : struct, IFloatingPointIeee754<T>
        => RunSequentialQuadratic(objective, initial, inequalities, maxIterations, context, equalities, linearInequality, linearInequalityRhs, linearEquality, linearEqualityRhs, lower, upper);

    /// <summary>
    /// Minimizes a nonlinear objective subject to inequalities c(x) &lt; 0, using a logarithmic barrier with a primal-dual schedule.
    /// The starting point should be strictly feasible.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="initial">Starting point. The length is the number of variables.</param>
    /// <param name="inequalities">Inequality values c(x). Feasible points have every component negative.</param>
    /// <param name="maxIterations">Maximum barrier iterations.</param>
    /// <param name="context">Execution policy for independent work. Null uses the ambient context.</param>
    /// <returns>Best feasible point found, its objective value, and status.</returns>
    public static OptimizationResult<T> PrimalDual<T>(
        MultiVariableFunction<T> objective,
        T[] initial,
        Func<T[], T[]> inequalities,
        int maxIterations = 40,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => BarrierSearch(objective, initial, inequalities, maxIterations, context, dual: true);

    /// <summary>
    /// Minimizes a nonlinear objective subject to inequalities c(x) &lt; 0, using a logarithmic barrier.
    /// The starting point should be strictly feasible.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="initial">Starting point. The length is the number of variables.</param>
    /// <param name="inequalities">Inequality values c(x). Feasible points have every component negative.</param>
    /// <param name="maxIterations">Maximum barrier iterations.</param>
    /// <param name="context">Execution policy for independent work. Null uses the ambient context.</param>
    /// <returns>Best feasible point found, its objective value, and status.</returns>
    public static OptimizationResult<T> LogBarrier<T>(
        MultiVariableFunction<T> objective,
        T[] initial,
        Func<T[], T[]> inequalities,
        int maxIterations = 40,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => BarrierSearch(objective, initial, inequalities, maxIterations, context, dual: false);

    /// <summary>
    /// Minimizes the sum of squared residuals subject to box bounds, using Levenberg-Marquardt steps projected onto the bounds.
    /// A variable whose lower and upper bounds are equal stays fixed.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the residuals.</typeparam>
    /// <param name="residuals">Residual function. The output span receives <paramref name="residualCount"/> values.</param>
    /// <param name="residualCount">Number of residual components.</param>
    /// <param name="initial">Starting point. The length is the number of variables.</param>
    /// <param name="lower">Lower bounds, one per variable.</param>
    /// <param name="upper">Upper bounds, one per variable.</param>
    /// <param name="maxIterations">Maximum outer iterations.</param>
    /// <returns>Best point found and the residual sum of squares.</returns>
    public static OptimizationResult<T> BoundedLevenbergMarquardt<T>(
        VectorFieldFunction<T> residuals,
        int residualCount,
        T[] initial,
        T[] lower,
        T[] upper,
        int maxIterations = 60)
        where T : struct, IFloatingPointIeee754<T>
        => RunBoundedLeastSquares(residuals, residualCount, initial, lower, upper, maxIterations);

    /// <summary>
    /// Minimizes a smooth objective on a box by a projected Newton step inside a trust radius.
    /// The gradient and Hessian are formed by finite differences.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="initial">Starting point. The length is the number of variables.</param>
    /// <param name="lower">Lower bounds, one per variable.</param>
    /// <param name="upper">Upper bounds, one per variable.</param>
    /// <param name="maxIterations">Maximum trust-region iterations.</param>
    /// <param name="context">Execution policy for independent work. Null uses the ambient context.</param>
    /// <returns>Best point found, its objective value, and status.</returns>
    public static OptimizationResult<T> ProjectedNewton<T>(
        MultiVariableFunction<T> objective,
        T[] initial,
        T[] lower,
        T[] upper,
        int maxIterations = 50,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => RunTrustReflect(objective, initial, lower, upper, maxIterations, context);

    static OptimizationResult<T> BarrierSearch<T>(
        MultiVariableFunction<T> objective,
        T[] initial,
        Func<T[], T[]> inequalities,
        int maxIterations,
        ComputingContext? context,
        bool dual)
        where T : struct, IFloatingPointIeee754<T>
    {
        var x = (T[])initial.Clone();
        T mu = dual ? N<T>(0.2) : N<T>(1);
        for (int iter = 0; iter < maxIterations; iter++)
        {
            T Barrier(ReadOnlySpan<T> point)
            {
                var copy = point.ToArray();
                T value = objective(copy);
                foreach (T g in inequalities(copy))
                {
                    if (g >= T.Zero)
                        return T.PositiveInfinity;
                    value -= mu * T.Log(-g);
                }

                return value;
            }

            var gradient = Gradient(Barrier, x, context);
            var candidate = (T[])x.Clone();
            var current = x;
            ComputingContextExecution.ForEach(context, 0, x.Length, i =>
                candidate[i] = current[i] - N<T>(0.05) * gradient[i], workPerItem: 1);
            bool feasible = true;
            foreach (T g in inequalities(candidate))
                if (g >= T.Zero) feasible = false;
            if (feasible && Barrier(candidate) <= Barrier(x))
                x = candidate;
            mu *= N<T>(0.5);
        }

        return new OptimizationResult<T> { Point = x, Objective = objective(x), Status = 1 };
    }

    internal static T[] Gradient<T>(MultiVariableFunction<T> objective, T[] x, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var gradient = new T[x.Length];
        T center = objective(x);
        ComputingContextExecution.ForEach(context, 0, x.Length, i =>
        {
            T h = T.Max(T.Abs(x[i]), T.One) * N<T>(1e-6);
            var trial = (T[])x.Clone();
            trial[i] += h;
            gradient[i] = (objective(trial) - center) / h;
        }, workPerItem: x.Length);
        return gradient;
    }

    internal static void Project<T>(T[] x, T[] lower, T[] upper) where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = 0; i < x.Length; i++)
        {
            if (x[i] < lower[i]) x[i] = lower[i];
            if (x[i] > upper[i]) x[i] = upper[i];
        }
    }

    static T Cost<T>(T[] residual) where T : struct, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        foreach (T value in residual)
            sum += value * value;
        return sum;
    }
}
