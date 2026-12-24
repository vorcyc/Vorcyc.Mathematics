using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus.Optimization;

/// <summary>Second-order cone constraint ||A x + b|| &lt;= c' x + d.</summary>
/// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
public sealed class SecondOrderCone<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Cone matrix A, one row per cone residual.</summary>
    public required Matrix<T> A { get; init; }

    /// <summary>Cone offset b, one entry per row of <see cref="A"/>.</summary>
    public required T[] B { get; init; }

    /// <summary>Linear coefficients of the cone bound.</summary>
    public required T[] C { get; init; }

    /// <summary>Constant term of the cone bound.</summary>
    public T D { get; init; }
}

/// <summary>Goal attainment, minimax, constrained least squares, second-order cone, and semidefinite programs.</summary>
public static class ConstrainedGoals
{
    /// <summary>
    /// Minimizes the worst weighted goal violation.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables.</typeparam>
    /// <param name="objectives">Objective functions, one per goal.</param>
    /// <param name="goals">Goal values, one per objective.</param>
    /// <param name="weights">Positive weights, one per objective.</param>
    /// <param name="start">Initial decision vector.</param>
    /// <param name="lower">Optional lower bounds.</param>
    /// <param name="upper">Optional upper bounds.</param>
    /// <returns>Attained point, the worst weighted violation, and status 1 when the search finished.</returns>
    public static OptimizationResult<T> GoalAttainment<T>(
        Func<T[], T>[] objectives,
        T[] goals,
        T[] weights,
        T[] start,
        T[]? lower = null,
        T[]? upper = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var step = InitialStep(start);
        T[] point = NelderMeadOptimizer.Minimize(candidate =>
        {
            T[] x = Project(candidate, lower, upper);
            T worst = T.CreateTruncating(-1e6);
            for (int i = 0; i < objectives.Length; i++)
            {
                T weight = weights[i] == T.Zero ? T.One : weights[i];
                worst = T.Max(worst, (objectives[i](x) - goals[i]) / weight);
            }

            return worst + BoundPenalty(candidate, lower, upper);
        }, start, step, 300);
        point = Project(point, lower, upper);
        T value = T.CreateTruncating(-1e6);
        for (int i = 0; i < objectives.Length; i++)
        {
            T weight = weights[i] == T.Zero ? T.One : weights[i];
            value = T.Max(value, (objectives[i](point) - goals[i]) / weight);
        }

        return new OptimizationResult<T> { Point = point, Objective = value, Status = 1 };
    }

    /// <summary>
    /// Minimizes the maximum of several objective functions.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables.</typeparam>
    /// <param name="objectives">Objective functions.</param>
    /// <param name="start">Initial decision vector.</param>
    /// <param name="lower">Optional lower bounds.</param>
    /// <param name="upper">Optional upper bounds.</param>
    /// <returns>Minimax point, the maximum objective at that point, and status 1 when the search finished.</returns>
    public static OptimizationResult<T> Minimax<T>(
        Func<T[], T>[] objectives,
        T[] start,
        T[]? lower = null,
        T[]? upper = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T[] point = NelderMeadOptimizer.Minimize(candidate =>
        {
            T[] x = Project(candidate, lower, upper);
            T worst = objectives[0](x);
            for (int i = 1; i < objectives.Length; i++)
                worst = T.Max(worst, objectives[i](x));
            return worst + BoundPenalty(candidate, lower, upper);
        }, start, InitialStep(start), 300);
        point = Project(point, lower, upper);
        T value = objectives[0](point);
        for (int i = 1; i < objectives.Length; i++)
            value = T.Max(value, objectives[i](point));
        return new OptimizationResult<T> { Point = point, Objective = value, Status = 1 };
    }

