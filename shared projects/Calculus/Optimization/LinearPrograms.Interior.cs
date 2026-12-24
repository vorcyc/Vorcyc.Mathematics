using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus.Optimization;

public static partial class LinearPrograms
{
    internal static OptimizationResult<T> SolveInterior<T>(
        T[] cost,
        Matrix<T>? inequality,
        T[]? inequalityRhs,
        Matrix<T>? equality,
        T[]? equalityRhs,
        T[]? lower,
        T[]? upper,
        int maxIterations)
        where T : struct, IFloatingPointIeee754<T>
    {
        int inequalityRows = inequality?.Rows ?? 0;
        int equalityRows = equality?.Rows ?? 0;
        T[]? inequalityFlat = Flatten(inequality);
        T[]? equalityFlat = Flatten(equality);
        var solved = LinearProgramInterior<T>.Minimize(
            cost, inequalityFlat, inequalityRows, inequalityRhs, equalityFlat, equalityRows, equalityRhs,
            lower, upper, T.CreateTruncating(1e-8), Math.Max(maxIterations, 1));
        if (solved.X.Length == 0)
            return Simplex(cost, inequality, inequalityRhs, equality, equalityRhs, lower, upper);
        return new OptimizationResult<T> { Point = solved.X, Objective = solved.Objective, Status = solved.ExitFlag };
    }

    static T[]? Flatten<T>(Matrix<T>? matrix) where T : struct, IFloatingPointIeee754<T>
    {
        if (matrix is null)
            return null;
        var flat = new T[matrix.Rows * matrix.Columns];
        for (int col = 0; col < matrix.Columns; col++)
            for (int row = 0; row < matrix.Rows; row++)
                flat[col * matrix.Rows + row] = matrix[row, col];
        return flat;
    }
}
/// <summary>Outcome of <c>linprog</c> or <c>quadprog</c>. An empty <c>X</c> means no finite point was returned.</summary>

internal static class ProgramResult
{
    public const int Optimal = 1;
    public const int IterationLimit = 0;
    public const int Infeasible = -2;
    public const int Unbounded = -3;
    public const int Nonconvex = -6;
}

/// <summary>Same point as <see cref="ProgramResult"/>, stored in the session real type.</summary>
internal readonly record struct ProgramResult<T>(T[] X, T Objective, int ExitFlag) where T : struct, IFloatingPointIeee754<T>;

