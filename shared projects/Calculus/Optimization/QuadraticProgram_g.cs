using System.Numerics;
namespace Vorcyc.Mathematics.Calculus.Optimization;

/// <summary>
/// Convex quadratic program <c>min T.CreateTruncating(0.5)*x'*H*x + f'*x</c> with linear inequalities, equalities, and bounds.
/// The solver is a primal active set. A negative curvature direction returns exit flag -6.
/// </summary>
internal static class QuadraticProgram<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly record struct Con(T[] Coef, T Rhs, bool Equality);

    public static ProgramResult<T> Minimize(
        T[] hessian,
        T[] linear,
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
        var n = linear.Length;
        if (n == 0 || hessian.Length < (long)n * n)
            throw new ArgumentException("quadprog requires a square H and a matching f.");
        if (maxIterations < 1)
            throw new ArgumentException("quadprog MaxIter must be positive.");
        var h = Symmetrize(hessian, n);
        var scale = T.CreateTruncating(1.0);
        for (var i = 0; i < h.Length; i++)
            scale = T.Max(scale, T.Abs(h[i]));
        for (var i = 0; i < n; i++)
            scale = T.Max(scale, T.Abs(linear[i]));
        var cutoff = T.Max(tolerance, T.CreateTruncating(1e-9)) * (T.One + scale);
        var cons = new List<Con>();
        AddRows(cons, inequality, inequalityRows, inequalityRhs, n, false);
        AddRows(cons, equality, equalityRows, equalityRhs, n, true);
        for (var i = 0; i < n; i++)
        {
            var lo = lower is null ? T.NegativeInfinity : lower[i];
            var hi = upper is null ? T.PositiveInfinity : upper[i];
            if (lo > hi + cutoff)
                return new ProgramResult<T>([], T.NaN, ProgramResult.Infeasible);
            if (T.IsFinite(lo) && T.IsFinite(hi) && T.Abs(hi - lo) <= cutoff)
            {
                cons.Add(new Con(Unit(n, i, T.One), lo, true));
                continue;
            }

            if (T.IsFinite(lo))
                cons.Add(new Con(Unit(n, i, -T.One), -lo, false));
            if (T.IsFinite(hi))
                cons.Add(new Con(Unit(n, i, T.One), hi, false));
        }

        T[] x;
        if (cons.Count == 0)
        {
            x = new T[n];
        }
        else
        {
            var start = LinearProgramInterior<T>.Minimize(
                new T[n],
                inequality,
                inequalityRows,
                inequalityRhs,
                equality,
                equalityRows,
                equalityRhs,
                lower,
                upper,
                tolerance,
                Math.Max(maxIterations, 20 * (n + cons.Count)));
            if (start.ExitFlag != ProgramResult.Optimal || start.X.Length != n)
            {
                return start.X.Length == n
                    ? new ProgramResult<T>(start.X, Objective(h, linear, start.X), start.ExitFlag)
                    : new ProgramResult<T>([], T.NaN, start.ExitFlag);
            }

            x = start.X;
        }

        var active = new List<int>();
        for (var i = 0; i < cons.Count; i++)
        {
            if (!cons[i].Equality && Dot(cons[i].Coef, x) < cons[i].Rhs - cutoff)
                continue;
            if (Independent(cons, active, cons[i].Coef, n, cutoff))
                active.Add(i);
        }

        for (var iter = 0; iter < maxIterations; iter++)
        {
            var grad = Gradient(h, linear, x);
            var (step, recession, nonconvex) = Step(h, grad, cons, active, n, cutoff, scale);
            if (nonconvex)
                return new ProgramResult<T>(x, Objective(h, linear, x), ProgramResult.Nonconvex);
            if (!recession && Norm(step) <= cutoff * (T.One + Norm(x)))
            {
                var drop = MostNegative(cons, active, grad, n, cutoff);
                if (drop < 0)
                    return new ProgramResult<T>(x, Objective(h, linear, x), ProgramResult.Optimal);
                active.Remove(drop);
                continue;
            }

            var alpha = recession ? T.PositiveInfinity : T.One;
            var block = -1;
            for (var i = 0; i < cons.Count; i++)
            {
                if (cons[i].Equality || active.Contains(i))
                    continue;
                var direction = Dot(cons[i].Coef, step);
                if (direction <= cutoff)
                    continue;
                var room = (cons[i].Rhs - Dot(cons[i].Coef, x)) / direction;
                if (room < alpha)
                {
                    alpha = room;
                    block = i;
                }
            }

            if (T.IsPositiveInfinity(alpha))
                return new ProgramResult<T>([], T.NaN, ProgramResult.Unbounded);
            if (alpha < T.Zero)
                alpha = T.Zero;
            for (var i = 0; i < n; i++)
                x[i] += alpha * step[i];
            var full = !recession && alpha >= T.One - cutoff;
            if (!full && block >= 0 && Independent(cons, active, cons[block].Coef, n, cutoff))
                active.Add(block);
        }

        return new ProgramResult<T>(x, Objective(h, linear, x), ProgramResult.IterationLimit);
    }

    private static (T[] Step, bool Recession, bool Nonconvex) Step(
        T[] h, T[] grad, List<Con> cons, List<int> active, int n, T cutoff, T scale)
    {
        var q = Orthonormal(cons, active, n, cutoff, out var kept);
        var free = n - kept;
        var step = new T[n];
        if (free == 0)
            return (step, false, false);
        var reduced = new T[free];
        for (var col = 0; col < free; col++)
        {
            for (var row = 0; row < n; row++)
                reduced[col] += q[(kept + col) * n + row] * grad[row];
        }

        var wh = new T[free * free];
        var image = new T[n];
        for (var col = 0; col < free; col++)
        {
            Multiply(h, q, (kept + col) * n, n, image);
            for (var row = 0; row < free; row++)
            {
                var sum = T.CreateTruncating(0.0);
                for (var i = 0; i < n; i++)
                    sum += q[(kept + row) * n + i] * image[i];
                wh[col * free + row] = sum;
            }
        }

        var factor = new T[free * free];
        if (Cholesky(wh, free, factor, cutoff))
        {
            var coeff = SolveCholesky(factor, free, Negate(reduced));
            Apply(q, kept, n, coeff, step);
            return (step, false, false);
        }

        Jacobi(wh, free, out var evals, out var vectors);
        for (var i = 0; i < free; i++)
        {
            if (evals[i] < -cutoff * scale)
                return (step, false, true);
        }

        var combination = new T[free];
        var nullEnergy = T.CreateTruncating(0.0);
        var nullDot = T.CreateTruncating(0.0);
        var nullIndex = -1;
        for (var i = 0; i < free; i++)
        {
            var dot = T.CreateTruncating(0.0);
            for (var j = 0; j < free; j++)
                dot += vectors[i * free + j] * reduced[j];
            if (evals[i] > cutoff * scale)
            {
                var gain = -dot / evals[i];
                for (var j = 0; j < free; j++)
                    combination[j] += gain * vectors[i * free + j];
            }
            else
            {
                nullEnergy += dot * dot;
                if (T.Abs(dot) > T.Abs(nullDot))
                {
                    nullDot = dot;
                    nullIndex = i;
                }
            }
        }

        if (nullEnergy > cutoff * cutoff * (T.One + Dot(reduced, reduced)) && nullIndex >= 0)
        {
            var sign = nullDot >= T.Zero ? -T.CreateTruncating(1.0) : T.CreateTruncating(1.0);
            for (var j = 0; j < free; j++)
                combination[j] = sign * vectors[nullIndex * free + j];
            Apply(q, kept, n, combination, step);
            return (step, true, false);
        }

        Apply(q, kept, n, combination, step);
        return (step, false, false);
    }

    private static int MostNegative(List<Con> cons, List<int> active, T[] grad, int n, T cutoff)
    {
        _ = n;
        var m = active.Count;
        if (m == 0)
            return -1;
        var gram = new T[m * m];
        var rhs = new T[m];
        for (var col = 0; col < m; col++)
        {
            rhs[col] = -Dot(cons[active[col]].Coef, grad);
            for (var row = 0; row < m; row++)
                gram[col * m + row] = Dot(cons[active[row]].Coef, cons[active[col]].Coef);
        }

        Jacobi(gram, m, out var evals, out var vectors);
        var lambda = new T[m];
        var gramScale = T.CreateTruncating(1.0);
        for (var i = 0; i < m; i++)
            gramScale = T.Max(gramScale, T.Abs(evals[i]));
        for (var i = 0; i < m; i++)
        {
            if (evals[i] <= cutoff * gramScale)
                continue;
            var dot = T.CreateTruncating(0.0);
            for (var j = 0; j < m; j++)
                dot += vectors[i * m + j] * rhs[j];
            var gain = dot / evals[i];
            for (var j = 0; j < m; j++)
                lambda[j] += gain * vectors[i * m + j];
        }

        var worst = T.CreateTruncating(0.0);
        var drop = -1;
        for (var i = 0; i < m; i++)
        {
            if (cons[active[i]].Equality || lambda[i] >= worst)
                continue;
            worst = lambda[i];
            drop = active[i];
        }

        return worst < -cutoff ? drop : -1;
    }

    private static T[] Orthonormal(List<Con> cons, List<int> active, int n, T cutoff, out int kept)
    {
        var q = new T[n * n];
        for (var i = 0; i < n; i++)
            q[i * n + i] = T.One;
        kept = 0;
        foreach (var index in active)
        {
            if (!Absorb(q, cons[index].Coef, n, kept, cutoff))
                continue;
            kept++;
        }

        return q;
    }

    private static bool Independent(List<Con> cons, List<int> active, T[] coef, int n, T cutoff)
    {
        var q = Orthonormal(cons, active, n, cutoff, out var kept);
        var trial = (T[])coef.Clone();
        for (var j = 0; j < kept; j++)
        {
            var dot = T.CreateTruncating(0.0);
            for (var row = 0; row < n; row++)
                dot += q[j * n + row] * trial[row];
            for (var row = 0; row < n; row++)
                trial[row] -= dot * q[j * n + row];
        }

        return Norm(trial) > cutoff;
    }

    private static bool Absorb(T[] q, T[] coef, int n, int kept, T cutoff)
    {
        var v = (T[])coef.Clone();
        for (var j = 0; j < kept; j++)
        {
            var dot = T.CreateTruncating(0.0);
            for (var row = 0; row < n; row++)
                dot += q[j * n + row] * v[row];
            for (var row = 0; row < n; row++)
                v[row] -= dot * q[j * n + row];
        }

        var norm = Norm(v);
        if (norm <= cutoff)
            return false;
        for (var row = 0; row < n; row++)
            v[row] /= norm;
        var pivot = kept;
        var best = T.CreateTruncating(0.0);
        for (var j = kept; j < n; j++)
        {
            var dot = T.CreateTruncating(0.0);
            for (var row = 0; row < n; row++)
                dot += q[j * n + row] * v[row];
            if (T.Abs(dot) > best)
            {
                best = T.Abs(dot);
                pivot = j;
            }
        }

        if (best <= cutoff)
            return false;
        if (pivot != kept)
        {
            for (var row = 0; row < n; row++)
                (q[kept * n + row], q[pivot * n + row]) = (q[pivot * n + row], q[kept * n + row]);
        }

        for (var row = 0; row < n; row++)
            q[kept * n + row] = v[row];
        for (var j = kept + 1; j < n; j++)
        {
            var dot = T.CreateTruncating(0.0);
            for (var row = 0; row < n; row++)
                dot += q[j * n + row] * q[kept * n + row];
            for (var row = 0; row < n; row++)
                q[j * n + row] -= dot * q[kept * n + row];
        }

        for (var j = kept + 1; j < n; j++)
        {
            for (var i = kept + 1; i < j; i++)
            {
                var dot = T.CreateTruncating(0.0);
                for (var row = 0; row < n; row++)
                    dot += q[j * n + row] * q[i * n + row];
                for (var row = 0; row < n; row++)
                    q[j * n + row] -= dot * q[i * n + row];
            }

            var column = T.CreateTruncating(0.0);
            for (var row = 0; row < n; row++)
                column += q[j * n + row] * q[j * n + row];
            column = T.Sqrt(column);
            if (column <= cutoff)
                continue;
            for (var row = 0; row < n; row++)
                q[j * n + row] /= column;
        }

        return true;
    }

    private static bool Cholesky(T[] a, int k, T[] lower, T cutoff)
    {
        for (var i = 0; i < k; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var sum = At(a, k, i, j);
                for (var p = 0; p < j; p++)
                    sum -= At(lower, k, i, p) * At(lower, k, j, p);
                if (i == j)
                {
                    if (sum <= cutoff)
                        return false;
                    Set(lower, k, i, i, T.Sqrt(sum));
                }
                else
                {
                    Set(lower, k, i, j, sum / At(lower, k, j, j));
                }
            }
        }

        return true;
    }

    private static T[] SolveCholesky(T[] lower, int k, T[] rhs)
    {
        var y = new T[k];
        for (var i = 0; i < k; i++)
        {
            var sum = rhs[i];
            for (var j = 0; j < i; j++)
                sum -= At(lower, k, i, j) * y[j];
            y[i] = sum / At(lower, k, i, i);
        }

        var x = new T[k];
        for (var i = k - 1; i >= 0; i--)
        {
            var sum = y[i];
            for (var j = i + 1; j < k; j++)
                sum -= At(lower, k, j, i) * x[j];
            x[i] = sum / At(lower, k, i, i);
        }

        return x;
    }

    private static void Jacobi(T[] a, int k, out T[] evals, out T[] vectors)
    {
        var m = (T[])a.Clone();
        vectors = new T[k * k];
        for (var i = 0; i < k; i++)
            vectors[i * k + i] = T.One;
        if (k == 1)
        {
            evals = [m[0]];
            return;
        }

        for (var sweep = 0; sweep < 40; sweep++)
        {
            var off = T.CreateTruncating(0.0);
            for (var p = 0; p < k; p++)
            {
                for (var q = p + 1; q < k; q++)
                    off += T.Abs(At(m, k, p, q));
            }

            if (off <= T.CreateTruncating(1e-14) * T.CreateTruncating(k))
                break;
            for (var p = 0; p < k; p++)
            {
                for (var q = p + 1; q < k; q++)
                {
                    var apq = At(m, k, p, q);
                    if (T.Abs(apq) <= T.CreateTruncating(1e-15))
                        continue;
                    var app = At(m, k, p, p);
                    var aqq = At(m, k, q, q);
                    var tau = (aqq - app) / (T.CreateTruncating(2) * apq);
                    var t = tau == T.Zero ? T.One : SignOf(tau) / (T.Abs(tau) + T.Sqrt(T.One + tau * tau));
                    var c = T.One / T.Sqrt(T.One + t * t);
                    var s = t * c;
                    for (var i = 0; i < k; i++)
                    {
                        if (i == p || i == q)
                            continue;
                        var aip = At(m, k, i, p);
                        var aiq = At(m, k, i, q);
                        Set(m, k, i, p, c * aip - s * aiq);
                        Set(m, k, p, i, c * aip - s * aiq);
                        Set(m, k, i, q, s * aip + c * aiq);
                        Set(m, k, q, i, s * aip + c * aiq);
                    }

                    Set(m, k, p, p, c * c * app - T.CreateTruncating(2) * s * c * apq + s * s * aqq);
                    Set(m, k, q, q, s * s * app + T.CreateTruncating(2) * s * c * apq + c * c * aqq);
                    Set(m, k, p, q, T.Zero);
                    Set(m, k, q, p, T.Zero);
                    for (var i = 0; i < k; i++)
                    {
                        var vip = vectors[p * k + i];
                        var viq = vectors[q * k + i];
                        vectors[p * k + i] = c * vip - s * viq;
                        vectors[q * k + i] = s * vip + c * viq;
                    }
                }
            }
        }

        evals = new T[k];
        for (var i = 0; i < k; i++)
            evals[i] = At(m, k, i, i);
    }

    private static T[] Symmetrize(T[] hessian, int n)
    {
        var h = new T[n * n];
        for (var col = 0; col < n; col++)
        {
            for (var row = 0; row < n; row++)
            {
                var hij = hessian[col * n + row];
                var hji = hessian[row * n + col];
                if (T.Abs(hij - hji) > T.CreateTruncating(1e-8) * (T.One + T.Abs(hij) + T.Abs(hji)))
                    throw new ArgumentException("quadprog requires a symmetric H.");
                h[col * n + row] = T.CreateTruncating(0.5) * (hij + hji);
            }
        }

        return h;
    }

    private static void AddRows(List<Con> cons, T[]? matrix, int rows, T[]? rhs, int n, bool equality)
    {
        if (matrix is null || rhs is null || rows == 0)
            return;
        for (var row = 0; row < rows; row++)
        {
            var coef = new T[n];
            for (var col = 0; col < n; col++)
                coef[col] = matrix[col * rows + row];
            cons.Add(new Con(coef, rhs[row], equality));
        }
    }

    private static T[] Gradient(T[] h, T[] linear, T[] x)
    {
        var g = new T[x.Length];
        Multiply(h, x, 0, x.Length, g);
        for (var i = 0; i < g.Length; i++)
            g[i] += linear[i];
        return g;
    }

    private static void Multiply(T[] h, T[] source, int offset, int n, T[] destination)
    {
        Array.Clear(destination, 0, n);
        for (var col = 0; col < n; col++)
        {
            var value = source[offset + col];
            for (var row = 0; row < n; row++)
                destination[row] += h[col * n + row] * value;
        }
    }

    private static void Apply(T[] q, int kept, int n, T[] coeff, T[] destination)
    {
        Array.Clear(destination, 0, n);
        for (var col = 0; col < coeff.Length; col++)
        {
            for (var row = 0; row < n; row++)
                destination[row] += q[(kept + col) * n + row] * coeff[col];
        }
    }

    private static T[] Negate(T[] value)
    {
        var copy = new T[value.Length];
        for (var i = 0; i < value.Length; i++)
            copy[i] = -value[i];
        return copy;
    }

    private static T[] Unit(int n, int index, T sign)
    {
        var row = new T[n];
        row[index] = sign;
        return row;
    }

    private static T Objective(T[] h, T[] linear, T[] x)
    {
        var image = new T[x.Length];
        Multiply(h, x, 0, x.Length, image);
        return T.CreateTruncating(0.5) * Dot(x, image) + Dot(linear, x);
    }

    private static T Dot(T[] left, T[] right)
    {
        var sum = T.CreateTruncating(0.0);
        for (var i = 0; i < left.Length; i++)
            sum += left[i] * right[i];
        return sum;
    }

    private static T Norm(T[] value) => T.Sqrt(Dot(value, value));

    private static T At(T[] a, int n, int row, int col) => a[col * n + row];

    private static void Set(T[] a, int n, int row, int col, T value) => a[col * n + row] = value;

    private static T SignOf(T value) => value < T.Zero ? -T.One : T.One;
}