    /// <summary>
    /// Minimizes the squared residual of a linear model subject to linear constraints and bounds.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="design">Design matrix C.</param>
    /// <param name="observations">Observation vector d. The length must equal the row count of <paramref name="design"/>.</param>
    /// <param name="inequality">Inequality matrix A, one constraint per row. Null means no inequalities.</param>
    /// <param name="inequalityRhs">Right-hand side of the inequalities.</param>
    /// <param name="equality">Equality matrix, one constraint per row. Null means no equalities.</param>
    /// <param name="equalityRhs">Right-hand side of the equalities.</param>
    /// <param name="lower">Optional lower bounds.</param>
    /// <param name="upper">Optional upper bounds.</param>
    /// <param name="context">Execution policy for independent Gram columns and residual rows. Null uses the ambient context. The quadratic-program solve stays sequential.</param>
    /// <returns>Solution, residual sum of squares, and the quadratic-program status.</returns>
    public static OptimizationResult<T> ConstrainedLeastSquares<T>(
        Matrix<T> design,
        T[] observations,
        Matrix<T>? inequality = null,
        T[]? inequalityRhs = null,
        Matrix<T>? equality = null,
        T[]? equalityRhs = null,
        T[]? lower = null,
        T[]? upper = null,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = design.Columns;
        var hessian = new T[n * n];
        var linear = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
            {
                T sum = T.Zero;
                for (int row = 0; row < design.Rows; row++)
                    sum += design[row, i] * design[row, j];
                hessian[i * n + j] = T.CreateTruncating(2) * sum;
            }

            T rhs = T.Zero;
            for (int row = 0; row < design.Rows; row++)
                rhs += design[row, i] * observations[row];
            linear[i] = T.CreateTruncating(-2) * rhs;
        }, workPerItem: (long)design.Rows * n);

        var solved = QuadraticProgram<T>.Minimize(
            hessian,
            linear,
            Flatten(inequality),
            inequality?.Rows ?? 0,
            inequalityRhs,
            Flatten(equality),
            equality?.Rows ?? 0,
            equalityRhs,
            lower,
            upper,
            T.CreateTruncating(1e-8),
            200);
        var squares = new T[design.Rows];
        ComputingContextExecution.ForEach(context, 0, design.Rows, row =>
        {
            T fit = T.Zero;
            for (int column = 0; column < n; column++)
                fit += design[row, column] * solved.X[column];
            T error = fit - observations[row];
            squares[row] = error * error;
        }, workPerItem: n);
        T residual = T.Zero;
        for (int row = 0; row < squares.Length; row++)
            residual += squares[row];

        return new OptimizationResult<T> { Point = solved.X, Objective = residual, Status = solved.ExitFlag };
    }

    /// <summary>
    /// Minimizes a linear objective subject to linear inequalities and second-order cone constraints.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="cost">Objective coefficients.</param>
    /// <param name="start">Initial point.</param>
    /// <param name="cones">Second-order cone constraints.</param>
    /// <param name="inequality">Optional linear inequalities A x &lt;= b.</param>
    /// <param name="inequalityRhs">Right-hand side of the inequalities.</param>
    /// <param name="context">Execution policy for independent cone terms and finite-difference coordinates. Null uses the ambient context. The interior-point iteration stays sequential.</param>
    /// <returns>Best point, objective value, and status 1 when the constraints are satisfied, otherwise 0.</returns>
    public static OptimizationResult<T> SecondOrderCone<T>(
        T[] cost,
        T[] start,
        SecondOrderCone<T>[] cones,
        Matrix<T>? inequality = null,
        T[]? inequalityRhs = null,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var solved = InteriorPoint(
            start,
            point => Dot(cost, point),
            point => ConeViolation(point, cones, inequality, inequalityRhs, context),
            (point, mu) =>
            {
                T value = Dot(cost, point);
                var terms = new T[cones.Length];
                var blocked = new bool[cones.Length];
                ComputingContextExecution.ForEach(context, 0, cones.Length, index =>
                {
                    var cone = cones[index];
                    T norm = T.Zero;
                    for (int row = 0; row < cone.A.Rows; row++)
                    {
                        T entry = cone.B[row];
                        for (int column = 0; column < cone.A.Columns; column++)
                            entry += cone.A[row, column] * point[column];
                        norm += entry * entry;
                    }

                    T bound = cone.D + Dot(cone.C, point);
                    T gap = bound * bound - norm;
                    if (gap <= T.Zero || bound <= T.Zero)
                    {
                        blocked[index] = true;
                        return;
                    }

                    terms[index] = mu * T.Log(gap);
                }, workPerItem: point.Length);

                for (int index = 0; index < cones.Length; index++)
                {
                    if (blocked[index])
                        return T.CreateTruncating(1e12);
                    value -= terms[index];
                }

                if (inequality != null && inequalityRhs != null)
                {
                    var slacks = new T[inequality.Rows];
                    var invalid = new bool[inequality.Rows];
                    ComputingContextExecution.ForEach(context, 0, inequality.Rows, row =>
                    {
                        T slack = inequalityRhs[row];
                        for (int column = 0; column < inequality.Columns; column++)
                            slack -= inequality[row, column] * point[column];
                        if (slack <= T.Zero)
                        {
                            invalid[row] = true;
                            return;
                        }

                        slacks[row] = mu * T.Log(slack);
                    }, workPerItem: inequality.Columns);

                    for (int row = 0; row < inequality.Rows; row++)
                    {
                        if (invalid[row])
                            return T.CreateTruncating(1e12);
                        value -= slacks[row];
                    }
                }

                return value;
            },
            context);
        return WithConeDual(solved, cost, cones, inequality, inequalityRhs, context);
    }

    /// <summary>
    /// Minimizes a linear objective subject to a linear matrix inequality.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="cost">Objective coefficients.</param>
    /// <param name="start">Initial point.</param>
    /// <param name="constant">Constant matrix F0 of the inequality F0 + sum x_i F_i ≽ 0. The stored matrix is the negative form used by the eigenvalue check: the constraint is that constant + sum x_i terms stays positive semidefinite.</param>
    /// <param name="terms">Coefficient matrices F_i, one per decision variable.</param>
    /// <param name="context">Execution policy for independent matrix entries, the eigendecomposition, and finite-difference coordinates. Null uses the ambient context. The interior-point iteration stays sequential.</param>
    /// <returns>Best point, objective value, and status 1 when the matrix inequality holds, otherwise 0.</returns>
    public static OptimizationResult<T> Semidefinite<T>(
        T[] cost,
        T[] start,
        Matrix<T> constant,
        Matrix<T>[] terms,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var solved = InteriorPoint(
            start,
            point => Dot(cost, point),
            point => SemidefiniteViolation(point, constant, terms, context),
            (point, mu) =>
            {
                int n = constant.Rows;
                var matrix = constant.Clone();
                ComputingContextExecution.ForEach(context, 0, n, i =>
                {
                    for (int j = 0; j < n; j++)
                    {
                        for (int k = 0; k < point.Length; k++)
                            matrix[i, j] += point[k] * terms[k][i, j];
                    }
                }, workPerItem: (long)n * Math.Max(point.Length, 1));
                var eigen = MatrixDecomposition.SymmetricEigendecomposition(matrix, context: context);
                T logDet = T.Zero;
                foreach (T value in eigen.Eigenvalues)
                {
                    if (value <= T.Zero)
                        return T.CreateTruncating(1e12);
                    logDet += T.Log(value);
                }

                return Dot(cost, point) - mu * logDet;
            },
            context);
        return WithSemidefiniteDual(solved, cost, constant, terms, context);
    }

    static OptimizationResult<T> InteriorPoint<T>(
        T[] start,
        Func<T[], T> objective,
        Func<T[], T> violation,
        Func<T[], T, T> barrier,
        ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var point = (T[])start.Clone();
        if (violation(point) > T.CreateTruncating(1e-8))
            point = FindFeasible(point, violation, context);
        if (violation(point) > T.CreateTruncating(1e-6))
        {
            return new OptimizationResult<T>
            {
                Point = point,
                Objective = objective(point),
                Status = 0,
                ConstraintResidual = violation(point),
            };
        }

        point = MoveInside(point, violation, candidate => barrier(candidate, T.One));
        T mu = T.One;
        for (int outer = 0; outer < 8; outer++)
        {
            for (int iteration = 0; iteration < 40; iteration++)
            {
                var gradient = Gradient(candidate => barrier(candidate, mu), point, context);
                var hessian = Hessian(candidate => barrier(candidate, mu), point, context);
                var step = SolveNewton(hessian, gradient);
                T length = T.Zero;
                if (step != null)
                {
                    for (int i = 0; i < step.Length; i++)
                        length += step[i] * step[i];
                }

                if (step == null || T.Sqrt(length) <= T.CreateTruncating(1e-10))
                {
                    step = gradient;
                    length = T.Zero;
                    for (int i = 0; i < step.Length; i++)
                        length += step[i] * step[i];
                    if (T.Sqrt(length) <= T.CreateTruncating(1e-8))
                        break;
                }

                T alpha = step == gradient ? T.CreateTruncating(0.1) : T.One;
                var trial = (T[])point.Clone();
                bool accepted = false;
                T current = barrier(point, mu);
                for (int search = 0; search < 16; search++)
                {
                    for (int i = 0; i < point.Length; i++)
                        trial[i] = point[i] - alpha * step[i];
                    T next = barrier(trial, mu);
                    if (violation(trial) <= T.CreateTruncating(1e-10) && next < current && next < T.CreateTruncating(1e11))
                    {
                        accepted = true;
                        break;
                    }

                    alpha /= T.CreateTruncating(2);
                }

                if (!accepted)
                {
                    alpha = T.CreateTruncating(0.1);
                    accepted = false;
                    for (int search = 0; search < 16; search++)
                    {
                        for (int i = 0; i < point.Length; i++)
                            trial[i] = point[i] - alpha * gradient[i];
                        T next = barrier(trial, mu);
                        if (violation(trial) <= T.CreateTruncating(1e-10) && next < current && next < T.CreateTruncating(1e11))
                        {
                            accepted = true;
                            break;
                        }

                        alpha /= T.CreateTruncating(2);
                    }
                }

                if (!accepted)
                    break;
                point = (T[])trial.Clone();
            }

            mu *= T.CreateTruncating(0.2);
        }

        for (int iteration = 0; iteration < 80; iteration++)
        {
            var gradient = Gradient(objective, point, context);
            T alpha = T.One;
            bool accepted = false;
            var trial = (T[])point.Clone();
            for (int search = 0; search < 16; search++)
            {
                for (int i = 0; i < point.Length; i++)
                    trial[i] = point[i] - alpha * gradient[i];
                var projected = ProjectFeasible(trial, violation, context);
                if (violation(projected) <= T.CreateTruncating(1e-8) && objective(projected) < objective(point) - T.CreateTruncating(1e-12))
                {
                    trial = projected;
                    accepted = true;
                    break;
                }

                alpha /= T.CreateTruncating(2);
            }

            if (!accepted)
                break;
            point = (T[])trial.Clone();
        }

        T coordinate = T.One;
        var probe = (T[])point.Clone();
        for (int pass = 0; pass < 48 && coordinate > T.CreateTruncating(1e-8); pass++)
        {
            bool moved = false;
            for (int i = 0; i < point.Length; i++)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Array.Copy(point, probe, point.Length);
                    probe[i] = point[i] + T.CreateTruncating(sign) * coordinate;
                    T nextViolation = violation(probe);
                    T nextObjective = objective(probe);
                    T currentObjective = objective(point);
                    if (nextViolation <= T.CreateTruncating(1e-8)
                        && (nextObjective < currentObjective - T.CreateTruncating(1e-14)
                            || (nextObjective <= currentObjective + T.CreateTruncating(1e-14) && nextViolation < violation(point) - T.CreateTruncating(1e-16))))
                    {
                        point = (T[])probe.Clone();
                        moved = true;
                    }
                }
            }

            if (!moved)
                coordinate /= T.CreateTruncating(2);
        }

        T residual = violation(point);
        return new OptimizationResult<T>
        {
            Point = point,
            Objective = objective(point),
            Status = residual <= T.CreateTruncating(1e-4) ? 1 : 0,
            ConstraintResidual = residual,
        };
    }

    static T[] ProjectFeasible<T>(T[] start, Func<T[], T> violation, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (violation(start) <= T.CreateTruncating(1e-10))
            return (T[])start.Clone();
        return FindFeasible(start, violation, context);
    }

    static T[] FindFeasible<T>(T[] start, Func<T[], T> violation, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var point = (T[])start.Clone();
        for (int iteration = 0; iteration < 80; iteration++)
        {
            if (violation(point) <= T.CreateTruncating(1e-8))
                return point;
            var gradient = Gradient(violation, point, context);
            T norm = T.Zero;
            for (int i = 0; i < gradient.Length; i++)
                norm += gradient[i] * gradient[i];
            norm = T.Sqrt(norm);
            if (norm <= T.Epsilon)
                break;
            T step = T.CreateTruncating(0.2);
            var trial = (T[])point.Clone();
            bool improved = false;
            for (int search = 0; search < 10; search++)
            {
                for (int i = 0; i < point.Length; i++)
                    trial[i] = point[i] - step * gradient[i] / norm;
                if (violation(trial) < violation(point))
                {
                    improved = true;
                    break;
                }

                step /= T.CreateTruncating(2);
            }

            if (!improved)
                break;
            point = (T[])trial.Clone();
        }

        return point;
    }

    static T[] MoveInside<T>(T[] point, Func<T[], T> violation, Func<T[], T> barrier)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (barrier(point) < T.CreateTruncating(1e11))
            return point;
        var trial = (T[])point.Clone();
        for (int attempt = 0; attempt < 12; attempt++)
        {
            T scale = T.CreateTruncating(0.05) * T.CreateTruncating(attempt + 1);
            for (int direction = 0; direction < point.Length; direction++)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Array.Copy(point, trial, point.Length);
                    trial[direction] += T.CreateTruncating(sign) * scale * T.Max(T.Abs(point[direction]), T.One);
                    if (violation(trial) <= T.Zero && barrier(trial) < T.CreateTruncating(1e11))
                        return (T[])trial.Clone();
                }
            }

            Array.Copy(point, trial, point.Length);
            for (int i = 0; i < trial.Length; i++)
                trial[i] += scale;
            if (violation(trial) <= T.Zero && barrier(trial) < T.CreateTruncating(1e11))
                return trial;
        }

        return point;
    }

    static T[] Gradient<T>(Func<T[], T> function, T[] point, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var gradient = new T[point.Length];
        ComputingContextExecution.ForEach(context, 0, point.Length, i =>
        {
            var trial = (T[])point.Clone();
            T step = T.Max(T.Abs(point[i]), T.One) * T.CreateTruncating(1e-6);
            trial[i] = point[i] + step;
            T plus = function(trial);
            trial[i] = point[i] - step;
            T minus = function(trial);
            gradient[i] = (plus - minus) / (T.CreateTruncating(2) * step);
        }, workPerItem: point.Length);

        return gradient;
    }

    static T[,] Hessian<T>(Func<T[], T> function, T[] point, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = point.Length;
        var hessian = new T[n, n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            var trial = (T[])point.Clone();
            T hi = T.Max(T.Abs(point[i]), T.One) * T.CreateTruncating(1e-6);
            for (int j = 0; j < n; j++)
            {
                T hj = T.Max(T.Abs(point[j]), T.One) * T.CreateTruncating(1e-6);
                trial[i] = point[i] + hi;
                trial[j] = point[j] + hj;
                T pp = function(trial);
                trial[j] = point[j] - hj;
                T pm = function(trial);
                trial[i] = point[i] - hi;
                T mm = function(trial);
                trial[j] = point[j] + hj;
                T mp = function(trial);
                hessian[i, j] = (pp - pm - mp + mm) / (T.CreateTruncating(4) * hi * hj);
                trial[i] = point[i];
                trial[j] = point[j];
            }
        }, workPerItem: (long)n * n);

        return hessian;
    }

    static T[]? SolveNewton<T>(T[,] hessian, T[] gradient)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = gradient.Length;
        var a = (T[,])hessian.Clone();
        var b = new T[n];
        for (int i = 0; i < n; i++)
        {
            b[i] = gradient[i];
            a[i, i] += T.CreateTruncating(1e-8);
        }

        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            T best = T.Abs(a[k, k]);
            for (int row = k + 1; row < n; row++)
            {
                T value = T.Abs(a[row, k]);
                if (value > best)
                {
                    best = value;
                    pivot = row;
                }
            }

            if (best <= T.Epsilon)
                return null;
            if (pivot != k)
            {
                for (int column = 0; column < n; column++)
                    (a[k, column], a[pivot, column]) = (a[pivot, column], a[k, column]);
                (b[k], b[pivot]) = (b[pivot], b[k]);
            }

            for (int row = k + 1; row < n; row++)
            {
                T factor = a[row, k] / a[k, k];
                for (int column = k; column < n; column++)
                    a[row, column] -= factor * a[k, column];
                b[row] -= factor * b[k];
            }
        }

        var step = new T[n];
        for (int row = n - 1; row >= 0; row--)
        {
            T sum = b[row];
            for (int column = row + 1; column < n; column++)
                sum -= a[row, column] * step[column];
            step[row] = sum / a[row, row];
        }

        return step;
    }

    static T[]? Flatten<T>(Matrix<T>? matrix) where T : struct, IFloatingPointIeee754<T>
    {
        if (matrix == null)
            return null;
        var values = new T[matrix.Rows * matrix.Columns];
        for (int row = 0; row < matrix.Rows; row++)
            for (int column = 0; column < matrix.Columns; column++)
                values[row * matrix.Columns + column] = matrix[row, column];
        return values;
    }

    static T[] InitialStep<T>(T[] start) where T : struct, IFloatingPointIeee754<T>
    {
        var step = new T[start.Length];
        for (int i = 0; i < start.Length; i++)
            step[i] = T.CreateTruncating(0.1) * T.Max(T.Abs(start[i]), T.One);
        return step;
    }

    static T[] Project<T>(T[] point, T[]? lower, T[]? upper) where T : struct, IFloatingPointIeee754<T>
    {
        var projected = (T[])point.Clone();
        for (int i = 0; i < projected.Length; i++)
        {
            if (lower != null && projected[i] < lower[i])
                projected[i] = lower[i];
            if (upper != null && projected[i] > upper[i])
                projected[i] = upper[i];
        }

        return projected;
    }

    static T BoundPenalty<T>(T[] point, T[]? lower, T[]? upper) where T : struct, IFloatingPointIeee754<T>
    {
        T penalty = T.Zero;
        for (int i = 0; i < point.Length; i++)
        {
            if (lower != null && point[i] < lower[i])
                penalty += lower[i] - point[i];
            if (upper != null && point[i] > upper[i])
                penalty += point[i] - upper[i];
        }

        return penalty * T.CreateTruncating(1e3);
    }

    static T Dot<T>(T[] left, T[] right) where T : struct, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 0; i < left.Length; i++)
            sum += left[i] * right[i];
        return sum;
    }

    static T ConeViolation<T>(T[] point, SecondOrderCone<T>[] cones, Matrix<T>? inequality, T[]? inequalityRhs, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var parts = new T[cones.Length];
        ComputingContextExecution.ForEach(context, 0, cones.Length, index =>
        {
            var cone = cones[index];
            T norm = T.Zero;
            for (int row = 0; row < cone.A.Rows; row++)
            {
                T value = cone.B[row];
                for (int column = 0; column < cone.A.Columns; column++)
                    value += cone.A[row, column] * point[column];
                norm += value * value;
            }

            T bound = cone.D + Dot(cone.C, point);
            T excess = T.Sqrt(norm) - bound;
            T part = T.Zero;
            if (excess > T.Zero)
                part += excess;
            if (bound < T.Zero)
                part += -bound;
            parts[index] = part;
        }, workPerItem: point.Length);

        T violation = T.Zero;
        for (int index = 0; index < parts.Length; index++)
            violation += parts[index];

        if (inequality != null && inequalityRhs != null)
        {
            var extras = new T[inequality.Rows];
            ComputingContextExecution.ForEach(context, 0, inequality.Rows, row =>
            {
                T value = T.Zero;
                for (int column = 0; column < inequality.Columns; column++)
                    value += inequality[row, column] * point[column];
                if (value > inequalityRhs[row])
                    extras[row] = value - inequalityRhs[row];
            }, workPerItem: inequality.Columns);

            for (int row = 0; row < extras.Length; row++)
                violation += extras[row];
        }

        return violation;
    }

    static T SemidefiniteViolation<T>(T[] point, Matrix<T> constant, Matrix<T>[] terms, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = constant.Rows;
        var matrix = constant.Clone();
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
            {
                for (int k = 0; k < point.Length; k++)
                    matrix[i, j] += point[k] * terms[k][i, j];
            }
        }, workPerItem: (long)n * Math.Max(point.Length, 1));
        var eigen = MatrixDecomposition.SymmetricEigendecomposition(matrix, context: context);
        T violation = T.Zero;
        foreach (T value in eigen.Eigenvalues)
            if (value < T.Zero)
                violation -= value;
        return violation;
    }

    static OptimizationResult<T> WithConeDual<T>(OptimizationResult<T> solved, T[] cost, SecondOrderCone<T>[] cones, Matrix<T>? inequality, T[]? inequalityRhs, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int inequalityCount = inequality != null && inequalityRhs != null ? inequality.Rows : 0;
        var dual = new T[inequalityCount + cones.Length];
        if (inequality != null && inequalityRhs != null)
        {
            ComputingContextExecution.ForEach(context, 0, inequality.Rows, row =>
            {
                T slack = inequalityRhs[row];
                for (int column = 0; column < inequality.Columns; column++)
                    slack -= inequality[row, column] * solved.Point[column];
                dual[row] = slack <= T.CreateTruncating(1e-8) ? T.One : T.Zero;
            }, workPerItem: inequality.Columns);
        }

        ComputingContextExecution.ForEach(context, 0, cones.Length, index =>
        {
            var cone = cones[index];
            T norm = T.Zero;
            for (int row = 0; row < cone.A.Rows; row++)
            {
                T entry = cone.B[row];
                for (int column = 0; column < cone.A.Columns; column++)
                    entry += cone.A[row, column] * solved.Point[column];
                norm += entry * entry;
            }

            T bound = cone.D + Dot(cone.C, solved.Point);
            T gap = bound * bound - norm;
            dual[inequalityCount + index] = gap <= T.CreateTruncating(1e-8) ? T.One : T.Zero;
        }, workPerItem: 8);

        _ = cost;
        return CopyResult(solved, dual);
    }

    static OptimizationResult<T> WithSemidefiniteDual<T>(OptimizationResult<T> solved, T[] cost, Matrix<T> constant, Matrix<T>[] terms, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = constant.Rows;
        var matrix = constant.Clone();
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
                for (int k = 0; k < solved.Point.Length; k++)
                    matrix[i, j] += solved.Point[k] * terms[k][i, j];
        }, workPerItem: (long)n * Math.Max(solved.Point.Length, 1));
        var eigen = MatrixDecomposition.SymmetricEigendecomposition(matrix, context: context);
        var dual = new T[eigen.Eigenvalues.Length];
        ComputingContextExecution.ForEach(context, 0, dual.Length, i =>
            dual[i] = eigen.Eigenvalues[i] <= T.CreateTruncating(1e-8) ? T.One : T.Zero, workPerItem: 1);
        _ = cost;
        return CopyResult(solved, dual);
    }

    static OptimizationResult<T> CopyResult<T>(OptimizationResult<T> solved, T[] dual)
        where T : struct, IFloatingPointIeee754<T>
        => new()
        {
            Point = solved.Point,
            Objective = solved.Objective,
            Status = solved.Status,
            Pareto = solved.Pareto,
            ConstraintResidual = solved.ConstraintResidual,
            DualVariables = dual,
        };
}
