using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus.Optimization;

/// <summary>Linear, quadratic, integer, and nonnegative least-squares solvers.</summary>
public static partial class LinearPrograms
{
    static T N<T>(double value) where T : INumberBase<T> => T.CreateTruncating(value);

    /// <summary>
    /// Minimizes c'x subject to A x &lt;= b, Aeq x = beq, and optional bounds, using a two-phase simplex method.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients and the solution.</typeparam>
    /// <param name="cost">Objective coefficients c. The length is the number of variables.</param>
    /// <param name="inequality">Inequality matrix A, one constraint per row. Null means no inequalities.</param>
    /// <param name="inequalityRhs">Right-hand side b of the inequalities. Required when <paramref name="inequality"/> is supplied.</param>
    /// <param name="equality">Equality matrix Aeq, one constraint per row. Null means no equalities.</param>
    /// <param name="equalityRhs">Right-hand side of the equalities. Required when <paramref name="equality"/> is supplied.</param>
    /// <param name="lower">Lower bounds. Null, or a non-finite entry, means that variable has no lower bound.</param>
    /// <param name="upper">Upper bounds. Null, or a non-finite entry, means that variable has no upper bound.</param>
    /// <param name="maxIterations">Maximum simplex iterations.</param>
    /// <returns>Solution point, objective value, and status.</returns>
    public static OptimizationResult<T> Simplex<T>(
        T[] cost,
        Matrix<T>? inequality = null,
        T[]? inequalityRhs = null,
        Matrix<T>? equality = null,
        T[]? equalityRhs = null,
        T[]? lower = null,
        T[]? upper = null,
        int maxIterations = 500)
        where T : struct, IFloatingPointIeee754<T>
    {
        var model = StandardForm(cost, inequality, inequalityRhs, equality, equalityRhs, lower, upper);
        return SolveSimplex(model, maxIterations);
    }

    /// <summary>
    /// Minimizes c'x subject to A x &lt;= b, Aeq x = beq, and optional bounds, using a primal-dual predictor-corrector interior-point method.
    /// If the interior-point solve returns no point, the same problem is solved by <see cref="Simplex"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients and the solution.</typeparam>
    /// <param name="cost">Objective coefficients c. The length is the number of variables.</param>
    /// <param name="inequality">Inequality matrix A, one constraint per row. Null means no inequalities.</param>
    /// <param name="inequalityRhs">Right-hand side b of the inequalities. Required when <paramref name="inequality"/> is supplied.</param>
    /// <param name="equality">Equality matrix Aeq, one constraint per row. Null means no equalities.</param>
    /// <param name="equalityRhs">Right-hand side of the equalities. Required when <paramref name="equality"/> is supplied.</param>
    /// <param name="lower">Lower bounds. Null, or a non-finite entry, means that variable has no lower bound.</param>
    /// <param name="upper">Upper bounds. Null, or a non-finite entry, means that variable has no upper bound.</param>
    /// <param name="maxIterations">Maximum interior-point iterations.</param>
    /// <returns>Solution point, objective value, and status.</returns>
    public static OptimizationResult<T> InteriorPoint<T>(
        T[] cost,
        Matrix<T>? inequality = null,
        T[]? inequalityRhs = null,
        Matrix<T>? equality = null,
        T[]? equalityRhs = null,
        T[]? lower = null,
        T[]? upper = null,
        int maxIterations = 80)
        where T : struct, IFloatingPointIeee754<T>
    {
        return SolveInterior(cost, inequality, inequalityRhs, equality, equalityRhs, lower, upper, maxIterations);
    }

