using System.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>Result of an iterative linear solve.</summary>
/// <typeparam name="T">Floating-point type of the solution and the residual norms.</typeparam>
public sealed class KrylovResult<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Approximate solution vector.</summary>
    public required T[] Solution { get; init; }

    /// <summary>Number of iterations performed.</summary>
    public int Iterations { get; init; }

    /// <summary>Final residual norm.</summary>
    public T Residual { get; init; }

    /// <summary>True when the residual met the tolerance.</summary>
    public bool Converged { get; init; }

    /// <summary>Solver flag: 0 converged, 1 iteration cap, 2 ill-conditioned preconditioner, 3 stagnation, 4 scalar breakdown.</summary>
    public int Flag { get; init; }

    /// <summary>Relative residual reported by the solver.</summary>
    public T RelativeResidual { get; init; }

    /// <summary>Absolute residual norms, including the initial residual.</summary>
    public T[] ResidualHistory { get; init; } = [];
}

public static partial class MatrixAdvanced
{
    /// <summary>
    /// Solves A x = b by preconditioned conjugate gradient. The matrix should be symmetric positive definite.
    /// Matrix-vector products follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries and the solution.</typeparam>
    /// <param name="a">Coefficient matrix A.</param>
    /// <param name="b">Right-hand side, with one entry per row of <paramref name="a"/>.</param>
    /// <param name="preconditioner">Approximate inverse applied to a residual. Null uses the identity.</param>
    /// <param name="maxIterations">Maximum iterations. Zero or a negative value uses max(20, 4 times the length of <paramref name="b"/>).</param>
    /// <param name="tolerance">Relative residual tolerance. Null uses the square root of the smallest positive value of <typeparamref name="T"/>.</param>
    /// <param name="context">Execution policy for matrix-vector products. Null uses the ambient context.</param>
    /// <param name="initialGuess">Starting vector. Null starts from zero.</param>
    /// <param name="secondPreconditioner">Second factor applied after <paramref name="preconditioner"/>. Null applies only the first factor.</param>
    /// <returns>Approximate solution, residual history, and convergence flag.</returns>
    public static KrylovResult<T> ConjugateGradient<T>(
        Matrix<T> a, T[] b, Func<T[], T[]>? preconditioner = null, int maxIterations = 0, T? tolerance = null, ComputingContext? context = null,
        T[]? initialGuess = null, Func<T[], T[]>? secondPreconditioner = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = b.Length;
        if (maxIterations <= 0) maxIterations = Math.Max(20, n * 4);
        T tol = tolerance ?? T.Sqrt(T.Epsilon);
        var x = initialGuess is null ? new T[n] : (T[])initialGuess.Clone();
        var ax = MatVec(a, x, context);
        var r = new T[n];
        for (int i = 0; i < n; i++)
            r[i] = b[i] - ax[i];
        var history = new List<T> { Norm2(r) };
        T bnorm = Norm2(b);
        T residual = history[0];
        T relative = bnorm == T.Zero ? residual : residual / bnorm;
        if (relative <= tol)
            return new KrylovResult<T> { Solution = x, Iterations = 0, Residual = residual, Converged = true, Flag = 0, RelativeResidual = relative, ResidualHistory = [.. history] };

        T[] ApplyPreconditioner(T[] residualVector)
        {
            T[] first = preconditioner is null ? (T[])residualVector.Clone() : preconditioner(residualVector);
            return secondPreconditioner is null ? first : secondPreconditioner(first);
        }

        T[] z;
        try { z = ApplyPreconditioner(r); }
        catch (Exception)
        {
            return new KrylovResult<T> { Solution = x, Iterations = 0, Residual = residual, Converged = false, Flag = 2, RelativeResidual = relative, ResidualHistory = [.. history] };
        }

        var p = (T[])z.Clone();
        T rz = Dot(r, z);
        if (!(rz > T.Zero) || !T.IsFinite(rz))
            return new KrylovResult<T> { Solution = x, Iterations = 0, Residual = residual, Converged = false, Flag = 4, RelativeResidual = relative, ResidualHistory = [.. history] };

        int iter = 0;
        int stagnant = 0;
        int flag = 1;
        for (; iter < maxIterations; iter++)
        {
            var ap = MatVec(a, p, context);
            T denom = Dot(p, ap);
            if (!(denom > N<T>(1e-30) * (T.Abs(Dot(p, p)) + T.One)) || !T.IsFinite(denom))
            {
                flag = 4;
                break;
            }

            T alpha = rz / denom;
            T previous = residual;
            for (int i = 0; i < n; i++)
            {
                x[i] += alpha * p[i];
                r[i] -= alpha * ap[i];
            }

            residual = Norm2(r);
            history.Add(residual);
            relative = bnorm == T.Zero ? residual : residual / bnorm;
            if (relative <= tol)
            {
                flag = 0;
                iter++;
                break;
            }

            stagnant = T.Abs(residual - previous) <= N<T>(1e-14) * (T.One + residual) ? stagnant + 1 : 0;
            if (stagnant >= 5)
            {
                flag = 3;
                iter++;
                break;
            }

            try { z = ApplyPreconditioner(r); }
            catch (Exception)
            {
                flag = 2;
                iter++;
                break;
            }

            T rzNext = Dot(r, z);
            T beta = rz == T.Zero ? T.Zero : rzNext / rz;
            for (int i = 0; i < n; i++)
                p[i] = z[i] + beta * p[i];
            rz = rzNext;
        }

        return new KrylovResult<T> { Solution = x, Iterations = iter, Residual = residual, Converged = flag == 0 || residual <= tol, Flag = flag, RelativeResidual = relative, ResidualHistory = [.. history] };
    }

