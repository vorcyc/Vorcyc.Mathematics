using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus.Optimization;

public static partial class ConstrainedOptimizers
{
    static OptimizationResult<T> RunSequentialQuadratic<T>(
        MultiVariableFunction<T> objective,
        T[] initial,
        Func<T[], T[]>? inequalities,
        int maxIterations,
        ComputingContext? context,
        Func<T[], T[]>? equalities,
        Matrix<T>? linearInequality,
        T[]? linearInequalityRhs,
        Matrix<T>? linearEquality,
        T[]? linearEqualityRhs,
        T[]? lower,
        T[]? upper)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = initial.Length;
        var x = (T[])initial.Clone();
        ProjectBox(x, lower, upper);
        var hessian = new T[n * n];
        for (int i = 0; i < n; i++)
            hessian[i * n + i] = T.One;
        T penalty = T.One;
        bool reset = false;
        int status = 0;
        for (int iter = 0; iter < maxIterations; iter++)
        {
            T f = objective(x);
            T[] gradient = ObjectiveGradient(objective, x, f, context);
            var sample = SampleConstraints(x, inequalities, equalities, linearInequality, linearInequalityRhs, linearEquality, linearEqualityRhs);
            T violation = Violation(sample.Inequality, sample.Equality);
            T[] jacobian = ConstraintJacobian(x, sample, inequalities, equalities, linearInequality, linearEquality, context);
            var qp = QuadraticStepDetailed(hessian, gradient, sample, jacobian, x, lower, upper);
            if (qp.Flag == ProgramResult.Nonconvex && !reset)
            {
                Array.Clear(hessian);
                for (int i = 0; i < n; i++)
                    hessian[i * n + i] = T.One;
                reset = true;
                iter--;
                continue;
            }

            T[] step = qp.Step;
            T stepNorm = VectorNorm(step);
            if (stepNorm <= N<T>(1e-8) * (T.One + VectorNorm(x)) && violation <= N<T>(1e-6))
            {
                status = 1;
                break;
            }

            T mu = T.Max(penalty, InfNorm(qp.Multipliers) + N<T>(1e-8));
            T slope = Dot(gradient, step) - mu * violation;
            T alpha = T.One;
            var trial = new T[n];
            var best = (T[])x.Clone();
            T bestPhi = f + mu * violation;
            bool accepted = false;
            for (int back = 0; back < 24 && alpha >= N<T>(1e-10); back++)
            {
                for (int i = 0; i < n; i++)
                    trial[i] = x[i] + alpha * step[i];
                ProjectBox(trial, lower, upper);
                T fTrial = objective(trial);
                var trialSample = SampleConstraints(trial, inequalities, equalities, linearInequality, linearInequalityRhs, linearEquality, linearEqualityRhs);
                T trialViol = Violation(trialSample.Inequality, trialSample.Equality);
                T phi = fTrial + mu * trialViol;
                T required = slope < T.Zero ? bestPhi + N<T>(1e-4) * alpha * slope : bestPhi - N<T>(1e-12) * (T.One + T.Abs(bestPhi));
                if (phi <= required || (phi < bestPhi && trialViol <= violation + N<T>(1e-6)))
                {
                    Array.Copy(trial, best, n);
                    bestPhi = phi;
                    accepted = true;
                    break;
                }

                alpha *= N<T>(0.5);
            }

            if (!accepted)
            {
                if (!reset)
                {
                    Array.Clear(hessian);
                    for (int i = 0; i < n; i++)
                        hessian[i * n + i] = T.One;
                    reset = true;
                    continue;
                }

                status = violation <= N<T>(1e-6) ? 0 : -2;
                break;
            }

            reset = false;
            var s = new T[n];
            for (int i = 0; i < n; i++)
                s[i] = best[i] - x[i];
            if (VectorNorm(s) > T.Zero)
            {
                T fNew = objective(best);
                T[] gNew = ObjectiveGradient(objective, best, fNew, context);
                var newSample = SampleConstraints(best, inequalities, equalities, linearInequality, linearInequalityRhs, linearEquality, linearEqualityRhs);
                T[] newJacobian = ConstraintJacobian(best, newSample, inequalities, equalities, linearInequality, linearEquality, context);
                T[] multipliers = qp.Multipliers.Length == sample.Inequality.Length + sample.Equality.Length
                    ? qp.Multipliers
                    : Multipliers(hessian, gradient, step, jacobian, sample);
                T[] y = LagrangianGradient(gNew, newJacobian, multipliers);
                T[] gOld = LagrangianGradient(gradient, jacobian, multipliers);
                for (int i = 0; i < n; i++)
                    y[i] -= gOld[i];
                DampedBfgs(hessian, s, y, n);
            }

            penalty = mu;
            x = best;
            if (VectorNorm(s) <= N<T>(1e-8) * (T.One + VectorNorm(x)))
            {
                status = 1;
                break;
            }
        }