/// <summary>Double entry used by <c>intlinprog</c> and <c>quadprog</c>.</summary>
/// <summary>
/// Linear program <c>min f'*x</c> subject to <c>A*x &lt;= b</c>, <c>Aeq*x = beq</c>, and bounds.
/// A missing bound is infinite. The factorization runs in <typeparamref name="T"/>,
/// so a Single session stays in <c>float</c> and a Double session stays in <c>double</c>.
/// Exit flags match <see cref="ProgramResult"/>.
/// </summary>
internal static class LinearProgramInterior<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private const int Free = 0;
    private const int Lower = 1;
    private const int UpperOnly = 2;
    private const int Both = 3;
    private const int Fixed = 4;
    private const int LinkSlack = 0;
    private const int LinkPlus = 1;
    private const int LinkMinus = 2;
    private const int LinkLower = 3;
    private const int LinkUpper = 4;

    public static ProgramResult<T> Minimize(
        T[] cost,
        T[]? inequality,
        int inequalityRows,
        T[]? inequalityRhs,
        T[]? equality,
        int equalityRows,
        T[]? equalityRhs,
        T[]? lower,
        T[]? upper,
        T tolerance,
        int maxIterations)
    {
        var n = cost.Length;
        if (n == 0)
            throw new ArgumentException("linprog requires a non-empty objective.");
        if (maxIterations < 1)
            throw new ArgumentException("linprog MaxIter must be positive.");
        var scale = Scale(cost, inequality, inequalityRhs, equality, equalityRhs, lower, upper);
        var cutoff = T.Max(tolerance, F(1e-10, 1e-4)) * (T.One + scale);
        var mode = new int[n];
        var anchor = new T[n];
        for (var i = 0; i < n; i++)
        {
            var lo = Bound(lower, i, T.NegativeInfinity);
            var hi = Bound(upper, i, T.PositiveInfinity);
            if (lo > hi + cutoff)
                return Fail(ProgramResult.Infeasible);
            var hasLo = !T.IsNegativeInfinity(lo);
            var hasHi = !T.IsPositiveInfinity(hi);
            if (hasLo && hasHi && T.Abs(hi - lo) <= cutoff)
            {
                mode[i] = Fixed;
                anchor[i] = lo;
            }
            else if (hasLo && hasHi)
            {
                mode[i] = Both;
                anchor[i] = lo;
            }
            else if (hasLo)
            {
                mode[i] = Lower;
                anchor[i] = lo;
            }
            else if (hasHi)
            {
                mode[i] = UpperOnly;
                anchor[i] = hi;
            }
        }

        if (inequalityRows == 0 && equalityRows == 0)
            return Box(cost, lower, upper, cutoff);

        var rows = inequalityRows + equalityRows;
        var rhs = new T[rows];
        if (inequalityRhs is not null)
            Array.Copy(inequalityRhs, rhs, inequalityRows);
        if (equalityRhs is not null)
            Array.Copy(equalityRhs, 0, rhs, inequalityRows, equalityRows);

        var columns = new List<List<(int Row, T Value)>>();
        var costs = new List<T>();
        var uppers = new List<T>();
        var source = new List<int>();
        var kind = new List<int>();
        var pairs = new List<(int Plus, int Minus)>();
        for (var i = 0; i < n; i++)
        {
            if (mode[i] == Fixed)
            {
                Shift(inequality, inequalityRows, equality, equalityRows, i, -anchor[i], rhs);
                continue;
            }

            if (mode[i] == Free)
            {
                var plus = columns.Count;
                Add(columns, costs, uppers, source, kind, Entries(inequality, inequalityRows, equality, equalityRows, i, T.One), cost[i], T.PositiveInfinity, i, LinkPlus);
                var minus = columns.Count;
                Add(columns, costs, uppers, source, kind, Entries(inequality, inequalityRows, equality, equalityRows, i, -T.One), -cost[i], T.PositiveInfinity, i, LinkMinus);
                pairs.Add((plus, minus));
                continue;
            }

            Shift(inequality, inequalityRows, equality, equalityRows, i, -anchor[i], rhs);
            if (mode[i] == UpperOnly)
            {
                Add(columns, costs, uppers, source, kind, Entries(inequality, inequalityRows, equality, equalityRows, i, -T.One), -cost[i], T.PositiveInfinity, i, LinkUpper);
                continue;
            }

            var cap = mode[i] == Both && upper is not null ? upper[i] - anchor[i] : T.PositiveInfinity;
            Add(columns, costs, uppers, source, kind, Entries(inequality, inequalityRows, equality, equalityRows, i, T.One), cost[i], cap, i, LinkLower);
        }

        for (var row = 0; row < inequalityRows; row++)
            Add(columns, costs, uppers, source, kind, [(row, T.One)], T.Zero, T.PositiveInfinity, -1, LinkSlack);

        Pack(columns, out var ptr, out var idx, out var val);
        var solved = LpInterior<T>.Solve(
            rows,
            ptr,
            idx,
            val,
            costs.ToArray(),
            rhs,
            uppers.ToArray(),
            pairs.ToArray(),
            tolerance,
            maxIterations,
            out var budgetTight);
        if (solved.X.Length != costs.Count)
            return solved.ExitFlag == ProgramResult.Optimal ? Fail(ProgramResult.IterationLimit) : solved;

        var x = Recover(n, mode, anchor, source, kind, solved.X);
        Clip(x, lower, upper, cutoff);
        var holds = Holds(
            x, inequality, inequalityRows, inequalityRhs, equality, equalityRows, equalityRhs, lower, upper, cutoff);
        var flag = solved.ExitFlag;
        if (budgetTight && flag == ProgramResult.IterationLimit && holds)
            flag = ProgramResult.Optimal;
        if (flag == ProgramResult.Optimal && !holds)
            throw new InvalidOperationException("linprog returned an infeasible point.");
        return new ProgramResult<T>(x, Dot(cost, x), flag);
    }

    private static void Add(
        List<List<(int Row, T Value)>> columns,
        List<T> costs,
        List<T> uppers,
        List<int> source,
        List<int> kind,
        List<(int Row, T Value)> entries,
        T cost,
        T upper,
        int origin,
        int link)
    {
        columns.Add(entries);
        costs.Add(cost);
        uppers.Add(upper);
        source.Add(origin);
        kind.Add(link);
    }

    private static List<(int Row, T Value)> Entries(
        T[]? inequality,
        int inequalityRows,
        T[]? equality,
        int equalityRows,
        int variable,
        T sign)
    {
        var entries = new List<(int Row, T Value)>();
        if (inequality is not null)
        {
            for (var row = 0; row < inequalityRows; row++)
            {
                var value = sign * inequality[variable * inequalityRows + row];
                if (value != T.Zero)
                    entries.Add((row, value));
            }
        }

        if (equality is not null)
        {
            for (var row = 0; row < equalityRows; row++)
            {
                var value = sign * equality[variable * equalityRows + row];
                if (value != T.Zero)
                    entries.Add((inequalityRows + row, value));
            }
        }

        return entries;
    }

    private static void Shift(
        T[]? inequality,
        int inequalityRows,
        T[]? equality,
        int equalityRows,
        int variable,
        T factor,
        T[] rhs)
    {
        if (factor == T.Zero)
            return;
        if (inequality is not null)
        {
            for (var row = 0; row < inequalityRows; row++)
                rhs[row] += factor * inequality[variable * inequalityRows + row];
        }

        if (equality is not null)
        {
            for (var row = 0; row < equalityRows; row++)
                rhs[inequalityRows + row] += factor * equality[variable * equalityRows + row];
        }
    }

    private static void Pack(
        List<List<(int Row, T Value)>> columns,
        out int[] ptr,
        out int[] idx,
        out T[] val)
    {
        var index = new List<int>();
        var value = new List<T>();
        ptr = new int[columns.Count + 1];
        for (var j = 0; j < columns.Count; j++)
        {
            ptr[j] = index.Count;
            var entries = columns[j];
            if (entries.Count == 0)
                continue;
            entries.Sort(static (a, b) => a.Row.CompareTo(b.Row));
            var row = -1;
            var sum = T.Zero;
            foreach (var entry in entries)
            {
                if (entry.Row != row)
                {
                    if (row >= 0 && sum != T.Zero)
                    {
                        index.Add(row);
                        value.Add(sum);
                    }

                    row = entry.Row;
                    sum = entry.Value;
                }
                else
                {
                    sum += entry.Value;
                }
            }

            if (row >= 0 && sum != T.Zero)
            {
                index.Add(row);
                value.Add(sum);
            }
        }

        ptr[columns.Count] = index.Count;
        idx = index.ToArray();
        val = value.ToArray();
    }

    private static T[] Recover(int n, int[] mode, T[] anchor, List<int> source, List<int> kind, T[] standard)
    {
        var x = new T[n];
        for (var i = 0; i < n; i++)
        {
            if (mode[i] != Free)
                x[i] = anchor[i];
        }

        for (var j = 0; j < kind.Count; j++)
        {
            var value = standard[j];
            var at = source[j];
            switch (kind[j])
            {
                case LinkPlus:
                    x[at] += value;
                    break;
                case LinkMinus:
                    x[at] -= value;
                    break;
                case LinkLower:
                    x[at] = anchor[at] + value;
                    break;
                case LinkUpper:
                    x[at] = anchor[at] - value;
                    break;
            }
        }

        return x;
    }

    private static void Clip(T[] x, T[]? lower, T[]? upper, T cutoff)
    {
        for (var i = 0; i < x.Length; i++)
        {
            var lo = Bound(lower, i, T.NegativeInfinity);
            var hi = Bound(upper, i, T.PositiveInfinity);
            if (x[i] < lo && lo - x[i] <= cutoff * (T.One + T.Abs(lo)))
                x[i] = lo;
            if (x[i] > hi && x[i] - hi <= cutoff * (T.One + T.Abs(hi)))
                x[i] = hi;
        }
    }

    private static bool Holds(
        T[] x,
        T[]? inequality,
        int inequalityRows,
        T[]? inequalityRhs,
        T[]? equality,
        int equalityRows,
        T[]? equalityRhs,
        T[]? lower,
        T[]? upper,
        T cutoff)
    {
        if (inequality is not null && inequalityRhs is not null)
        {
            for (var row = 0; row < inequalityRows; row++)
            {
                var value = T.Zero;
                for (var col = 0; col < x.Length; col++)
                    value += inequality[col * inequalityRows + row] * x[col];
                if (value > inequalityRhs[row] + cutoff * (T.One + T.Abs(inequalityRhs[row])))
                    return false;
            }
        }

        if (equality is not null && equalityRhs is not null)
        {
            for (var row = 0; row < equalityRows; row++)
            {
                var value = T.Zero;
                for (var col = 0; col < x.Length; col++)
                    value += equality[col * equalityRows + row] * x[col];
                if (T.Abs(value - equalityRhs[row]) > cutoff * (T.One + T.Abs(equalityRhs[row])))
                    return false;
            }
        }

        for (var i = 0; i < x.Length; i++)
        {
            var lo = Bound(lower, i, T.NegativeInfinity);
            var hi = Bound(upper, i, T.PositiveInfinity);
            if (x[i] < lo - cutoff || x[i] > hi + cutoff)
                return false;
        }

        return true;
    }

    private static ProgramResult<T> Box(T[] cost, T[]? lower, T[]? upper, T cutoff)
    {
        var x = new T[cost.Length];
        for (var i = 0; i < cost.Length; i++)
        {
            var lo = Bound(lower, i, T.NegativeInfinity);
            var hi = Bound(upper, i, T.PositiveInfinity);
            if (lo > hi + cutoff)
                return Fail(ProgramResult.Infeasible);
            if (cost[i] > cutoff)
            {
                if (T.IsNegativeInfinity(lo))
                    return Fail(ProgramResult.Unbounded);
                x[i] = lo;
            }
            else if (cost[i] < -cutoff)
            {
                if (T.IsPositiveInfinity(hi))
                    return Fail(ProgramResult.Unbounded);
                x[i] = hi;
            }
            else if (!T.IsNegativeInfinity(lo))
            {
                x[i] = lo;
            }
            else if (!T.IsPositiveInfinity(hi))
            {
                x[i] = hi;
            }
        }

        return new ProgramResult<T>(x, Dot(cost, x), ProgramResult.Optimal);
    }

    private static T Bound(T[]? bounds, int index, T missing)
        => bounds is null ? missing : bounds[index];

    private static T Dot(T[] left, T[] right)
    {
        var sum = T.Zero;
        var n = Math.Min(left.Length, right.Length);
        for (var i = 0; i < n; i++)
            sum += left[i] * right[i];
        return sum;
    }

    private static T Scale(
        T[] cost,
        T[]? inequality,
        T[]? inequalityRhs,
        T[]? equality,
        T[]? equalityRhs,
        T[]? lower,
        T[]? upper)
    {
        var scale = T.One;
        foreach (var value in cost)
            scale = T.Max(scale, T.Abs(value));
        Grow(inequality, ref scale);
        Grow(inequalityRhs, ref scale);
        Grow(equality, ref scale);
        Grow(equalityRhs, ref scale);
        GrowFinite(lower, ref scale);
        GrowFinite(upper, ref scale);
        return scale;
    }

    private static void Grow(T[]? values, ref T scale)
    {
        if (values is null)
            return;
        foreach (var value in values)
            scale = T.Max(scale, T.Abs(value));
    }

    private static void GrowFinite(T[]? values, ref T scale)
    {
        if (values is null)
            return;
        foreach (var value in values)
        {
            if (T.IsFinite(value))
                scale = T.Max(scale, T.Abs(value));
        }
    }

    private static ProgramResult<T> Fail(int flag) => new([], T.NaN, flag);

    private static T D(double value) => T.CreateSaturating(value);

    private static T F(double whenDouble, double whenSingle) =>
        T.CreateSaturating(typeof(T) == typeof(float) ? whenSingle : whenDouble);

}