    /// <summary>
    /// Solves A x = b by restarted GMRES, with optional left preconditioning.
    /// Matrix-vector products follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries and the solution.</typeparam>
    /// <param name="a">Coefficient matrix A.</param>
    /// <param name="b">Right-hand side.</param>
    /// <param name="restart">Restart length. Zero or a negative value uses min(n, 30).</param>
    /// <param name="maxIterations">Maximum iterations. Zero or a negative value uses max(restart, 2 times the length of <paramref name="b"/>).</param>
    /// <param name="tolerance">Residual tolerance. Null uses the square root of the smallest positive value of <typeparamref name="T"/>.</param>
    /// <param name="context">Execution policy for matrix-vector products. Null uses the ambient context.</param>
    /// <param name="initialGuess">Starting vector. Null starts from zero.</param>
    /// <param name="preconditioner">Left preconditioner applied to residuals and to matrix-vector products. Null uses the identity.</param>
    /// <returns>Approximate solution, residual history, and convergence flag.</returns>
    public static KrylovResult<T> Gmres<T>(
        Matrix<T> a, T[] b, int restart = 0, int maxIterations = 0, T? tolerance = null, ComputingContext? context = null,
        T[]? initialGuess = null, Func<T[], T[]>? preconditioner = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = b.Length;
        if (restart <= 0) restart = Math.Min(n, 30);
        if (maxIterations <= 0) maxIterations = Math.Max(restart, n * 2);
        T tol = tolerance ?? T.Sqrt(T.Epsilon);
        var x = initialGuess is null ? new T[n] : (T[])initialGuess.Clone();
        T[] ApplyLeft(T[] vector) => preconditioner is null ? vector : preconditioner(vector);
        var history = new List<T>();
        int iterations = 0;
        T residual = Norm2(b);
        while (iterations < maxIterations && residual > tol)
        {
            var ax = MatVec(a, x, context);
            var r = new T[n];
            for (int i = 0; i < n; i++)
                r[i] = b[i] - ax[i];
            r = ApplyLeft(r);
            residual = Norm2(r);
            history.Add(residual);
            if (residual <= tol)
                break;

            int m = Math.Min(restart, maxIterations - iterations);
            var basis = new T[m + 1][];
            basis[0] = new T[n];
            for (int i = 0; i < n; i++)
                basis[0][i] = r[i] / residual;
            var hessenberg = new T[m + 1, m];
            var cs = new T[m];
            var sn = new T[m];
            var g = new T[m + 1];
            g[0] = residual;
            int used = 0;
            for (int j = 0; j < m; j++)
            {
                var w = ApplyLeft(MatVec(a, basis[j], context));
                for (int i = 0; i <= j; i++)
                {
                    hessenberg[i, j] = Dot(w, basis[i]);
                    for (int k = 0; k < n; k++)
                        w[k] -= hessenberg[i, j] * basis[i][k];
                }

                hessenberg[j + 1, j] = Norm2(w);
                basis[j + 1] = new T[n];
                if (hessenberg[j + 1, j] > T.Epsilon)
                {
                    for (int k = 0; k < n; k++)
                        basis[j + 1][k] = w[k] / hessenberg[j + 1, j];
                }

                for (int i = 0; i < j; i++)
                {
                    T temp = cs[i] * hessenberg[i, j] + sn[i] * hessenberg[i + 1, j];
                    hessenberg[i + 1, j] = -sn[i] * hessenberg[i, j] + cs[i] * hessenberg[i + 1, j];
                    hessenberg[i, j] = temp;
                }

                T denom = T.Sqrt(hessenberg[j, j] * hessenberg[j, j] + hessenberg[j + 1, j] * hessenberg[j + 1, j]);
                cs[j] = denom == T.Zero ? T.One : hessenberg[j, j] / denom;
                sn[j] = denom == T.Zero ? T.Zero : hessenberg[j + 1, j] / denom;
                hessenberg[j, j] = cs[j] * hessenberg[j, j] + sn[j] * hessenberg[j + 1, j];
                hessenberg[j + 1, j] = T.Zero;
                T gNext = -sn[j] * g[j];
                g[j] = cs[j] * g[j];
                g[j + 1] = gNext;
                used = j + 1;
                iterations++;
                residual = T.Abs(g[j + 1]);
                if (residual <= tol)
                    break;
            }

            var y = new T[used];
            for (int i = used - 1; i >= 0; i--)
            {
                T sum = g[i];
                for (int j = i + 1; j < used; j++)
                    sum -= hessenberg[i, j] * y[j];
                y[i] = T.Abs(hessenberg[i, i]) <= T.Epsilon ? T.Zero : sum / hessenberg[i, i];
            }

            for (int j = 0; j < used; j++)
                for (int i = 0; i < n; i++)
                    x[i] += basis[j][i] * y[j];
        }

        var check = MatVec(a, x, context);
        T finalResidual = T.Zero;
        for (int i = 0; i < n; i++)
        {
            T d = b[i] - check[i];
            finalResidual += d * d;
        }

        finalResidual = T.Sqrt(finalResidual);
        T bnorm = Norm2(b);
        return new KrylovResult<T>
        {
            Solution = x,
            Iterations = iterations,
            Residual = finalResidual,
            Converged = finalResidual <= tol * N<T>(10),
            Flag = finalResidual <= tol * N<T>(10) ? 0 : 1,
            RelativeResidual = bnorm == T.Zero ? finalResidual : finalResidual / bnorm,
            ResidualHistory = [.. history],
        };
    }