        return new OptimizationResult<T> { Point = x, Objective = objective(x), Status = status == 0 && iterDone(x) ? 1 : status };

        bool iterDone(T[] point) => T.IsFinite(objective(point));
    }

    readonly record struct ConstraintSample<T>(T[] Inequality, T[] Equality);

    static ConstraintSample<T> SampleConstraints<T>(
        T[] x, Func<T[], T[]>? inequalities, Func<T[], T[]>? equalities,
        Matrix<T>? linearInequality, T[]? linearInequalityRhs, Matrix<T>? linearEquality, T[]? linearEqualityRhs)
        where T : struct, IFloatingPointIeee754<T>
    {
        T[] nlI = inequalities?.Invoke(x) ?? [];
        T[] nlE = equalities?.Invoke(x) ?? [];
        int linearRows = linearInequality?.Rows ?? 0;
        int linearEq = linearEquality?.Rows ?? 0;
        var ineq = new T[linearRows + nlI.Length];
        for (int row = 0; row < linearRows; row++)
        {
            T sum = T.Zero;
            for (int col = 0; col < x.Length; col++)
                sum += linearInequality![row, col] * x[col];
            ineq[row] = sum - linearInequalityRhs![row];
        }

        Array.Copy(nlI, 0, ineq, linearRows, nlI.Length);
        var eq = new T[linearEq + nlE.Length];
        for (int row = 0; row < linearEq; row++)
        {
            T sum = T.Zero;
            for (int col = 0; col < x.Length; col++)
                sum += linearEquality![row, col] * x[col];
            eq[row] = sum - linearEqualityRhs![row];
        }

        Array.Copy(nlE, 0, eq, linearEq, nlE.Length);
        return new ConstraintSample<T>(ineq, eq);
    }

    static T[] ConstraintJacobian<T>(
        T[] x, ConstraintSample<T> sample, Func<T[], T[]>? inequalities, Func<T[], T[]>? equalities,
        Matrix<T>? linearInequality, Matrix<T>? linearEquality, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        int rows = sample.Inequality.Length + sample.Equality.Length;
        var jacobian = new T[rows * n];
        int linearRows = linearInequality?.Rows ?? 0;
        int linearEq = linearEquality?.Rows ?? 0;
        ComputingContextExecution.ForEach(context, 0, n, col =>
        {
            for (int row = 0; row < linearRows; row++)
                jacobian[col * rows + row] = linearInequality![row, col];
            for (int row = 0; row < linearEq; row++)
                jacobian[col * rows + sample.Inequality.Length + row] = linearEquality![row, col];
        }, workPerItem: linearRows + linearEq);

        int nlI = inequalities is null ? 0 : sample.Inequality.Length - linearRows;
        int nlE = equalities is null ? 0 : sample.Equality.Length - linearEq;
        if (nlI + nlE == 0)
            return jacobian;
        ComputingContextExecution.ForEach(context, 0, n, col =>
        {
            T step = N<T>(1e-6) * T.Max(T.One, T.Abs(x[col]));
            var shifted = (T[])x.Clone();
            shifted[col] += step;
            if (inequalities is not null)
            {
                T[] cShift = inequalities(shifted);
                for (int row = 0; row < cShift.Length; row++)
                    jacobian[col * rows + linearRows + row] = (cShift[row] - sample.Inequality[linearRows + row]) / step;
            }

            if (equalities is not null)
            {
                T[] eShift = equalities(shifted);
                for (int row = 0; row < eShift.Length; row++)
                    jacobian[col * rows + sample.Inequality.Length + linearEq + row] = (eShift[row] - sample.Equality[linearEq + row]) / step;
            }
        }, workPerItem: n);

        return jacobian;
    }

    static T[] QuadraticStep<T>(T[] hessian, T[] gradient, ConstraintSample<T> sample, T[] jacobian, T[] x, T[]? lower, T[]? upper)
        where T : struct, IFloatingPointIeee754<T>
        => QuadraticStepDetailed(hessian, gradient, sample, jacobian, x, lower, upper).Step;

    static (T[] Step, T[] Multipliers, T Elastic, int Flag) QuadraticStepDetailed<T>(
        T[] hessian, T[] gradient, ConstraintSample<T> sample, T[] jacobian, T[] x, T[]? lower, T[]? upper)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        int nI = sample.Inequality.Length;
        int nE = sample.Equality.Length;
        T[]? dLower = ShiftBound(lower, x);
        T[]? dUpper = ShiftBound(upper, x);
        int sourceRows = nI + nE;
        T[]? ineqJ = nI == 0 ? null : SliceRows(jacobian, sourceRows, 0, nI, n);
        T[]? eqJ = nE == 0 ? null : SliceRows(jacobian, sourceRows, nI, nE, n);
        var direct = QuadraticProgram<T>.Minimize(
            hessian, gradient, ineqJ, nI, nI == 0 ? null : Negate(sample.Inequality),
            eqJ, nE, nE == 0 ? null : Negate(sample.Equality),
            dLower, dUpper, N<T>(1e-8), Math.Max(80, 20 * (n + nI + nE)));
        if (direct.X.Length == n && direct.ExitFlag is ProgramResult.Optimal or ProgramResult.IterationLimit)
            return (direct.X, Multipliers(hessian, gradient, direct.X, jacobian, sample), T.Zero, direct.ExitFlag);
        if (direct.ExitFlag == ProgramResult.Nonconvex)
            return (direct.X.Length == n ? direct.X : new T[n], [], T.PositiveInfinity, ProgramResult.Nonconvex);
        return ElasticStep(hessian, gradient, sample, jacobian, dLower, dUpper);
    }

    static T[]? ShiftBound<T>(T[]? bound, T[] x) where T : struct, IFloatingPointIeee754<T>
    {
        if (bound is null)
            return null;
        var shift = new T[x.Length];
        for (int i = 0; i < x.Length; i++)
            shift[i] = bound[i] - x[i];
        return shift;
    }

    static T[] Negate<T>(T[] value) where T : struct, IFloatingPointIeee754<T>
    {
        var copy = new T[value.Length];
        for (int i = 0; i < value.Length; i++)
            copy[i] = -value[i];
        return copy;
    }

    static T[] SliceRows<T>(T[] jacobian, int sourceRows, int skip, int rows, int n)
    {
        var slice = new T[rows * n];
        for (int col = 0; col < n; col++)
        for (int row = 0; row < rows; row++)
            slice[col * rows + row] = jacobian[col * sourceRows + skip + row];
        return slice;
    }

    static (T[] Step, T[] Multipliers, T Elastic, int Flag) ElasticStep<T>(
        T[] hessian, T[] gradient, ConstraintSample<T> sample, T[] jacobian, T[]? dLower, T[]? dUpper)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = gradient.Length;
        int nI = sample.Inequality.Length;
        int nE = sample.Equality.Length;
        int width = n + nI + 2 * nE;
        var h = new T[width * width];
        for (int col = 0; col < n; col++)
        for (int row = 0; row < n; row++)
            h[col * width + row] = hessian[col * n + row];
        for (int i = n; i < width; i++)
            h[i * width + i] = N<T>(1e-6);
        var linear = new T[width];
        Array.Copy(gradient, linear, n);
        T rho = T.Max(N<T>(10), N<T>(10) * (T.One + InfNorm(gradient)));
        for (int i = n; i < width; i++)
            linear[i] = rho;
        var ineq = new T[nI * width];
        var ineqRhs = new T[nI];
        for (int row = 0; row < nI; row++)
        {
            for (int col = 0; col < n; col++)
                ineq[col * nI + row] = jacobian[col * (nI + nE) + row];
            ineq[(n + row) * nI + row] = -T.One;
            ineqRhs[row] = -sample.Inequality[row];
        }

        var eq = new T[nE * width];
        var eqRhs = new T[nE];
        for (int row = 0; row < nE; row++)
        {
            for (int col = 0; col < n; col++)
                eq[col * nE + row] = jacobian[col * (nI + nE) + nI + row];
            eq[(n + nI + row) * nE + row] = -T.One;
            eq[(n + nI + nE + row) * nE + row] = T.One;
            eqRhs[row] = -sample.Equality[row];
        }

        var lo = new T[width];
        var hi = new T[width];
        Array.Fill(hi, T.PositiveInfinity);
        Array.Fill(lo, T.NegativeInfinity);
        for (int i = 0; i < n; i++)
        {
            lo[i] = dLower is null ? T.NegativeInfinity : dLower[i];
            hi[i] = dUpper is null ? T.PositiveInfinity : dUpper[i];
        }

        for (int i = n; i < width; i++)
            lo[i] = T.Zero;

        var solved = QuadraticProgram<T>.Minimize(
            h, linear, nI == 0 ? null : ineq, nI, nI == 0 ? null : ineqRhs,
            nE == 0 ? null : eq, nE, nE == 0 ? null : eqRhs,
            lo, hi, N<T>(1e-8), Math.Max(100, 25 * width));
        if (solved.X.Length < n)
            return (new T[n], [], T.PositiveInfinity, solved.ExitFlag);
        var step = new T[n];
        Array.Copy(solved.X, step, n);
        T slack = T.Zero;
        for (int i = n; i < solved.X.Length; i++)
            slack += T.Abs(solved.X[i]);
        return (step, Multipliers(hessian, gradient, step, jacobian, sample), slack, solved.ExitFlag);
    }


    static T[] Multipliers<T>(T[] hessian, T[] gradient, T[] step, T[] jacobian, ConstraintSample<T> sample)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = gradient.Length;
        int nI = sample.Inequality.Length;
        int nE = sample.Equality.Length;
        var lambda = new T[nI + nE];
        if (lambda.Length == 0)
            return lambda;
        var rhs = new T[n];
        for (int i = 0; i < n; i++)
        {
            T acc = gradient[i];
            for (int col = 0; col < n; col++)
                acc += hessian[col * n + i] * step[col];
            rhs[i] = -acc;
        }

        var gram = new T[lambda.Length * lambda.Length];
        var proj = new T[lambda.Length];
        for (int c = 0; c < lambda.Length; c++)
        {
            for (int i = 0; i < n; i++)
                proj[c] += jacobian[i * lambda.Length + c] * rhs[i];
            for (int r = 0; r < lambda.Length; r++)
            {
                T dot = T.Zero;
                for (int i = 0; i < n; i++)
                    dot += jacobian[i * lambda.Length + r] * jacobian[i * lambda.Length + c];
                gram[c * lambda.Length + r] = dot;
            }

            gram[c * lambda.Length + c] += N<T>(1e-12);
        }

        if (SolveDense(gram, proj, lambda, lambda.Length))
            return lambda;
        return new T[lambda.Length];
    }

    static T MultiplierScale<T>(T[] gradient, T[] hessian, T[] step, T[] jacobian, ConstraintSample<T> sample)
        where T : struct, IFloatingPointIeee754<T>
    {
        T[] multipliers = Multipliers(hessian, gradient, step, jacobian, sample);
        return InfNorm(multipliers);
    }

    static T[] LagrangianGradient<T>(T[] gradient, T[] jacobian, T[] multipliers) where T : struct, IFloatingPointIeee754<T>
    {
        int n = gradient.Length;
        var result = (T[])gradient.Clone();
        if (multipliers.Length == 0 || jacobian.Length < multipliers.Length * n)
            return result;
        for (int col = 0; col < n; col++)
        {
            for (int row = 0; row < multipliers.Length; row++)
                result[col] += jacobian[col * multipliers.Length + row] * multipliers[row];
        }

        return result;
    }

    static void DampedBfgs<T>(T[] hessian, T[] s, T[] y, int n) where T : struct, IFloatingPointIeee754<T>
    {
        var bs = new T[n];
        for (int col = 0; col < n; col++)
        for (int row = 0; row < n; row++)
            bs[row] += hessian[col * n + row] * s[col];
        T sBs = Dot(s, bs);
        T sTy = Dot(s, y);
        if (!(sBs > N<T>(1e-14)))
            return;
        if (sTy < N<T>(0.2) * sBs)
        {
            T theta = N<T>(0.8) * sBs / (sBs - sTy);
            for (int i = 0; i < n; i++)
                y[i] = theta * y[i] + (T.One - theta) * bs[i];
            sTy = Dot(s, y);
        }

        if (!(sTy > N<T>(1e-14)))
            return;
        for (int col = 0; col < n; col++)
        for (int row = 0; row < n; row++)
            hessian[col * n + row] += y[row] * y[col] / sTy - bs[row] * bs[col] / sBs;
    }

    static T[] ObjectiveGradient<T>(MultiVariableFunction<T> objective, T[] x, T f, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var g = new T[x.Length];
        ComputingContextExecution.ForEach(context, 0, x.Length, i =>
        {
            T step = N<T>(1e-6) * T.Max(T.One, T.Abs(x[i]));
            var shifted = (T[])x.Clone();
            shifted[i] += step;
            g[i] = (objective(shifted) - f) / step;
        }, workPerItem: x.Length);

        return g;
    }

    static T Violation<T>(T[] inequality, T[] equality) where T : struct, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 0; i < inequality.Length; i++)
            sum += T.Max(inequality[i], T.Zero);
        for (int i = 0; i < equality.Length; i++)
            sum += T.Abs(equality[i]);
        return sum;
    }

    static OptimizationResult<T> RunTrustReflect<T>(
        MultiVariableFunction<T> objective, T[] initial, T[] lower, T[] upper, int maxIterations, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = initial.Length;
        var x = (T[])initial.Clone();
        Project(x, lower, upper);
        T f = objective(x);
        T delta = T.One;
        int status = 0;
        for (int iter = 0; iter < maxIterations; iter++)
        {
            T[] g = Gradient(objective, x, context);
            var h = FiniteHessian(objective, x, context);
            T projected = ProjectedGradient(x, g, lower, upper);
            if (projected <= N<T>(1e-8))
            {
                status = 1;
                break;
            }

            bool accepted = false;
            T mu = N<T>(1e-8);
            for (int attempt = 0; attempt < 16; attempt++)
            {
                var system = (T[])h.Clone();
                for (int i = 0; i < n; i++)
                    system[i * n + i] += mu;
                var rhs = new T[n];
                for (int i = 0; i < n; i++)
                    rhs[i] = -g[i];
                var step = new T[n];
                if (!SolveDense(system, rhs, step, n))
                {
                    mu = mu == T.Zero ? N<T>(1e-6) : mu * N<T>(10);
                    continue;
                }

                T norm = VectorNorm(step);
                if (norm > delta && norm > T.Zero)
                {
                    T scale = delta / norm;
                    for (int i = 0; i < n; i++)
                        step[i] *= scale;
                }

                var trial = new T[n];
                for (int i = 0; i < n; i++)
                    trial[i] = x[i] + step[i];
                Project(trial, lower, upper);
                T move = T.Zero;
                for (int i = 0; i < n; i++)
                    move += (trial[i] - x[i]) * (trial[i] - x[i]);
                move = T.Sqrt(move);
                T fTrial = objective(trial);
                if (fTrial <= f + N<T>(1e-14) * (T.One + T.Abs(f)))
                {
                    T drop = f - fTrial;
                    T predicted = Predicted(g, h, step, n);
                    if (drop < N<T>(0.25) * predicted)
                        delta = T.Max(N<T>(1e-8), delta * N<T>(0.25));
                    else if (drop > N<T>(0.75) * T.Max(N<T>(1e-16), predicted))
                        delta = T.Min(N<T>(1e3), delta * N<T>(2));
                    x = trial;
                    f = fTrial;
                    accepted = true;
                    if (drop <= N<T>(1e-8) * (T.One + T.Abs(f)) && move <= N<T>(1e-8))
                        status = 1;
                    break;
                }

                delta = T.Max(N<T>(1e-8), delta * N<T>(0.25));
                mu = mu == T.Zero ? N<T>(1e-6) : mu * N<T>(10);
            }

            if (!accepted)
            {
                status = projected <= N<T>(1e-7) ? 1 : 0;
                break;
            }

            if (status == 1)
                break;
        }

        return new OptimizationResult<T> { Point = x, Objective = f, Status = status == 0 ? 1 : status };
    }

    static T[] FiniteHessian<T>(MultiVariableFunction<T> objective, T[] x, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        var h = new T[n * n];
        T[] g0 = Gradient(objective, x, context);
        ComputingContextExecution.ForEach(context, 0, n, col =>
        {
            T step = N<T>(1e-6) * T.Max(T.One, T.Abs(x[col]));
            var shifted = (T[])x.Clone();
            shifted[col] += step;
            T[] g1 = Gradient(objective, shifted, context);
            for (int row = 0; row < n; row++)
                h[col * n + row] = (g1[row] - g0[row]) / step;
        }, workPerItem: (long)n * n);

        ComputingContextExecution.ForEach(context, 0, n, col =>
        {
            for (int row = col + 1; row < n; row++)
            {
                T avg = N<T>(0.5) * (h[col * n + row] + h[row * n + col]);
                h[col * n + row] = avg;
                h[row * n + col] = avg;
            }
        }, workPerItem: n);

        return h;
    }

    static T ProjectedGradient<T>(T[] x, T[] g, T[] lower, T[] upper) where T : struct, IFloatingPointIeee754<T>
    {
        T peak = T.Zero;
        for (int i = 0; i < x.Length; i++)
        {
            T value = g[i];
            if (x[i] <= lower[i] + N<T>(1e-12) && value > T.Zero)
                value = T.Zero;
            if (x[i] >= upper[i] - N<T>(1e-12) && value < T.Zero)
                value = T.Zero;
            peak = T.Max(peak, T.Abs(value));
        }

        return peak;
    }

    static T Predicted<T>(T[] g, T[] h, T[] step, int n) where T : struct, IFloatingPointIeee754<T>
    {
        T linear = T.Zero;
        T quad = T.Zero;
        for (int i = 0; i < n; i++)
        {
            linear += g[i] * step[i];
            for (int j = 0; j < n; j++)
                quad += step[i] * h[j * n + i] * step[j];
        }

        return -(linear + N<T>(0.5) * quad);
    }

    static OptimizationResult<T> RunBoundedLeastSquares<T>(
        VectorFieldFunction<T> residuals, int residualCount, T[] initial, T[] lower, T[] upper, int maxIterations)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = initial.Length;
        var x = (T[])initial.Clone();
        Project(x, lower, upper);
        var r = new T[residualCount];
        residuals(x, r);
        T cost = Cost(r);
        T lambda = N<T>(1e-3);
        var best = (T[])x.Clone();
        T bestCost = cost;
        int status = 0;
        for (int iter = 0; iter < maxIterations; iter++)
        {
            var jacobian = new T[residualCount * n];
            for (int j = 0; j < n; j++)
            {
                if (lower[j] == upper[j])
                    continue;
                T step = N<T>(1e-6) * T.Max(T.One, T.Abs(x[j]));
                var shifted = (T[])x.Clone();
                shifted[j] += step;
                Project(shifted, lower, upper);
                var rp = new T[residualCount];
                residuals(shifted, rp);
                T used = shifted[j] - x[j];
                if (used == T.Zero)
                    used = step;
                for (int i = 0; i < residualCount; i++)
                    jacobian[j * residualCount + i] = (rp[i] - r[i]) / used;
            }

            var gradient = new T[n];
            for (int j = 0; j < n; j++)
            {
                T sum = T.Zero;
                for (int i = 0; i < residualCount; i++)
                    sum += jacobian[j * residualCount + i] * r[i];
                gradient[j] = sum;
            }

            if (InfNorm(gradient) <= N<T>(1e-8))
            {
                status = 1;
                break;
            }

            bool accepted = false;
            for (int inner = 0; inner < 12; inner++)
            {
                var normal = new T[n * n];
                for (int col = 0; col < n; col++)
                {
                    for (int row = 0; row < n; row++)
                    {
                        T sum = T.Zero;
                        for (int i = 0; i < residualCount; i++)
                            sum += jacobian[row * residualCount + i] * jacobian[col * residualCount + i];
                        normal[col * n + row] = sum;
                    }

                    T diag = normal[col * n + col];
                    normal[col * n + col] = diag + lambda * (diag + N<T>(1e-12));
                }

                var rhs = new T[n];
                for (int i = 0; i < n; i++)
                    rhs[i] = -gradient[i];
                var step = new T[n];
                if (!SolveDense(normal, rhs, step, n))
                {
                    lambda = T.Min(lambda * N<T>(10), N<T>(1e12));
                    continue;
                }

                for (int j = 0; j < n; j++)
                {
                    if (lower[j] == upper[j])
                        step[j] = T.Zero;
                }

                var trial = new T[n];
                for (int j = 0; j < n; j++)
                    trial[j] = x[j] + step[j];
                Project(trial, lower, upper);
                T moved = T.Zero, size = T.Zero;
                for (int j = 0; j < n; j++)
                {
                    moved = T.Max(moved, T.Abs(trial[j] - x[j]));
                    size = T.Max(size, T.Abs(x[j]));
                }

                var next = new T[residualCount];
                residuals(trial, next);
                T nextCost = Cost(next);
                if (nextCost < cost)
                {
                    Array.Copy(trial, x, n);
                    Array.Copy(next, r, residualCount);
                    cost = nextCost;
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        best = (T[])x.Clone();
                    }

                    lambda = T.Max(lambda / N<T>(10), N<T>(1e-12));
                    accepted = true;
                    if (moved <= N<T>(1e-8) * (T.One + size) || InfNorm(gradient) <= N<T>(1e-8))
                        status = 1;
                    break;
                }

                lambda = T.Min(lambda * N<T>(10), N<T>(1e12));
                if (lambda >= N<T>(1e12))
                    break;
            }

            if (!accepted || status == 1)
                break;
        }

        return new OptimizationResult<T> { Point = status == 1 ? x : best, Objective = status == 1 ? cost : bestCost, Status = status == 0 ? 1 : status };
    }

    static void ProjectBox<T>(T[] x, T[]? lower, T[]? upper) where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = 0; i < x.Length; i++)
        {
            if (lower is not null && x[i] < lower[i])
                x[i] = lower[i];
            if (upper is not null && x[i] > upper[i])
                x[i] = upper[i];
        }
    }

    static bool SolveDense<T>(T[] columnMajor, T[] rhs, T[] destination, int n) where T : struct, IFloatingPointIeee754<T>
    {
        var work = (T[])columnMajor.Clone();
        var b = (T[])rhs.Clone();
        for (int col = 0; col < n; col++)
        {
            int best = col;
            T bestAbs = T.Abs(work[col * n + col]);
            for (int row = col + 1; row < n; row++)
            {
                T candidate = T.Abs(work[col * n + row]);
                if (candidate > bestAbs)
                {
                    bestAbs = candidate;
                    best = row;
                }
            }

            if (!(bestAbs > T.Zero))
                return false;
            if (best != col)
            {
                for (int c = 0; c < n; c++)
                    (work[c * n + col], work[c * n + best]) = (work[c * n + best], work[c * n + col]);
                (b[col], b[best]) = (b[best], b[col]);
            }

            T diag = work[col * n + col];
            for (int row = col + 1; row < n; row++)
            {
                T factor = work[col * n + row] / diag;
                for (int c = col + 1; c < n; c++)
                    work[c * n + row] -= factor * work[c * n + col];
                b[row] -= factor * b[col];
            }
        }

        for (int row = n - 1; row >= 0; row--)
        {
            T sum = b[row];
            for (int col = row + 1; col < n; col++)
                sum -= work[col * n + row] * destination[col];
            if (work[row * n + row] == T.Zero)
                return false;
            destination[row] = sum / work[row * n + row];
        }

        for (int i = 0; i < n; i++)
        {
            if (!T.IsFinite(destination[i]))
                return false;
        }

        return true;
    }

    static T Dot<T>(T[] a, T[] b) where T : struct, IFloatingPointIeee754<T> => CalculusVectorOps.Dot(a, b);

    static T VectorNorm<T>(T[] value) where T : struct, IFloatingPointIeee754<T> => CalculusVectorOps.Norm(value);

    static T InfNorm<T>(T[] value) where T : struct, IFloatingPointIeee754<T>
    {
        T peak = T.Zero;
        for (int i = 0; i < value.Length; i++)
            peak = T.Max(peak, T.Abs(value[i]));
        return peak;
    }
}