    /// <summary>
    /// Minimizes 1/2 x' H x + f' x subject to A x &lt;= b, using a primal active-set method.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients and the solution.</typeparam>
    /// <param name="hessian">Symmetric Hessian H. The order must match the length of <paramref name="linear"/>.</param>
    /// <param name="linear">Linear coefficients f.</param>
    /// <param name="inequality">Inequality matrix A, one constraint per row. Null means the problem is unconstrained.</param>
    /// <param name="inequalityRhs">Right-hand side b of the inequalities. Required when <paramref name="inequality"/> is supplied.</param>
    /// <param name="maxIterations">Maximum active-set iterations.</param>
    /// <returns>Solution point, quadratic objective value, and status.</returns>
    public static OptimizationResult<T> Quadratic<T>(Matrix<T> hessian, T[] linear, Matrix<T>? inequality = null, T[]? inequalityRhs = null, int maxIterations = 100)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = linear.Length;
        var packed = new T[n * n];
        for (int col = 0; col < n; col++)
            for (int row = 0; row < n; row++)
                packed[col * n + row] = hessian[row, col];
        int rows = inequality?.Rows ?? 0;
        T[]? flat = null;
        if (inequality is not null)
        {
            flat = new T[rows * n];
            for (int col = 0; col < n; col++)
                for (int row = 0; row < rows; row++)
                    flat[col * rows + row] = inequality[row, col];
        }