    /// <summary>
    /// Solves A x = b by BiCGSTAB, with optional preconditioning.
    /// Matrix-vector products follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries and the solution.</typeparam>
    /// <param name="a">Coefficient matrix A.</param>
    /// <param name="b">Right-hand side.</param>
    /// <param name="maxIterations">Maximum iterations. Zero or a negative value uses max(20, 4 times the length of <paramref name="b"/>).</param>
    /// <param name="tolerance">Residual tolerance. Null uses the square root of the smallest positive value of <typeparamref name="T"/>.</param>
    /// <param name="context">Execution policy for matrix-vector products. Null uses the ambient context.</param>
    /// <param name="preconditioner">Approximate inverse applied to a vector. Null uses the identity.</param>
    /// <param name="secondPreconditioner">Second factor applied after <paramref name="preconditioner"/>. Null applies only the first factor.</param>
    /// <param name="initialGuess">Starting vector. Null starts from zero.</param>
    /// <returns>Approximate solution, residual history, and convergence flag.</returns>
    public static KrylovResult<T> BiCgStab<T>(
        Matrix<T> a, T[] b, int maxIterations = 0, T? tolerance = null, ComputingContext? context = null,
        Func<T[], T[]>? preconditioner = null, Func<T[], T[]>? secondPreconditioner = null, T[]? initialGuess = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = b.Length;
        if (maxIterations <= 0) maxIterations = Math.Max(20, n * 4);
        T tol = tolerance ?? T.Sqrt(T.Epsilon);
        var x = initialGuess is null ? new T[n] : (T[])initialGuess.Clone();
        var ax = MatVec(a, x, context);
        var r = new T[n];
        for (int i = 0; i < n; i++)
            r[i] = b[i] - ax[i];
        var rHat = (T[])r.Clone();
        var history = new List<T> { Norm2(r) };
        T bnorm = Norm2(b);
        T residual = history[0];
        T relative = RelativeResidual(residual, bnorm);
        if (residual <= tol || relative <= tol)
            return KrylovDone(x, 0, residual, relative, 0, history);

        var p = new T[n];
        var v = new T[n];
        var y = new T[n];
        var s = new T[n];
        var z = new T[n];
        var t = new T[n];
        T rho = T.One, alpha = T.One, omega = T.One;
        int stagnant = 0;
        int iter = 0;
        for (; iter < maxIterations; iter++)
        {
            T rhoNext = Dot(rHat, r);
            if (T.Abs(rhoNext) <= N<T>(1e-30) * (Norm2(rHat) * Norm2(r) + T.One) || !T.IsFinite(rhoNext))
                return KrylovDone(x, 4, residual, relative, iter, history);
            T beta = rhoNext / rho * (alpha / omega);
            if (!T.IsFinite(beta))
                return KrylovDone(x, 4, residual, relative, iter, history);
            for (int i = 0; i < n; i++)
                p[i] = r[i] + beta * (p[i] - omega * v[i]);
            if (!ApplyFactors(preconditioner, secondPreconditioner, p, y))
                return KrylovDone(x, 2, residual, relative, iter, history);
            v = MatVec(a, y, context);
            T denom = Dot(rHat, v);
            if (T.Abs(denom) <= N<T>(1e-30) * (Norm2(rHat) * Norm2(v) + T.One) || !T.IsFinite(denom))
                return KrylovDone(x, 4, residual, relative, iter, history);
            alpha = rhoNext / denom;
            for (int i = 0; i < n; i++)
                s[i] = r[i] - alpha * v[i];
            T snorm = Norm2(s);
            if (snorm <= tol || RelativeResidual(snorm, bnorm) <= tol || snorm <= N<T>(1e-12) * (T.One + bnorm))
            {
                for (int i = 0; i < n; i++)
                    x[i] += alpha * y[i];
                var accepted = MatVec(a, x, context);
                T trueResidual = T.Zero;
                for (int i = 0; i < n; i++)
                {
                    T d = b[i] - accepted[i];
                    trueResidual += d * d;
                }

                trueResidual = T.Sqrt(trueResidual);
                history.Add(trueResidual);
                return KrylovDone(x, 0, trueResidual, RelativeResidual(trueResidual, bnorm), iter + 1, history);
            }

            if (!ApplyFactors(preconditioner, secondPreconditioner, s, z))
                return KrylovDone(x, 2, residual, relative, iter + 1, history);
            t = MatVec(a, z, context);
            T tt = Dot(t, t);
            if (!(tt > N<T>(1e-30) * (Norm2(t) + T.One)) || !T.IsFinite(tt))
                return KrylovDone(x, 4, residual, relative, iter + 1, history);
            omega = Dot(t, s) / tt;
            if (!T.IsFinite(omega) || T.Abs(omega) <= N<T>(1e-30))
                return KrylovDone(x, 4, residual, relative, iter + 1, history);
            T step = T.Zero, size = T.Zero;
            for (int i = 0; i < n; i++)
            {
                T dx = alpha * y[i] + omega * z[i];
                x[i] += dx;
                r[i] = s[i] - omega * t[i];
                step = T.Max(step, T.Abs(dx));
                size = T.Max(size, T.Abs(x[i]));
            }

            rho = rhoNext;
            residual = Norm2(r);
            history.Add(residual);
            relative = RelativeResidual(residual, bnorm);
            if (residual <= tol || relative <= tol)
                return KrylovDone(x, 0, residual, relative, iter + 1, history);
            if (step <= N<T>(1e-14) * (T.One + size))
            {
                if (++stagnant >= 2)
                    return KrylovDone(x, 3, residual, relative, iter + 1, history);
            }
            else
            {
                stagnant = 0;
            }
        }

        return KrylovDone(x, 1, residual, relative, maxIterations, history);
    }