/// <summary>
/// Primal-dual predictor-corrector for <c>min c'x</c> subject to <c>Ax = b</c> and <c>0 &lt;= x &lt;= u</c>.
/// An infinite upper bound is <c>T.PositiveInfinity</c>. Bounds stay on the variables, so each
/// Newton step factors a matrix the size of the equality system.
/// </summary>
internal static class LpInterior<T>
    where T : struct, IFloatingPointIeee754<T>
{
    internal static ProgramResult<T> Solve(
        int rows,
        int[] colPtr,
        int[] rowIdx,
        T[] values,
        T[] cost,
        T[] rhs,
        T[] upper,
        (int Plus, int Minus)[] pairs,
        T tolerance,
        int maxIterations,
        out bool budgetTight)
    {
        budgetTight = false;
        var problem = new Problem(rows, cost.Length, colPtr, rowIdx, values, cost, rhs, upper, pairs);
        if (!problem.Equilibrate())
            return Fail(ProgramResult.Infeasible);
        if (problem.Rows == 0)
            return problem.Unscale(problem.BoundsOnly(tolerance));

        var cap = typeof(T) == typeof(float) ? 500 : 200;
        var limit = Math.Min(Math.Max(maxIterations, 1), cap);
        var tol = T.Max(tolerance, F(1e-9, 1e-5));
        var phase1 = problem.Augment();
        var start = phase1.Run(phase1.Start(), limit, tol, feasibility: true);
        if (start.ExitFlag == ProgramResult.Infeasible || start.X.Length != phase1.Cols)
            return Fail(start.ExitFlag == ProgramResult.Optimal ? ProgramResult.IterationLimit : start.ExitFlag);

        var x = new T[problem.Cols];
        Array.Copy(start.X, x, problem.Cols);
        if (!problem.HasCost())
            return problem.Unscale(new ProgramResult<T>(x, T.NaN, ProgramResult.Optimal));

        problem.Clamp(x);
        var solved = problem.Run(x, limit, tol, feasibility: false);
        if (solved.ExitFlag == ProgramResult.Infeasible || solved.ExitFlag == ProgramResult.Unbounded || solved.X.Length == 0)
            return Fail(solved.ExitFlag);
        budgetTight = problem.BudgetTight;
        return problem.Unscale(solved);
    }

    private static ProgramResult<T> Fail(int flag) => new([], T.NaN, flag);

    private sealed class Problem
    {
        public int Rows;
        public int Cols;
        public int[] Ptr;
        public int[] Idx;
        public T[] Val;
        public T[] Cost;
        public T[] Rhs;
        public T[] Upper;
        public T[] ColScale;
        public (int Plus, int Minus)[] Pairs;
        public int Structural;
        public bool Phase1;
        public bool BudgetTight;

        public Problem(
            int rows,
            int cols,
            int[] ptr,
            int[] idx,
            T[] val,
            T[] cost,
            T[] rhs,
            T[] upper,
            (int Plus, int Minus)[] pairs)
        {
            Rows = rows;
            Cols = cols;
            Ptr = ptr;
            Idx = idx;
            Val = val;
            Cost = (T[])cost.Clone();
            Rhs = (T[])rhs.Clone();
            Upper = (T[])upper.Clone();
            ColScale = new T[cols];
            Array.Fill(ColScale, T.One);
            Pairs = pairs;
            Structural = cols;
        }

        private Problem()
        {
            Ptr = [];
            Idx = [];
            Val = [];
            Cost = [];
            Rhs = [];
            Upper = [];
            ColScale = [];
            Pairs = [];
        }

        public bool HasCost()
        {
            for (var j = 0; j < Cols; j++)
            {
                if (Cost[j] != T.Zero)
                    return true;
            }

            return false;
        }

        public ProgramResult<T> BoundsOnly(T tolerance)
        {
            var x = new T[Cols];
            var tol = T.Max(tolerance, F(1e-12, 1e-6));
            for (var j = 0; j < Cols; j++)
            {
                if (Cost[j] > tol)
                    continue;
                if (Cost[j] < -tol)
                {
                    if (!T.IsFinite(Upper[j]))
                        return Fail(ProgramResult.Unbounded);
                    x[j] = Upper[j];
                }
            }

            return new ProgramResult<T>(x, T.NaN, ProgramResult.Optimal);
        }

        public ProgramResult<T> Unscale(ProgramResult<T> result)
        {
            if (result.X.Length == 0)
                return result;
            var x = result.X;
            var n = Math.Min(x.Length, ColScale.Length);
            for (var j = 0; j < n; j++)
                x[j] *= ColScale[j];
            return result;
        }

        public bool Equilibrate()
        {
            if (Rows == 0)
                return true;
            var rowScale = new T[Rows];
            var largestA = new T[Rows];
            for (var j = 0; j < Cols; j++)
            {
                for (var p = Ptr[j]; p < Ptr[j + 1]; p++)
                    largestA[Idx[p]] = T.Max(largestA[Idx[p]], T.Abs(Val[p]));
            }

            for (var row = 0; row < Rows; row++)
            {
                if (largestA[row] < F(1e-14, 1e-8) && T.Abs(Rhs[row]) > F(1e-8, 1e-7))
                    return false;
                var scale = T.Max(largestA[row], T.Abs(Rhs[row]));
                rowScale[row] = scale < F(1e-14, 1e-8) ? T.One : scale;
                Rhs[row] /= rowScale[row];
            }

            for (var j = 0; j < Cols; j++)
            {
                for (var p = Ptr[j]; p < Ptr[j + 1]; p++)
                    Val[p] /= rowScale[Idx[p]];
            }

            for (var j = 0; j < Cols; j++)
            {
                var largest = T.Zero;
                for (var p = Ptr[j]; p < Ptr[j + 1]; p++)
                    largest = T.Max(largest, T.Abs(Val[p]));
                var column = largest < F(1e-14, 1e-8) ? T.One : T.One / largest;
                ColScale[j] = column;
                Cost[j] *= column;
                if (T.IsFinite(Upper[j]))
                    Upper[j] /= column;
                for (var p = Ptr[j]; p < Ptr[j + 1]; p++)
                    Val[p] *= column;
            }

            var costScale = T.Zero;
            for (var j = 0; j < Cols; j++)
                costScale = T.Max(costScale, T.Abs(Cost[j]));
            if (costScale > T.Zero)
            {
                for (var j = 0; j < Cols; j++)
                    Cost[j] /= costScale;
            }

            return true;
        }

        public Problem Augment()
        {
            var extra = Rows * 2;
            var cols = Cols + extra;
            var structuralNnz = Ptr[Cols];
            var nnz = structuralNnz + extra;
            var ptr = new int[cols + 1];
            var idx = new int[nnz];
            var val = new T[nnz];
            Array.Copy(Ptr, ptr, Cols + 1);
            Array.Copy(Idx, idx, structuralNnz);
            Array.Copy(Val, val, structuralNnz);
            var at = structuralNnz;
            for (var row = 0; row < Rows; row++)
            {
                ptr[Cols + row] = at;
                idx[at] = row;
                val[at] = T.One;
                at++;
            }

            for (var row = 0; row < Rows; row++)
            {
                ptr[Cols + Rows + row] = at;
                idx[at] = row;
                val[at] = -T.One;
                at++;
            }

            ptr[cols] = at;
            var cost = new T[cols];
            var up = new T[cols];
            Array.Copy(Upper, up, Cols);
            for (var j = Cols; j < cols; j++)
            {
                cost[j] = T.One;
                up[j] = T.PositiveInfinity;
            }

            return new Problem
            {
                Rows = Rows,
                Cols = cols,
                Ptr = ptr,
                Idx = idx,
                Val = val,
                Cost = cost,
                Rhs = (T[])Rhs.Clone(),
                Upper = up,
                ColScale = new T[cols],
                Pairs = Pairs,
                Structural = Cols,
                Phase1 = true,
            };
        }

        public T[] Start()
        {
            var x = new T[Cols];
            for (var j = 0; j < Structural; j++)
                x[j] = Interior(Upper[j]);
            var image = new T[Rows];
            Multiply(x, image);
            for (var row = 0; row < Rows; row++)
            {
                var residual = Rhs[row] - image[row];
                x[Structural + row] = T.Max(residual, T.Zero) + F(1e-8, 1e-7);
                x[Structural + Rows + row] = T.Max(-residual, T.Zero) + F(1e-8, 1e-7);
            }

            return x;
        }

        public void Clamp(T[] x)
        {
            for (var j = 0; j < x.Length && j < Cols; j++)
            {
                if (T.IsFinite(Upper[j]))
                {
                    var cap = Upper[j];
                    x[j] = cap <= F(2e-8, 2e-7) ? cap * D(0.5) : Clip(x[j], F(1e-8, 1e-7), cap - F(1e-8, 1e-7));
                }
                else if (x[j] < F(1e-8, 1e-7))
                {
                    x[j] = F(1e-8, 1e-7);
                }
            }
        }

        public ProgramResult<T> Run(T[] x, int limit, T tolerance, bool feasibility)
        {
            var z = new T[Cols];
            var w = new T[Cols];
            var lam = new T[Rows];
            Array.Fill(z, T.One);
            for (var j = 0; j < Cols; j++)
                w[j] = T.IsFinite(Upper[j]) ? T.One : T.Zero;
            var dx = new T[Cols];
            var dz = new T[Cols];
            var dw = new T[Cols];
            var dlam = new T[Rows];
            var g = new T[Cols];
            var theta = new T[Cols];
            var tx = new T[Cols];
            var tw = new T[Cols];
            var rp = new T[Rows];
            var aty = new T[Cols];
            var weighted = new T[Rows];
            var atd = new T[Cols];
            var system = new T[Rows];
            var normal = new T[Math.Max(Rows * Rows, 1)];
            var factor = new T[Math.Max(Rows * Rows, 1)];
            var stalls = 0;
            for (var iter = 0; iter < limit; iter++)
            {
                Multiply(x, rp);
                for (var row = 0; row < Rows; row++)
                    rp[row] = Rhs[row] - rp[row];
                MultiplyTranspose(lam, aty);
                var primal = Inf(rp, Rows) / (T.One + Inf(Rhs, Rows));
                var dual = DualInf(aty, z, w) / (T.One + Inf(Cost, Cols));
                var mu = Complement(x, z, w, out var terms);
                var gap = mu / (T.One + T.Abs(Dot(Cost, x)));
                var structural = StructuralResidual(x);
                if (feasibility && structural <= tolerance && Inside(x, tolerance))
                    return new ProgramResult<T>((T[])x.Clone(), T.NaN, ProgramResult.Optimal);
                if (primal <= tolerance && dual <= tolerance && gap <= tolerance)
                {
                    // A real infeasibility leaves a residual of order 1. Roundoff at a feasible center is far smaller.
                    if (feasibility && structural > F(1e-5, 1e-4))
                        return Fail(ProgramResult.Infeasible);
                    return new ProgramResult<T>((T[])x.Clone(), T.NaN, ProgramResult.Optimal);
                }

                if (!Newton(x, z, w, lam, aty, theta, g, tx, tw, dx, dz, dw, dlam, rp, weighted, atd, system, normal, factor, corrector: false))
                {
                    if (++stalls >= 8)
                        break;
                    continue;
                }

                if (!feasibility && UnboundedRay(x, dx, rp, tolerance))
                    return Fail(ProgramResult.Unbounded);
                var (primalStep, dualStep) = Lengths(x, z, w, dx, dz, dw);
                var muAff = Predicted(x, z, w, dx, dz, dw, primalStep, dualStep, terms);
                var ratio = mu <= T.Zero ? T.Zero : Clip(muAff / mu, T.Zero, T.One);
                var sigma = ratio * ratio * ratio;
                for (var j = 0; j < Cols; j++)
                {
                    tx[j] = sigma * mu - dx[j] * dz[j];
                    tw[j] = T.IsFinite(Upper[j]) ? sigma * mu + dx[j] * dw[j] : T.Zero;
                }

                if (!Newton(x, z, w, lam, aty, theta, g, tx, tw, dx, dz, dw, dlam, rp, weighted, atd, system, normal, factor, corrector: true))
                {
                    if (++stalls >= 8)
                        break;
                    continue;
                }

                if (!feasibility && UnboundedRay(x, dx, rp, tolerance))
                    return Fail(ProgramResult.Unbounded);
                (primalStep, dualStep) = Lengths(x, z, w, dx, dz, dw);
                var fraction = mu < D(1e-4) ? D(0.9995) : D(0.99);
                // Full steps amplify roundoff on large float systems. A shorter step stays on the central path.
                if (typeof(T) == typeof(float))
                    fraction = T.Min(fraction, D(0.5));
                primalStep *= fraction;
                dualStep *= fraction;
                var moved = primalStep * Inf(dx, Cols);
                var dualMoved = dualStep * Inf(dz, Cols);
                if (moved < F(1e-14, 1e-7) && dualMoved < F(1e-14, 1e-7))
                {
                    if (++stalls >= 8)
                        break;
                    continue;
                }

                stalls = 0;
                for (var j = 0; j < Cols; j++)
                {
                    x[j] += primalStep * dx[j];
                    z[j] += dualStep * dz[j];
                    w[j] += dualStep * dw[j];
                    if (x[j] < F(1e-16, 1e-20))
                        x[j] = F(1e-16, 1e-20);
                    if (z[j] < F(1e-16, 1e-20))
                        z[j] = F(1e-16, 1e-20);
                    if (!T.IsFinite(Upper[j]))
                        continue;
                    if (x[j] > Upper[j] - F(1e-16, 1e-20))
                        x[j] = T.Max(F(1e-16, 1e-20), Upper[j] - F(1e-16, 1e-20));
                    if (w[j] < F(1e-16, 1e-20))
                        w[j] = F(1e-16, 1e-20);
                }

                for (var row = 0; row < Rows; row++)
                    lam[row] += dualStep * dlam[row];
                Compress(x, z);
                if (!T.IsFinite(Inf(x, Cols)) || !T.IsFinite(Inf(z, Cols)))
                    break;
            }

            if (feasibility && StructuralResidual(x) <= T.Max(tolerance * D(100), F(1e-6, 1e-5)) && Inside(x, F(1e-6, 1e-5)))
                return new ProgramResult<T>((T[])x.Clone(), T.NaN, ProgramResult.Optimal);
            if (!feasibility && typeof(T) == typeof(float))
            {
                // Float keeps a small scaled residual after complementarity is already tight.
                Multiply(x, rp);
                for (var row = 0; row < Rows; row++)
                    rp[row] = Rhs[row] - rp[row];
                var endPrimal = Inf(rp, Rows) / (T.One + Inf(Rhs, Rows));
                var endMu = Complement(x, z, w, out _);
                if (endMu <= D(1e-4) && endPrimal <= D(0.1))
                    return new ProgramResult<T>((T[])x.Clone(), T.NaN, ProgramResult.Optimal);
            }

            if (!feasibility)
                NoteBudget(x, z, w, lam, rp, aty, tolerance);

            return new ProgramResult<T>(feasibility ? [] : (T[])x.Clone(), T.NaN, ProgramResult.IterationLimit);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private void NoteBudget(T[] x, T[] z, T[] w, T[] lam, T[] rp, T[] aty, T tolerance)
        {
            // Complementarity is already at the requested tolerance. A short step can leave
            // the equality residual just above it. The caller accepts this point when the
            // recovered solution still meets the original constraints.
            Multiply(x, rp);
            for (var row = 0; row < Rows; row++)
                rp[row] = Rhs[row] - rp[row];
            MultiplyTranspose(lam, aty);
            var endPrimal = Inf(rp, Rows) / (T.One + Inf(Rhs, Rows));
            var endDual = DualInf(aty, z, w) / (T.One + Inf(Cost, Cols));
            var endGap = Complement(x, z, w, out _) / (T.One + T.Abs(Dot(Cost, x)));
            var inside = Inside(x, tolerance);
            if (endDual <= tolerance && endGap <= tolerance && endPrimal <= D(1e-4) && inside)
                BudgetTight = true;
            // A bound pinned by an equality leaves the multiplier a little off while the
            // primal point and the complementarity gap are already at the requested tolerance.
            else if (endPrimal <= tolerance && endGap <= tolerance && endDual <= D(1e-2) && inside)
                BudgetTight = true;
        }

        private bool Newton(
            T[] x,
            T[] z,
            T[] w,
            T[] lam,
            T[] aty,
            T[] theta,
            T[] g,
            T[] tx,
            T[] tw,
            T[] dx,
            T[] dz,
            T[] dw,
            T[] dlam,
            T[] rp,
            T[] weighted,
            T[] atd,
            T[] system,
            T[] normal,
            T[] factor,
            bool corrector)
        {
            MultiplyTranspose(lam, aty);
            Array.Clear(normal);
            Array.Clear(weighted);
            for (var j = 0; j < Cols; j++)
            {
                var xj = T.Max(x[j], F(1e-16, 1e-20));
                var zj = T.Max(z[j], F(1e-16, 1e-20));
                var inv = zj / xj;
                var slack = T.Zero;
                if (T.IsFinite(Upper[j]))
                {
                    slack = T.Max(Upper[j] - x[j], F(1e-16, 1e-20));
                    inv += T.Max(w[j], F(1e-16, 1e-20)) / slack;
                }

                if (Phase1 && j < Structural)
                    inv += F(1e-8, 1e-7);
                inv = Clip(inv, F(1e-16, 1e-20), D(1e16));
                theta[j] = T.One / inv;
                var added = T.Zero;
                if (corrector)
                {
                    added = tx[j] / xj;
                    if (slack > T.Zero)
                        added -= tw[j] / slack;
                }

                g[j] = Cost[j] - aty[j] - added;
                var scale = theta[j] * g[j];
                for (var p = Ptr[j]; p < Ptr[j + 1]; p++)
                    weighted[Idx[p]] += Val[p] * scale;
                for (var p = Ptr[j]; p < Ptr[j + 1]; p++)
                {
                    var row = Idx[p];
                    var left = theta[j] * Val[p];
                    for (var q = Ptr[j]; q < Ptr[j + 1]; q++)
                        normal[Idx[q] * Rows + row] += left * Val[q];
                }
            }

            for (var row = 0; row < Rows; row++)
                system[row] = rp[row] + weighted[row];
            if (!Factor(normal, factor, system, dlam))
                return false;
            MultiplyTranspose(dlam, atd);
            for (var j = 0; j < Cols; j++)
            {
                var xj = T.Max(x[j], F(1e-16, 1e-20));
                var zj = T.Max(z[j], F(1e-16, 1e-20));
                dx[j] = theta[j] * (atd[j] - g[j]);
                dz[j] = -zj - zj / xj * dx[j] + (corrector ? tx[j] / xj : T.Zero);
                if (!T.IsFinite(Upper[j]))
                {
                    dw[j] = T.Zero;
                    continue;
                }

                var slack = T.Max(Upper[j] - x[j], F(1e-16, 1e-20));
                var wj = T.Max(w[j], F(1e-16, 1e-20));
                dw[j] = -wj + wj / slack * dx[j] + (corrector ? tw[j] / slack : T.Zero);
            }

            return true;
        }

        private T StructuralResidual(T[] x)
        {
            var image = new T[Rows];
            var n = Math.Min(Structural, x.Length);
            for (var j = 0; j < n; j++)
            {
                var xj = x[j];
                for (var p = Ptr[j]; p < Ptr[j + 1]; p++)
                    image[Idx[p]] += Val[p] * xj;
            }

            var worst = T.Zero;
            for (var row = 0; row < Rows; row++)
                worst = T.Max(worst, T.Abs(Rhs[row] - image[row]));
            return worst / (T.One + Inf(Rhs, Rows));
        }

        private bool Inside(T[] x, T tolerance)
        {
            var n = Math.Min(Structural, x.Length);
            for (var j = 0; j < n; j++)
            {
                if (x[j] < -tolerance)
                    return false;
                if (T.IsFinite(Upper[j]) && x[j] > Upper[j] + tolerance * (T.One + T.Abs(Upper[j])))
                    return false;
            }

            return true;
        }

        private bool UnboundedRay(T[] x, T[] dx, T[] rp, T tolerance)
        {
            if (Inf(rp, Rows) / (T.One + Inf(Rhs, Rows)) > F(1e-6, 1e-5))
                return false;
            var slope = Dot(Cost, dx);
            if (slope >= -tolerance * (T.One + T.Abs(Dot(Cost, x))))
                return false;
            for (var j = 0; j < Cols; j++)
            {
                var scale = T.One + T.Abs(x[j]);
                if (dx[j] < -F(1e-8, 1e-6) * scale)
                    return false;
                if (T.IsFinite(Upper[j]) && dx[j] > F(1e-8, 1e-6) * scale)
                    return false;
            }

            // A stalled Newton step is a tiny direction. A recession direction stays large after scaling.
            return Inf(dx, Cols) > D(1e-3) * (T.One + Inf(x, Cols));
        }

        private void Compress(T[] x, T[] z)
        {
            foreach (var (plus, minus) in Pairs)
            {
                if ((uint)plus >= (uint)x.Length || (uint)minus >= (uint)x.Length)
                    continue;
                var low = T.Min(x[plus], x[minus]);
                var keep = D(1e-4) * (T.One + T.Abs(x[plus] - x[minus]));
                if (low <= D(10) || low <= keep)
                    continue;
                // Assign the floor. Subtracting it from a large value is a no-op in float and zeroes the variable.
                if (x[plus] <= x[minus])
                {
                    var next = x[minus] - x[plus] + keep;
                    x[minus] = next > keep ? next : keep;
                    x[plus] = keep;
                }
                else
                {
                    var next = x[plus] - x[minus] + keep;
                    x[plus] = next > keep ? next : keep;
                    x[minus] = keep;
                }

                z[plus] = T.Max(z[plus], F(1e-8, 1e-7));
                z[minus] = T.Max(z[minus], F(1e-8, 1e-7));
            }

            if (!Phase1)
                return;
            for (var row = 0; row < Rows; row++)
            {
                var positive = Structural + row;
                var negative = Structural + Rows + row;
                var keep = F(1e-10, 1e-8);
                var low = T.Min(x[positive], x[negative]);
                if (low <= keep)
                    continue;
                if (x[positive] <= x[negative])
                {
                    var next = x[negative] - x[positive] + keep;
                    x[negative] = next > keep ? next : keep;
                    x[positive] = keep;
                }
                else
                {
                    var next = x[positive] - x[negative] + keep;
                    x[positive] = next > keep ? next : keep;
                    x[negative] = keep;
                }
            }
        }

        private void Multiply(T[] x, T[] y)
        {
            Array.Clear(y);
            for (var j = 0; j < Cols; j++)
            {
                var xj = x[j];
                if (xj == T.Zero)
                    continue;
                for (var p = Ptr[j]; p < Ptr[j + 1]; p++)
                    y[Idx[p]] += Val[p] * xj;
            }
        }

        private void MultiplyTranspose(T[] lam, T[] y)
        {
            for (var j = 0; j < Cols; j++)
            {
                var sum = T.Zero;
                for (var p = Ptr[j]; p < Ptr[j + 1]; p++)
                    sum += Val[p] * lam[Idx[p]];
                y[j] = sum;
            }
        }

        private T DualInf(T[] aty, T[] z, T[] w)
        {
            var worst = T.Zero;
            for (var j = 0; j < Cols; j++)
                worst = T.Max(worst, T.Abs(Cost[j] - aty[j] - z[j] + w[j]));
            return worst;
        }

        private T Complement(T[] x, T[] z, T[] w, out int terms)
        {
            var sum = T.Zero;
            terms = 0;
            for (var j = 0; j < Cols; j++)
            {
                sum += x[j] * z[j];
                terms++;
                if (!T.IsFinite(Upper[j]))
                    continue;
                sum += (Upper[j] - x[j]) * w[j];
                terms++;
            }

            return terms == 0 ? T.Zero : sum / T.CreateChecked(terms);
        }

        private T Predicted(
            T[] x,
            T[] z,
            T[] w,
            T[] dx,
            T[] dz,
            T[] dw,
            T primalStep,
            T dualStep,
            int terms)
        {
            var sum = T.Zero;
            for (var j = 0; j < Cols; j++)
            {
                var x1 = T.Max(x[j] + primalStep * dx[j], T.Zero);
                var z1 = T.Max(z[j] + dualStep * dz[j], T.Zero);
                sum += x1 * z1;
                if (!T.IsFinite(Upper[j]))
                    continue;
                var slack = T.Max(Upper[j] - x1, T.Zero);
                var w1 = T.Max(w[j] + dualStep * dw[j], T.Zero);
                sum += slack * w1;
            }

            return sum / T.CreateChecked(Math.Max(terms, 1));
        }

        private (T Primal, T Dual) Lengths(T[] x, T[] z, T[] w, T[] dx, T[] dz, T[] dw)
        {
            var primal = T.One;
            var dual = T.One;
            for (var j = 0; j < Cols; j++)
            {
                if (dx[j] < T.Zero)
                    primal = T.Min(primal, -x[j] / dx[j]);
                if (T.IsFinite(Upper[j]) && dx[j] > T.Zero)
                    primal = T.Min(primal, (Upper[j] - x[j]) / dx[j]);
                if (dz[j] < T.Zero)
                    dual = T.Min(dual, -z[j] / dz[j]);
                if (dw[j] < T.Zero && w[j] > T.Zero)
                    dual = T.Min(dual, -w[j] / dw[j]);
            }

            if (primal < T.Zero || !T.IsFinite(primal))
                primal = T.Zero;
            if (dual < T.Zero || !T.IsFinite(dual))
                dual = T.Zero;
            return (primal, dual);
        }

        private bool Factor(T[] normal, T[] factor, T[] rhs, T[] solution)
        {
            var n = solution.Length;
            if (n == 0)
                return true;
            var diag = new T[n];
            for (var attempt = 0; attempt < 2; attempt++)
            {
                Array.Copy(normal, factor, n * n);
                if (attempt == 1)
                {
                    var shift = F(1e-8, 1e-7) * (T.One + Inf(diag, n));
                    for (var i = 0; i < n; i++)
                        factor[i * n + i] += shift;
                }
                else
                {
                    for (var i = 0; i < n; i++)
                        diag[i] = factor[i * n + i];
                }

                if (!Cholesky(factor, n, diag))
                    continue;
                SolveFactor(factor, n, rhs, solution);
                return true;
            }

            return false;
        }

        private static bool Cholesky(T[] a, int n, T[] originalDiag)
        {
            return CholeskyScalar(a, n, originalDiag);
        }

        private static bool CholeskyScalar(T[] a, int n, T[] originalDiag)
        {
            for (var j = 0; j < n; j++)
            {
                var column = j * n;
                for (var k = 0; k < j; k++)
                {
                    var lik = a[k * n + j];
                    if (lik == T.Zero)
                        continue;
                    for (var i = j; i < n; i++)
                        a[column + i] -= lik * a[k * n + i];
                }

                var pivot = a[column + j];
                var floor = F(1e-14, 1e-8) * (T.One + T.Abs(originalDiag[j]));
                if (pivot < floor)
                    pivot = floor;
                if (!(pivot > T.Zero) || !T.IsFinite(pivot))
                    return false;
                var root = T.Sqrt(pivot);
                a[column + j] = root;
                var inv = T.One / root;
                for (var i = j + 1; i < n; i++)
                    a[column + i] *= inv;
            }

            return true;
        }

        private static void SolveFactor(T[] a, int n, T[] rhs, T[] solution)
        {
            for (var i = 0; i < n; i++)
            {
                var sum = rhs[i];
                for (var j = 0; j < i; j++)
                    sum -= a[j * n + i] * solution[j];
                solution[i] = sum / a[i * n + i];
            }

            for (var i = n - 1; i >= 0; i--)
            {
                var sum = solution[i];
                for (var j = i + 1; j < n; j++)
                    sum -= a[i * n + j] * solution[j];
                solution[i] = sum / a[i * n + i];
            }
        }

        private static T Interior(T upper)
        {
            if (!T.IsFinite(upper))
                return T.One;
            if (upper <= F(1e-8, 1e-7))
                return upper * D(0.5);
            return T.Min(T.One, D(0.5) * upper);
        }

        private static T Dot(T[] left, T[] right)
        {
            var sum = T.Zero;
            var n = Math.Min(left.Length, right.Length);
            for (var i = 0; i < n; i++)
                sum += left[i] * right[i];
            return sum;
        }

        private static T Inf(T[] values, int count)
        {
            var worst = T.Zero;
            var n = Math.Min(count, values.Length);
            for (var i = 0; i < n; i++)
            {
                var magnitude = T.Abs(values[i]);
                if (magnitude > worst)
                    worst = magnitude;
            }

            return worst;
        }
    }

    private static T D(double value) => T.CreateSaturating(value);

    private static T F(double whenDouble, double whenSingle) =>
        T.CreateSaturating(typeof(T) == typeof(float) ? whenSingle : whenDouble);

    private static T Clip(T value, T lo, T hi) => value < lo ? lo : value > hi ? hi : value;

}