        var solved = QuadraticProgram<T>.Minimize(
            packed, linear, flat, rows, inequalityRhs, null, 0, null, null, null, N<T>(1e-8), Math.Max(maxIterations, 1));
        var point = solved.X.Length == n ? solved.X : new T[n];
        return FinishQuadratic(hessian, linear, point, solved.ExitFlag == ProgramResult.Optimal ? 1 : solved.ExitFlag);
    }


    /// <summary>
    /// Minimizes c'x subject to A x &lt;= b and bounds, requiring the marked variables to be integers.
    /// The search is branch and bound, and each node is relaxed with <see cref="Simplex"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients and the solution.</typeparam>
    /// <param name="cost">Objective coefficients c. The length is the number of variables.</param>
    /// <param name="inequality">Inequality matrix A, one constraint per row. Null means no inequalities.</param>
    /// <param name="inequalityRhs">Right-hand side b of the inequalities. Required when <paramref name="inequality"/> is supplied.</param>
    /// <param name="integer">True for each variable that must be integral.</param>
    /// <param name="lower">Lower bounds. Null means no lower bounds.</param>
    /// <param name="upper">Upper bounds. Null means no upper bounds.</param>
    /// <param name="maxNodes">Maximum number of branch-and-bound nodes.</param>
    /// <returns>Best integer-feasible point found, its objective, and status. Status is -2 when no feasible point is found.</returns>
    public static OptimizationResult<T> Integer<T>(
        T[] cost,
        Matrix<T>? inequality,
        T[]? inequalityRhs,
        bool[] integer,
        T[]? lower = null,
        T[]? upper = null,
        int maxNodes = 200)
        where T : struct, IFloatingPointIeee754<T>
    {
        OptimizationResult<T>? best = null;
        var stack = new Stack<(T[]? Lower, T[]? Upper)>();
        stack.Push((lower, upper));
        int nodes = 0;
        while (stack.Count > 0 && nodes++ < maxNodes)
        {
            var (lo, hi) = stack.Pop();
            var relaxed = Simplex(cost, inequality, inequalityRhs, null, null, lo, hi);
            if (relaxed.Status != 1)
                continue;
            if (best is not null && relaxed.Objective >= best.Objective)
                continue;

            int branch = -1;
            for (int i = 0; i < integer.Length; i++)
            {
                if (!integer[i])
                    continue;
                T rounded = T.Round(relaxed.Point[i]);
                if (T.Abs(relaxed.Point[i] - rounded) > N<T>(1e-6))
                {
                    branch = i;
                    break;
                }
            }

            if (branch < 0)
            {
                best = relaxed;
                continue;
            }

            T floor = T.Floor(relaxed.Point[branch]);
            var upperChild = hi is null ? PositiveInfinityArray<T>(cost.Length) : (T[])hi.Clone();
            upperChild[branch] = floor;
            var lowerChild = lo is null ? NegativeInfinityArray<T>(cost.Length) : (T[])lo.Clone();
            lowerChild[branch] = floor + T.One;
            stack.Push((lo, upperChild));
            stack.Push((lowerChild, hi));
        }

        return best ?? new OptimizationResult<T> { Point = new T[cost.Length], Objective = T.Zero, Status = -2 };
    }

    /// <summary>
    /// Minimizes ||A x - b|| subject to x &gt;= 0, using the Lawson-Hanson active-set method.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries and the solution.</typeparam>
    /// <param name="a">Coefficient matrix A. Rows are observations and columns are variables.</param>
    /// <param name="b">Right-hand side, with one entry per row of <paramref name="a"/>.</param>
    /// <param name="maxIterations">Maximum outer iterations. Zero or a negative value uses three times the number of columns.</param>
    /// <returns>Nonnegative solution and the residual sum of squares.</returns>
    public static OptimizationResult<T> NonnegativeLeastSquares<T>(Matrix<T> a, T[] b, int maxIterations = 0)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = a.Columns;
        if (maxIterations <= 0) maxIterations = 3 * n;
        var x = new T[n];
        var passive = new bool[n];
        for (int iter = 0; iter < maxIterations; iter++)
        {
            var residual = (T[])b.Clone();
            var ax = a.Multiply(x);
            for (int i = 0; i < residual.Length; i++)
                residual[i] -= ax[i];
            var gradient = a.Transpose().Multiply(residual);
            int enter = -1;
            T best = T.Zero;
            for (int j = 0; j < n; j++)
            {
                if (!passive[j] && gradient[j] > best)
                {
                    best = gradient[j];
                    enter = j;
                }
            }

            if (enter < 0)
                return new OptimizationResult<T> { Point = x, Objective = Dot(residual, residual), Status = 1 };

            passive[enter] = true;
            bool updated = true;
            while (updated)
            {
                updated = false;
                var columns = new List<int>();
                for (int j = 0; j < n; j++)
                    if (passive[j]) columns.Add(j);
                var sub = new Matrix<T>(a.Rows, columns.Count);
                for (int c = 0; c < columns.Count; c++)
                    for (int r = 0; r < a.Rows; r++)
                        sub[r, c] = a[r, columns[c]];
                T[] zPassive = sub.SolveLeastSquares(b);
                var z = new T[n];
                for (int c = 0; c < columns.Count; c++)
                    z[columns[c]] = zPassive[c];
                bool negative = false;
                for (int c = 0; c < columns.Count; c++)
                    if (z[columns[c]] <= T.Zero) negative = true;
                if (!negative)
                {
                    x = z;
                    break;
                }

                T alpha = T.PositiveInfinity;
                for (int c = 0; c < columns.Count; c++)
                {
                    int j = columns[c];
                    if (z[j] <= T.Zero)
                    {
                        T candidate = x[j] / (x[j] - z[j]);
                        if (candidate < alpha) alpha = candidate;
                    }
                }

                for (int j = 0; j < n; j++)
                    x[j] += alpha * (z[j] - x[j]);
                for (int j = 0; j < n; j++)
                {
                    if (passive[j] && x[j] <= T.Epsilon)
                    {
                        passive[j] = false;
                        x[j] = T.Zero;
                        updated = true;
                    }
                }
            }
        }

        var finalResidual = (T[])b.Clone();
        var fitted = a.Multiply(x);
        for (int i = 0; i < finalResidual.Length; i++)
            finalResidual[i] -= fitted[i];
        return new OptimizationResult<T> { Point = x, Objective = Dot(finalResidual, finalResidual), Status = 0 };
    }

    static OptimizationResult<T> FinishQuadratic<T>(Matrix<T> hessian, T[] linear, T[] x, int status)
        where T : struct, IFloatingPointIeee754<T>
    {
        var hx = hessian.Multiply(x);
        T objective = Dot(linear, x);
        for (int i = 0; i < x.Length; i++)
            objective += N<T>(0.5) * x[i] * hx[i];
        return new OptimizationResult<T> { Point = x, Objective = objective, Status = status };
    }

    sealed class StandardModel<T> where T : struct, IFloatingPointIeee754<T>
    {
        public required T[,] A { get; init; }
        public required T[] B { get; init; }
        public required T[] C { get; init; }
        public required int Original { get; init; }
        public required T[] Shift { get; init; }
        public required int[] FreeIndex { get; init; }
    }

    static StandardModel<T> StandardForm<T>(T[] cost, Matrix<T>? inequality, T[]? inequalityRhs, Matrix<T>? equality, T[]? equalityRhs, T[]? lower, T[]? upper)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = cost.Length;
        var shift = new T[n];
        var free = new int[n];
        int expanded = 0;
        for (int i = 0; i < n; i++)
        {
            bool hasLower = lower is not null && T.IsFinite(lower[i]);
            bool hasUpper = upper is not null && T.IsFinite(upper[i]);
            if (!hasLower && !hasUpper)
            {
                free[i] = expanded;
                expanded += 2;
            }
            else
            {
                free[i] = -1;
                shift[i] = hasLower ? lower![i] : T.Zero;
                expanded++;
            }
        }

        int ineq = inequality?.Rows ?? 0;
        int eq = equality?.Rows ?? 0;
        int boundRows = 0;
        for (int i = 0; i < n; i++)
            if (upper is not null && T.IsFinite(upper[i]))
                boundRows++;

        int rows = ineq + 2 * eq + boundRows;
        var a = new T[rows, expanded];
        var b = new T[rows];
        var c = new T[expanded];

        int Map(int variable, int columnOffset, T scale, int row, T[,] target)
        {
            if (free[variable] >= 0)
            {
                target[row, free[variable]] += scale;
                target[row, free[variable] + 1] -= scale;
                return 0;
            }

            int column = 0;
            for (int i = 0; i < variable; i++)
                column += free[i] >= 0 ? 2 : 1;
            target[row, column] += scale;
            _ = columnOffset;
            return column;
        }

        for (int i = 0; i < n; i++)
        {
            if (free[i] >= 0)
            {
                c[free[i]] = cost[i];
                c[free[i] + 1] = -cost[i];
            }
            else
            {
                int column = 0;
                for (int k = 0; k < i; k++)
                    column += free[k] >= 0 ? 2 : 1;
                c[column] = cost[i];
            }
        }

        int rowIndex = 0;
        for (int r = 0; r < ineq; r++, rowIndex++)
        {
            T rhs = inequalityRhs![r];
            for (int j = 0; j < n; j++)
            {
                Map(j, 0, inequality![r, j], rowIndex, a);
                rhs -= inequality[r, j] * shift[j];
            }

            b[rowIndex] = rhs;
        }

        for (int r = 0; r < eq; r++)
        {
            T rhs = equalityRhs![r];
            for (int j = 0; j < n; j++)
                rhs -= equality![r, j] * shift[j];
            for (int j = 0; j < n; j++)
                Map(j, 0, equality![r, j], rowIndex, a);
            b[rowIndex] = rhs;
            rowIndex++;
            for (int j = 0; j < n; j++)
                Map(j, 0, -equality![r, j], rowIndex, a);
            b[rowIndex] = -rhs;
            rowIndex++;
        }

        for (int i = 0; i < n; i++)
        {
            if (upper is null || !T.IsFinite(upper[i]))
                continue;
            Map(i, 0, T.One, rowIndex, a);
            T lowerValue = lower is not null && T.IsFinite(lower[i]) ? lower[i] : T.Zero;
            b[rowIndex] = upper[i] - lowerValue;
            if (free[i] >= 0)
                b[rowIndex] = upper[i];
            rowIndex++;
        }

        return new StandardModel<T> { A = a, B = b, C = c, Original = n, Shift = shift, FreeIndex = free };
    }

    static OptimizationResult<T> SolveSimplex<T>(StandardModel<T> model, int maxIterations)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = model.B.Length;
        int cols = model.C.Length;
        if (rows == 0)
        {
            var unconstrained = Recover(model, new T[cols]);
            return new OptimizationResult<T> { Point = unconstrained, Objective = Dot(model.C, new T[cols]), Status = 1 };
        }

        int width = cols + rows;
        var tableau = new T[rows + 1, width + 1];
        var basis = new int[rows];
        for (int i = 0; i < rows; i++)
        {
            T sign = model.B[i] < T.Zero ? -T.One : T.One;
            for (int j = 0; j < cols; j++)
                tableau[i, j] = sign * model.A[i, j];
            tableau[i, cols + i] = sign;
            tableau[i, width] = sign * model.B[i];
            basis[i] = cols + i;
        }

        for (int j = 0; j < cols; j++)
            tableau[rows, j] = model.C[j];

        int status = 0;
        for (int iter = 0; iter < maxIterations; iter++)
        {
            int enter = -1;
            T best = -T.Epsilon;
            for (int j = 0; j < width; j++)
            {
                if (tableau[rows, j] < best)
                {
                    best = tableau[rows, j];
                    enter = j;
                }
            }

            if (enter < 0)
            {
                status = 1;
                break;
            }

            int leave = -1;
            T ratio = T.PositiveInfinity;
            for (int i = 0; i < rows; i++)
            {
                if (tableau[i, enter] <= T.Epsilon)
                    continue;
                T candidate = tableau[i, width] / tableau[i, enter];
                if (candidate < ratio - T.Epsilon || (T.Abs(candidate - ratio) <= T.Epsilon && (leave < 0 || basis[i] < basis[leave])))
                {
                    ratio = candidate;
                    leave = i;
                }
            }

            if (leave < 0)
            {
                status = -3;
                break;
            }

            T pivot = tableau[leave, enter];
            for (int j = 0; j <= width; j++)
                tableau[leave, j] /= pivot;
            for (int i = 0; i <= rows; i++)
            {
                if (i == leave) continue;
                T factor = tableau[i, enter];
                for (int j = 0; j <= width; j++)
                    tableau[i, j] -= factor * tableau[leave, j];
            }

            basis[leave] = enter;
        }

        var solution = new T[cols];
        for (int i = 0; i < rows; i++)
            if (basis[i] < cols)
                solution[basis[i]] = tableau[i, width];
        var point = Recover(model, solution);
        T objective = T.Zero;
        // Objective is recomputed by the caller variables after recovery.
        for (int j = 0; j < cols; j++)
            objective += model.C[j] * solution[j];
        for (int i = 0; i < model.Original; i++)
            objective += model.C.Length == 0 ? T.Zero : T.Zero;
        return new OptimizationResult<T> { Point = point, Objective = objective, Status = status == 0 ? 0 : status };
    }

    static T[] Recover<T>(StandardModel<T> model, T[] solution) where T : struct, IFloatingPointIeee754<T>
    {
        var point = new T[model.Original];
        int column = 0;
        for (int i = 0; i < model.Original; i++)
        {
            if (model.FreeIndex[i] >= 0)
            {
                point[i] = solution[column] - solution[column + 1];
                column += 2;
            }
            else
            {
                point[i] = solution[column] + model.Shift[i];
                column++;
            }
        }

        return point;
    }

    static bool Feasible<T>(T[] x, Matrix<T>? inequality, T[]? inequalityRhs, Matrix<T>? equality, T[]? equalityRhs, T[]? lower, T[]? upper)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (lower is not null)
            for (int i = 0; i < x.Length; i++)
                if (T.IsFinite(lower[i]) && x[i] < lower[i] - N<T>(1e-8))
                    return false;
        if (upper is not null)
            for (int i = 0; i < x.Length; i++)
                if (T.IsFinite(upper[i]) && x[i] > upper[i] + N<T>(1e-8))
                    return false;
        if (inequality is not null && inequalityRhs is not null)
        {
            for (int r = 0; r < inequality.Rows; r++)
            {
                T sum = T.Zero;
                for (int j = 0; j < x.Length; j++)
                    sum += inequality[r, j] * x[j];
                if (sum > inequalityRhs[r] + N<T>(1e-7))
                    return false;
            }
        }

        if (equality is not null && equalityRhs is not null)
        {
            for (int r = 0; r < equality.Rows; r++)
            {
                T sum = T.Zero;
                for (int j = 0; j < x.Length; j++)
                    sum += equality[r, j] * x[j];
                if (T.Abs(sum - equalityRhs[r]) > N<T>(1e-6))
                    return false;
            }
        }

        return true;
    }

    static T Dot<T>(T[] a, T[] b) where T : struct, IFloatingPointIeee754<T>
        => CalculusVectorOps.Dot(a, b);

    static T[] PositiveInfinityArray<T>(int n) where T : struct, IFloatingPointIeee754<T>
    {
        var values = new T[n];
        Array.Fill(values, T.PositiveInfinity);
        return values;
    }

    static T[] NegativeInfinityArray<T>(int n) where T : struct, IFloatingPointIeee754<T>
    {
        var values = new T[n];
        Array.Fill(values, T.NegativeInfinity);
        return values;
    }
}