    /// <summary>
    /// Solves A x = b by conjugate gradient squared, with optional preconditioning.
    /// Matrix-vector products follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries and the solution.</typeparam>
    /// <param name="a">Coefficient matrix A.</param>
    /// <param name="b">Right-hand side.</param>
    /// <param name="maxIterations">Maximum iterations. Zero or a negative value uses max(20, 4 times the length of <paramref name="b"/>).</param>
    /// <param name="tolerance">Residual tolerance. Null uses the square root of the smallest positive value of <typeparamref name="T"/>.</param>
    /// <param name="context">Execution policy for matrix-vector products. Null uses the ambient context.</param>
    /// <param name="preconditioner">Approximate inverse applied to a vector. Null uses the identity.</param>
    /// <param name="secondPreconditioner">Second factor applied after <paramref name="preconditioner"/>. Null applies only the first factor.</param>
    /// <param name="initialGuess">Starting vector. Null starts from zero.</param>
    /// <returns>Approximate solution, residual history, and convergence flag.</returns>
    public static KrylovResult<T> Cgs<T>(
        Matrix<T> a, T[] b, int maxIterations = 0, T? tolerance = null, ComputingContext? context = null,
        Func<T[], T[]>? preconditioner = null, Func<T[], T[]>? secondPreconditioner = null, T[]? initialGuess = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = b.Length;
        if (maxIterations <= 0) maxIterations = Math.Max(20, n * 4);
        T tol = tolerance ?? T.Sqrt(T.Epsilon);
        var x = initialGuess is null ? new T[n] : (T[])initialGuess.Clone();
        var ax = MatVec(a, x, context);
        var r = new T[n];
        for (int i = 0; i < n; i++)
            r[i] = b[i] - ax[i];
        var rHat = (T[])r.Clone();
        var history = new List<T> { Norm2(r) };
        T bnorm = Norm2(b);
        T residual = history[0];
        T relative = RelativeResidual(residual, bnorm);
        if (residual <= tol || relative <= tol)
            return KrylovDone(x, 0, residual, relative, 0, history);

        var u = new T[n];
        var p = new T[n];
        var q = new T[n];
        var phat = new T[n];
        var vhat = new T[n];
        var sum = new T[n];
        var uhat = new T[n];
        T rho = T.One;
        int stagnant = 0;
        int iter = 0;
        for (; iter < maxIterations; iter++)
        {
            T rhoNext = Dot(rHat, r);
            if (T.Abs(rhoNext) <= N<T>(1e-30) * (Norm2(rHat) * Norm2(r) + T.One) || !T.IsFinite(rhoNext))
                return KrylovDone(x, 4, residual, relative, iter, history);
            if (iter == 0)
            {
                Array.Copy(r, u, n);
                Array.Copy(u, p, n);
            }
            else
            {
                T beta = rhoNext / rho;
                if (!T.IsFinite(beta))
                    return KrylovDone(x, 4, residual, relative, iter, history);
                for (int i = 0; i < n; i++)
                    u[i] = r[i] + beta * q[i];
                for (int i = 0; i < n; i++)
                    p[i] = u[i] + beta * (q[i] + beta * p[i]);
            }

            if (!ApplyFactors(preconditioner, secondPreconditioner, p, phat))
                return KrylovDone(x, 2, residual, relative, iter, history);
            vhat = MatVec(a, phat, context);
            T denom = Dot(rHat, vhat);
            if (T.Abs(denom) <= N<T>(1e-30) * (Norm2(rHat) * Norm2(vhat) + T.One) || !T.IsFinite(denom))
                return KrylovDone(x, 4, residual, relative, iter, history);
            T alpha = rhoNext / denom;
            for (int i = 0; i < n; i++)
                q[i] = u[i] - alpha * vhat[i];
            for (int i = 0; i < n; i++)
                sum[i] = u[i] + q[i];
            if (!ApplyFactors(preconditioner, secondPreconditioner, sum, uhat))
                return KrylovDone(x, 2, residual, relative, iter, history);
            T step = T.Zero, size = T.Zero;
            for (int i = 0; i < n; i++)
            {
                T dx = alpha * uhat[i];
                x[i] += dx;
                step = T.Max(step, T.Abs(dx));
                size = T.Max(size, T.Abs(x[i]));
            }

            var au = MatVec(a, uhat, context);
            for (int i = 0; i < n; i++)
                r[i] -= alpha * au[i];
            rho = rhoNext;
            residual = Norm2(r);
            history.Add(residual);
            relative = RelativeResidual(residual, bnorm);
            if (residual <= tol || relative <= tol)
                return KrylovDone(x, 0, residual, relative, iter + 1, history);
            if (step <= N<T>(1e-14) * (T.One + size))
            {
                if (++stagnant >= 2)
                    return KrylovDone(x, 3, residual, relative, iter + 1, history);
            }
            else
            {
                stagnant = 0;
            }
        }

        return KrylovDone(x, 1, residual, relative, maxIterations, history);
    }

    static bool ApplyFactors<T>(Func<T[], T[]>? first, Func<T[], T[]>? second, T[] source, T[] destination)
        where T : struct, IFloatingPointIeee754<T>
    {
        try
        {
            T[] mid = first is null ? (T[])source.Clone() : first(source);
            T[] result = second is null ? mid : second(mid);
            if (result.Length != destination.Length)
                return false;
            for (int i = 0; i < result.Length; i++)
            {
                if (!T.IsFinite(result[i]))
                    return false;
                destination[i] = result[i];
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    static T RelativeResidual<T>(T residual, T norm) where T : struct, IFloatingPointIeee754<T>
        => norm == T.Zero ? residual : residual / norm;

    static KrylovResult<T> KrylovDone<T>(T[] x, int flag, T residual, T relative, int iterations, List<T> history)
        where T : struct, IFloatingPointIeee754<T>
        => new()
        {
            Solution = x,
            Iterations = iterations,
            Residual = residual,
            Converged = flag == 0,
            Flag = flag,
            RelativeResidual = relative,
            ResidualHistory = [.. history],
        };

    /// <summary>
    /// Solves A x = b by MINRES. The matrix should be symmetric.
    /// The method uses Lanczos vectors with reorthogonalization and a projected least-squares step.
    /// Matrix-vector products follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries and the solution.</typeparam>
    /// <param name="a">Symmetric coefficient matrix A.</param>
    /// <param name="b">Right-hand side.</param>
    /// <param name="maxIterations">Maximum iterations. Zero or a negative value uses max(20, 4 times the length of <paramref name="b"/>).</param>
    /// <param name="tolerance">Residual tolerance. Null uses the square root of the smallest positive value of <typeparamref name="T"/>.</param>
    /// <param name="context">Execution policy for matrix-vector products. Null uses the ambient context.</param>
    /// <param name="initialGuess">Starting vector. Null starts from zero.</param>
    /// <returns>Approximate solution, residual history, and convergence flag.</returns>
    public static KrylovResult<T> Minres<T>(Matrix<T> a, T[] b, int maxIterations = 0, T? tolerance = null, ComputingContext? context = null, T[]? initialGuess = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = b.Length;
        if (maxIterations <= 0) maxIterations = Math.Max(20, n * 4);
        T tol = tolerance ?? T.Sqrt(T.Epsilon);
        var origin = initialGuess is null ? new T[n] : (T[])initialGuess.Clone();
        var x = (T[])origin.Clone();
        var residual = new T[n];
        var probe = MatVec(a, origin, context);
        for (int i = 0; i < n; i++)
            residual[i] = b[i] - probe[i];
        T beta0 = Norm2(residual);
        T bnorm = Norm2(b);
        var history = new List<T> { beta0 };
        if (beta0 <= tol * (bnorm + T.One) || beta0 == T.Zero || RelativeResidual(beta0, bnorm) <= tol)
            return KrylovDone((T[])origin.Clone(), 0, beta0, RelativeResidual(beta0, bnorm), 0, history);

        int limit = Math.Min(maxIterations, Math.Max(n, 1));
        var basis = new T[limit + 1][];
        basis[0] = new T[n];
        for (int i = 0; i < n; i++)
            basis[0][i] = residual[i] / beta0;
        var alphas = new List<T>(limit);
        var betas = new List<T>(limit);
        int iter = 0;
        T rnorm = beta0;
        for (int j = 0; j < limit; j++)
        {
            var work = MatVec(a, basis[j], context);
            T alpha = Dot(basis[j], work);
            for (int i = 0; i < n; i++)
                work[i] -= alpha * basis[j][i];
            if (j > 0)
            {
                T previous = betas[j - 1];
                for (int i = 0; i < n; i++)
                    work[i] -= previous * basis[j - 1][i];
            }

            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i <= j; i++)
                {
                    T coef = Dot(basis[i], work);
                    for (int k = 0; k < n; k++)
                        work[k] -= coef * basis[i][k];
                    if (i == j)
                        alpha += coef;
                }
            }

            T beta = Norm2(work);
            alphas.Add(alpha);
            betas.Add(beta);
            var y = ProjectedLeastSquares(alphas, betas, null, beta0, symmetric: true);
            Array.Copy(origin, x, n);
            for (int col = 0; col < y.Length; col++)
                for (int i = 0; i < n; i++)
                    x[i] += basis[col][i] * y[col];
            var ax = MatVec(a, x, context);
            rnorm = T.Zero;
            for (int i = 0; i < n; i++)
            {
                T d = b[i] - ax[i];
                rnorm += d * d;
            }

            rnorm = T.Sqrt(rnorm);
            history.Add(rnorm);
            iter = j + 1;
            if (rnorm <= tol || RelativeResidual(rnorm, bnorm) <= tol || rnorm <= N<T>(1e-12) * (bnorm + T.One))
                return KrylovDone(x, 0, rnorm, RelativeResidual(rnorm, bnorm), iter, history);
            if (beta <= N<T>(1e-14) * (beta0 + T.One))
                return KrylovDone(x, 4, rnorm, RelativeResidual(rnorm, bnorm), iter, history);
            if (j + 1 == limit)
                break;
            basis[j + 1] = new T[n];
            for (int i = 0; i < n; i++)
                basis[j + 1][i] = work[i] / beta;
        }

        bool converged = rnorm <= N<T>(1e-6) * (bnorm + T.One) || rnorm <= tol || RelativeResidual(rnorm, bnorm) <= tol;
        return KrylovDone(x, converged ? 0 : 1, rnorm, RelativeResidual(rnorm, bnorm), iter, history);
    }

    /// <summary>
    /// Solves A x = b by the quasi-minimal residual method, using nonsymmetric Lanczos vectors.
    /// Matrix-vector products follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries and the solution.</typeparam>
    /// <param name="a">Coefficient matrix A.</param>
    /// <param name="b">Right-hand side.</param>
    /// <param name="maxIterations">Maximum iterations. Zero or a negative value uses max(20, 4 times the length of <paramref name="b"/>).</param>
    /// <param name="tolerance">Residual tolerance. Null uses the square root of the smallest positive value of <typeparamref name="T"/>.</param>
    /// <param name="context">Execution policy for matrix-vector products. Null uses the ambient context.</param>
    /// <param name="initialGuess">Starting vector. Null starts from zero.</param>
    /// <returns>Approximate solution, residual history, and convergence flag.</returns>
    public static KrylovResult<T> Qmr<T>(Matrix<T> a, T[] b, int maxIterations = 0, T? tolerance = null, ComputingContext? context = null, T[]? initialGuess = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = b.Length;
        if (maxIterations <= 0) maxIterations = Math.Max(20, n * 4);
        T tol = tolerance ?? T.Sqrt(T.Epsilon);
        var origin = initialGuess is null ? new T[n] : (T[])initialGuess.Clone();
        var x = (T[])origin.Clone();
        var residual = new T[n];
        var probe = MatVec(a, origin, context);
        for (int i = 0; i < n; i++)
            residual[i] = b[i] - probe[i];
        T scale = Norm2(residual);
        T bnorm = Norm2(b);
        var history = new List<T> { scale };
        if (scale <= tol * (bnorm + T.One) || scale == T.Zero || RelativeResidual(scale, bnorm) <= tol)
            return KrylovDone((T[])origin.Clone(), 0, scale, RelativeResidual(scale, bnorm), 0, history);

        int limit = Math.Min(maxIterations, Math.Max(n, 1));
        var right = new T[limit + 1][];
        var left = new T[limit + 1][];
        right[0] = new T[n];
        left[0] = new T[n];
        for (int i = 0; i < n; i++)
        {
            right[0][i] = residual[i] / scale;
            left[0][i] = right[0][i];
        }

        var alphas = new List<T>(limit);
        var betas = new List<T> { T.Zero };
        var gammas = new List<T>(limit);
        var transpose = a.Transpose();
        int iter = 0;
        T rnorm = scale;
        for (int j = 0; j < limit; j++)
        {
            T delta = Dot(left[j], right[j]);
            if (T.Abs(delta) <= N<T>(1e-30))
                break;
            var vhat = MatVec(a, right[j], context);
            T alpha = Dot(left[j], vhat) / delta;
            for (int i = 0; i < n; i++)
                vhat[i] -= alpha * right[j][i];
            var what = MatVec(transpose, left[j], context);
            for (int i = 0; i < n; i++)
                what[i] -= alpha * left[j][i];
            if (j > 0)
            {
                T betaPrev = betas[j];
                T gammaPrev = gammas[j - 1];
                for (int i = 0; i < n; i++)
                {
                    vhat[i] -= betaPrev * right[j - 1][i];
                    what[i] -= gammaPrev * left[j - 1][i];
                }
            }

            T inner = Dot(vhat, what);
            alphas.Add(alpha);
            iter = j + 1;
            if (T.Abs(inner) <= N<T>(1e-30) * (Norm2(vhat) * Norm2(what) + T.One))
            {
                gammas.Add(T.Zero);
                ApplyProjected(right, alphas, betas, gammas, scale, origin, x);
                rnorm = ResidualNorm(a, x, b, context);
                history.Add(rnorm);
                break;
            }

            T gamma = T.Sqrt(T.Abs(inner));
            T beta = gamma == T.Zero ? T.Zero : inner / gamma;
            gammas.Add(gamma);
            betas.Add(beta);
            ApplyProjected(right, alphas, betas, gammas, scale, origin, x);
            rnorm = ResidualNorm(a, x, b, context);
            history.Add(rnorm);
            if (rnorm <= tol || RelativeResidual(rnorm, bnorm) <= tol || rnorm <= N<T>(1e-12) * (bnorm + T.One))
                return KrylovDone(x, 0, rnorm, RelativeResidual(rnorm, bnorm), iter, history);
            if (j + 1 == limit || gamma == T.Zero || beta == T.Zero)
                break;
            right[j + 1] = new T[n];
            left[j + 1] = new T[n];
            for (int i = 0; i < n; i++)
            {
                right[j + 1][i] = vhat[i] / gamma;
                left[j + 1][i] = what[i] / beta;
            }
        }

        bool converged = rnorm <= N<T>(1e-5) * (bnorm + T.One) || rnorm <= tol || RelativeResidual(rnorm, bnorm) <= tol;
        return KrylovDone(x, converged ? 0 : 1, rnorm, RelativeResidual(rnorm, bnorm), iter, history);
    }

    static void ApplyProjected<T>(T[][] right, List<T> alphas, List<T> betas, List<T> gammas, T scale, T[] origin, T[] x)
        where T : struct, IFloatingPointIeee754<T>
    {
        var y = ProjectedLeastSquares(alphas, betas, gammas, scale, symmetric: false);
        Array.Copy(origin, x, x.Length);
        for (int col = 0; col < y.Length; col++)
            for (int i = 0; i < x.Length; i++)
                x[i] += right[col][i] * y[col];
    }

    static T ResidualNorm<T>(Matrix<T> a, T[] x, T[] b, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var ax = MatVec(a, x, context);
        var residual = new T[b.Length];
        for (int i = 0; i < b.Length; i++)
            residual[i] = b[i] - ax[i];
        return Norm2(residual);
    }

    static T[] ProjectedLeastSquares<T>(List<T> alphas, List<T> betas, List<T>? gammas, T scale, bool symmetric)
        where T : struct, IFloatingPointIeee754<T>
    {
        int m = alphas.Count;
        int rows = m + 1;
        var matrix = new Matrix<T>(rows, m);
        for (int i = 0; i < m; i++)
        {
            matrix[i, i] = alphas[i];
            matrix[i + 1, i] = symmetric ? betas[i] : gammas![i];
            if (symmetric)
            {
                if (i > 0)
                    matrix[i - 1, i] = betas[i - 1];
            }
            else if (i > 0)
            {
                matrix[i - 1, i] = betas[i];
            }
        }

        var rhs = new Matrix<T>(rows, 1);
        rhs[0, 0] = scale;
        var solved = RectangularSolve(matrix, rhs);
        var y = new T[m];
        for (int i = 0; i < m; i++)
            y[i] = solved[i, 0];
        return y;
    }

    /// <summary>
    /// Minimizes ||A x - b|| by LSQR, which applies Golub-Kahan bidiagonalization.
    /// Matrix-vector products follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries and the solution.</typeparam>
    /// <param name="a">Coefficient matrix A. The matrix may be rectangular.</param>
    /// <param name="b">Right-hand side, with one entry per row of <paramref name="a"/>.</param>
    /// <param name="maxIterations">Maximum iterations. Zero or a negative value uses max(20, 4 times the column count).</param>
    /// <param name="tolerance">Residual tolerance. Null uses the square root of the smallest positive value of <typeparamref name="T"/>.</param>
    /// <param name="context">Execution policy for matrix-vector products. Null uses the ambient context.</param>
    /// <param name="initialGuess">Starting vector, with one entry per column of <paramref name="a"/>. Null starts from zero.</param>
    /// <returns>Approximate least-squares solution, residual history, and convergence flag.</returns>
    public static KrylovResult<T> Lsqr<T>(Matrix<T> a, T[] b, int maxIterations = 0, T? tolerance = null, ComputingContext? context = null, T[]? initialGuess = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int m = a.Rows, n = a.Columns;
        if (maxIterations <= 0) maxIterations = Math.Max(20, n * 4);
        T tol = tolerance ?? T.Sqrt(T.Epsilon);
        var at = a.Transpose();
        var x0 = initialGuess is null ? new T[n] : (T[])initialGuess.Clone();
        var ax0 = MatVec(a, x0, context);
        var u = new T[m];
        for (int i = 0; i < m; i++)
            u[i] = b[i] - ax0[i];
        T beta = Norm2(u);
        if (beta > T.Zero)
            for (int i = 0; i < m; i++)
                u[i] /= beta;
        var v = MatVec(at, u, context);
        T alpha = Norm2(v);
        if (alpha > T.Zero)
            for (int i = 0; i < n; i++)
                v[i] /= alpha;
        var w = (T[])v.Clone();
        var x = (T[])x0.Clone();
        T rhobar = alpha, phibar = beta;
        int iter = 0;
        T residual = beta;
        var history = new List<T> { residual };
        for (; iter < maxIterations && residual > tol; iter++)
        {
            var av = MatVec(a, v, context);
            for (int i = 0; i < m; i++)
                u[i] = av[i] - alpha * u[i];
            beta = Norm2(u);
            if (beta > T.Zero)
                for (int i = 0; i < m; i++)
                    u[i] /= beta;
            var atu = MatVec(at, u, context);
            for (int i = 0; i < n; i++)
                v[i] = atu[i] - beta * v[i];
            alpha = Norm2(v);
            if (alpha > T.Zero)
                for (int i = 0; i < n; i++)
                    v[i] /= alpha;
            T rho = T.Sqrt(rhobar * rhobar + beta * beta);
            T c = rhobar / rho;
            T s = beta / rho;
            T theta = s * alpha;
            rhobar = -c * alpha;
            T phi = c * phibar;
            phibar = s * phibar;
            for (int i = 0; i < n; i++)
            {
                x[i] += (phi / rho) * w[i];
                w[i] = v[i] - (theta / rho) * w[i];
            }

            residual = T.Abs(phibar);
            history.Add(residual);
        }

        return KrylovDone(x, residual <= tol ? 0 : 1, residual, residual, iter, history);
    }
}
