using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus;

/// <summary>One-dimensional parabolic equation, rectangle Poisson equation, and one-dimensional wave equation.</summary>
public static partial class PartialDifferentialEquations
{
    static T N<T>(double value) where T : INumberBase<T> => T.CreateTruncating(value);

    static T UnitRoundoff<T>() where T : struct, IFloatingPointIeee754<T>
    {
        T eps = T.One;
        T half = N<T>(0.5);
        while (T.One + eps * half != T.One)
            eps *= half;
        return eps;
    }

    /// <summary>
    /// Integrates c u_t = x^(-m) (x^m f)_x + s on one space dimension by the method of lines.
    /// The semi-discrete system is advanced by the variable-order numerical differentiation formula.
    /// A boundary whose flux coefficient q is zero is algebraic. The symmetry index m is 0, 1, or 2.
    /// The returned field is indexed as [time][node * components + component], including both boundaries.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the mesh, the times, and the field.</typeparam>
    /// <param name="symmetry">Symmetry index m: 0 for slab, 1 for cylindrical, 2 for spherical.</param>
    /// <param name="equation">Equation coefficients at (x, t, u, du/dx). Returns capacity c, flux f, and source s, one entry per component.</param>
    /// <param name="initial">Initial state at one mesh node. The returned array has one entry per component.</param>
    /// <param name="boundary">Boundary terms at (xl, ul, xr, ur, t). Returns p and q at the left and right boundaries.</param>
    /// <param name="mesh">Strictly increasing space mesh with at least three points.</param>
    /// <param name="times">Output times, with at least two entries. The first entry is the initial time.</param>
    /// <param name="context">Execution policy for the spatial balance. Null uses the ambient context.</param>
    /// <param name="relativeTolerance">Relative tolerance of the time integrator. Null uses 1e-4.</param>
    /// <param name="absoluteTolerance">Absolute tolerance of the time integrator. Null uses 1e-6.</param>
    /// <param name="maxStep">Largest time step. Null leaves the step unbounded except by the interval.</param>
    /// <returns>Output times and the field at each output time.</returns>
    public static (T[] Time, T[][] Field) Parabolic1D<T>(
        int symmetry,
        Func<T, T, T[], T[], (T[] C, T[] F, T[] S)> equation,
        Func<T, T[]> initial,
        Func<T, T[], T, T[], T, (T[] Pl, T[] Ql, T[] Pr, T[] Qr)> boundary,
        T[] mesh,
        T[] times,
        ComputingContext? context = null,
        T? relativeTolerance = null,
        T? absoluteTolerance = null,
        T? maxStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (symmetry is < 0 or > 2)
            throw new ArgumentException("Parabolic symmetry must be 0, 1, or 2.");
        if (mesh.Length < 3)
            throw new ArgumentException("Parabolic mesh must have at least three points.");
        if (times.Length < 2)
            throw new ArgumentException("Parabolic time span must have at least two points.");
        for (int i = 1; i < mesh.Length; i++)
            if (!(mesh[i] > mesh[i - 1]))
                throw new ArgumentException("Parabolic mesh must be strictly increasing.");

        var sample = initial(mesh[0]);
        int components = sample.Length;
        if (components < 1)
            throw new ArgumentException("Parabolic initial condition must be non-empty.");
        int nodes = mesh.Length;
        var state = new T[nodes * components];
        for (int node = 0; node < nodes; node++)
        {
            var value = node == 0 ? sample : initial(mesh[node]);
            if (value.Length != components)
                throw new InvalidOperationException("Parabolic initial condition changed length.");
            Array.Copy(value, 0, state, node * components, components);
        }

        Enforce(boundary, mesh, times[0], state, components);
        var differential = DifferentialNodes(boundary, mesh, times[0], state, components);
        if (differential.Count == 0)
            throw new InvalidOperationException("Parabolic equation needs at least one differential node.");
        var y0 = Pack(state, differential, components);
        var full = (T[])state.Clone();
        void Field(T t, ReadOnlySpan<T> y, Span<T> dydx)
        {
            Scatter(full, y, differential, components);
            Enforce(boundary, mesh, t, full, components);
            var slope = Spatial(symmetry, equation, boundary, mesh, t, full, components, context);
            var packed = Pack(slope, differential, components);
            packed.CopyTo(dydx);
        }

        var solved = NumericalMethods.AdvancedOdeSolvers.Ndf(
            Field, times[0], y0, times[^1],
            tolerance: relativeTolerance ?? N<T>(1e-4),
            absoluteTolerance: absoluteTolerance ?? N<T>(1e-6),
            outputTimes: times,
            maxStep: maxStep);
        var field = new T[solved.Time.Length][];
        for (int k = 0; k < solved.Time.Length; k++)
        {
            Scatter(full, solved.States[k], differential, components);
            Enforce(boundary, mesh, solved.Time[k], full, components);
            field[k] = (T[])full.Clone();
        }

        return (solved.Time, field);
    }

    static List<int> DifferentialNodes<T>(
        Func<T, T[], T, T[], T, (T[] Pl, T[] Ql, T[] Pr, T[] Qr)> boundary,
        T[] mesh, T time, T[] state, int components)
        where T : struct, IFloatingPointIeee754<T>
    {
        var (_, ql, _, qr) = BoundaryOf(boundary, mesh, time, state, components);
        var nodes = new List<int>();
        for (int node = 0; node < mesh.Length; node++)
        {
            if (node == 0 && Tiny(ql))
                continue;
            if (node == mesh.Length - 1 && Tiny(qr))
                continue;
            nodes.Add(node);
        }

        return nodes;
    }

    static T[] Pack<T>(T[] full, List<int> nodes, int components)
    {
        var state = new T[nodes.Count * components];
        for (int i = 0; i < nodes.Count; i++)
            Array.Copy(full, nodes[i] * components, state, i * components, components);
        return state;
    }

    static void Scatter<T>(T[] full, ReadOnlySpan<T> state, List<int> nodes, int components)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            for (int component = 0; component < components; component++)
                full[nodes[i] * components + component] = state[i * components + component];
        }
    }

    static void Scatter<T>(T[] full, T[] state, List<int> nodes, int components)
        => Scatter(full, state.AsSpan(), nodes, components);

    /// <summary>
    /// Solves -Laplacian(u) = f on a rectangle. The grid is row-major and includes the Dirichlet border.
    /// Interior entries of <paramref name="rhs"/> are the source. Border entries are kept as the Dirichlet data.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the grid values.</typeparam>
    /// <param name="rhs">Row-major grid. Interior entries are the source, and border entries are the Dirichlet values.</param>
    /// <param name="rows">Number of grid rows, including the border.</param>
    /// <param name="cols">Number of grid columns, including the border.</param>
    /// <param name="spacing">Positive grid spacing, the same in both directions.</param>
    /// <param name="context">Execution policy. Null uses the ambient context.</param>
    /// <returns>Row-major solution, including the Dirichlet border.</returns>
    public static T[] Poisson<T>(T[] rhs, int rows, int cols, T spacing, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (rows < 1 || cols < 1 || rhs.Length < rows * cols)
            throw new ArgumentException("Poisson requires a non-empty grid.");
        if (!(spacing > T.Zero) || !T.IsFinite(spacing))
            throw new ArgumentException("Poisson spacing must be a positive finite number.");
        var solution = (T[])rhs.Clone();
        int interiorRows = rows - 2;
        int interiorCols = cols - 2;
        if (interiorRows < 1 || interiorCols < 1)
            return solution;
        int n = interiorRows * interiorCols;
        if (n > 1600)
            throw new ArgumentException("Poisson keeps the interior grid at or below 40 unknowns on a side.");

        var matrix = new Matrix<T>(n, n);
        var load = new T[n];
        T scale = T.One / (spacing * spacing);
        ComputingContextExecution.ForEach(context, 1, rows - 1, row =>
        {
            for (int col = 1; col < cols - 1; col++)
            {
                int id = (row - 1) * interiorCols + (col - 1);
                matrix[id, id] = N<T>(4) * scale;
                load[id] = rhs[row * cols + col];
                Accumulate(matrix, load, rhs, rows, cols, interiorCols, id, row - 1, col, -scale);
                Accumulate(matrix, load, rhs, rows, cols, interiorCols, id, row + 1, col, -scale);
                Accumulate(matrix, load, rhs, rows, cols, interiorCols, id, row, col - 1, -scale);
                Accumulate(matrix, load, rhs, rows, cols, interiorCols, id, row, col + 1, -scale);
            }
        }, workPerItem: cols);
        var interior = matrix.Solve(load);
        ComputingContextExecution.ForEach(context, 1, rows - 1, row =>
        {
            for (int col = 1; col < cols - 1; col++)
                solution[row * cols + col] = interior[(row - 1) * interiorCols + (col - 1)];
        }, workPerItem: cols);
        return solution;
    }

    /// <summary>
    /// Solves (∇² + k²) u = -f with Dirichlet values on the border of a rectangular grid.
    /// </summary>
    public static T[] Helmholtz<T>(T[] rhs, int rows, int cols, T spacing, T waveNumber, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (rows < 3 || cols < 3 || rhs.Length < rows * cols)
            throw new ArgumentException("Helmholtz requires a rectangular grid with an interior.");
        if (!(spacing > T.Zero) || !T.IsFinite(spacing) || !T.IsFinite(waveNumber))
            throw new ArgumentException("Helmholtz spacing and wave number must be finite, and spacing must be positive.");
        int interiorRows = rows - 2;
        int interiorCols = cols - 2;
        if (interiorRows * interiorCols > 1600)
            throw new ArgumentException("The dense solver accepts at most 1600 interior unknowns.");
        var solution = (T[])rhs.Clone();
        var matrix = new Matrix<T>(interiorRows * interiorCols, interiorRows * interiorCols);
        var load = new T[interiorRows * interiorCols];
        T scale = T.One / (spacing * spacing);
        T diagonal = scale * N<T>(4) - waveNumber * waveNumber;
        ComputingContextExecution.ForEach(context, 1, rows - 1, row =>
        {
            for (int col = 1; col < cols - 1; col++)
            {
                int id = (row - 1) * interiorCols + (col - 1);
                load[id] = rhs[row * cols + col];
                matrix[id, id] = diagonal;
                Accumulate(matrix, load, rhs, rows, cols, interiorCols, id, row - 1, col, -scale);
                Accumulate(matrix, load, rhs, rows, cols, interiorCols, id, row + 1, col, -scale);
                Accumulate(matrix, load, rhs, rows, cols, interiorCols, id, row, col - 1, -scale);
                Accumulate(matrix, load, rhs, rows, cols, interiorCols, id, row, col + 1, -scale);
            }
        }, workPerItem: cols);
        T[] interior;
        try
        {
            interior = matrix.Solve(load);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException("The Helmholtz operator is singular for this wave number.", exception);
        }

        ComputingContextExecution.ForEach(context, 1, rows - 1, row =>
        {
            for (int col = 1; col < cols - 1; col++)
                solution[row * cols + col] = interior[(row - 1) * interiorCols + (col - 1)];
        }, workPerItem: cols);
        return solution;
    }

    /// <summary>
    /// Advances u_tt = c^2 u_xx by leapfrog on a uniform mesh. The ends stay at the initial values.
    /// Spatial updates follow <paramref name="context"/>. Time stepping stays sequential.
    /// Field frames are indexed as [time][node].
    /// </summary>
    /// <typeparam name="T">Floating-point type of the mesh, the times, and the field.</typeparam>
    /// <param name="speed">Positive wave speed c.</param>
    /// <param name="x">Uniform, strictly increasing mesh with at least three points.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="t1">Final time. The value must be greater than <paramref name="t0"/>.</param>
    /// <param name="initial">Initial displacement, one value per mesh node.</param>
    /// <param name="initialSpeed">Initial time derivative, one value per mesh node.</param>
    /// <param name="context">Execution policy for spatial updates. Null uses the ambient context.</param>
    /// <returns>Time samples and the displacement at each time.</returns>
    public static (T[] Time, T[][] Field) Wave<T>(T speed, T[] x, T t0, T t1, T[] initial, T[] initialSpeed, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (!(speed > T.Zero) || x.Length < 3 || initial.Length != x.Length || initialSpeed.Length != x.Length)
            throw new ArgumentException("Wave requires a positive speed, a uniform mesh of at least 3 points, and matching initial data.");
        if (!(t1 > t0))
            throw new ArgumentException("Wave end time must be greater than the start time.");
        T dx = x[1] - x[0];
        if (!(dx > T.Zero))
            throw new ArgumentException("Wave mesh must be strictly increasing.");
        T spacingTol = T.Max(N<T>(1e-8), N<T>(64) * UnitRoundoff<T>()) * (T.One + T.Abs(dx));
        for (int i = 2; i < x.Length; i++)
            if (T.Abs((x[i] - x[i - 1]) - dx) > spacingTol)
                throw new ArgumentException("Wave mesh must be uniform.");

        int nx = x.Length;
        T dt = N<T>(0.5) * dx / speed;
        int steps = Math.Max(1, int.CreateSaturating(T.Ceiling((t1 - t0) / dt)));
        if (steps > 20000)
            throw new ArgumentException("Wave time span is too long for the mesh.");
        dt = (t1 - t0) / N<T>(steps);
        T ratio = speed * speed * dt * dt / (dx * dx);
        var previous = (T[])initial.Clone();
        var current = new T[nx];
        ComputingContextExecution.ForEach(context, 1, nx - 1, i =>
        {
            T second = initial[i - 1] - N<T>(2) * initial[i] + initial[i + 1];
            current[i] = initial[i] + dt * initialSpeed[i] + N<T>(0.5) * ratio * second;
        });
        current[0] = initial[0];
        current[^1] = initial[^1];

        var time = new T[steps + 1];
        var field = new T[steps + 1][];
        time[0] = t0;
        field[0] = (T[])previous.Clone();
        time[1] = t0 + dt;
        field[1] = (T[])current.Clone();
        for (int step = 1; step < steps; step++)
        {
            var next = new T[nx];
            next[0] = initial[0];
            next[^1] = initial[^1];
            var before = previous;
            var now = current;
            ComputingContextExecution.ForEach(context, 1, nx - 1, i =>
            {
                next[i] = N<T>(2) * now[i] - before[i] + ratio * (now[i - 1] - N<T>(2) * now[i] + now[i + 1]);
            });
            previous = current;
            current = next;
            time[step + 1] = t0 + N<T>(step + 1) * dt;
            field[step + 1] = (T[])current.Clone();
        }

        return (time, field);
    }

    static void Accumulate<T>(Matrix<T> matrix, T[] load, T[] rhs, int rows, int cols, int interiorCols, int id, int row, int col, T coefficient)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (row <= 0 || col <= 0 || row >= rows - 1 || col >= cols - 1)
        {
            load[id] -= coefficient * rhs[row * cols + col];
            return;
        }

        int neighbor = (row - 1) * interiorCols + (col - 1);
        matrix[id, neighbor] += coefficient;
    }

    static T[] ImplicitStep<T>(
        int symmetry,
        Func<T, T, T[], T[], (T[] C, T[] F, T[] S)> equation,
        Func<T, T[], T, T[], T, (T[] Pl, T[] Ql, T[] Pr, T[] Qr)> boundary,
        T[] mesh,
        T time,
        T[] state,
        int components,
        T dt,
        ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var next = (T[])state.Clone();
        var slope = Spatial(symmetry, equation, boundary, mesh, time + dt, next, components, context);
        for (int i = 0; i < next.Length; i++)
            next[i] = state[i] + dt * slope[i];

        for (int iter = 0; iter < 8; iter++)
        {
            Enforce(boundary, mesh, time + dt, next, components);
            slope = Spatial(symmetry, equation, boundary, mesh, time + dt, next, components, context);
            T change = T.Zero;
            for (int i = 0; i < next.Length; i++)
            {
                T updated = state[i] + dt * slope[i];
                change = T.Max(change, T.Abs(updated - next[i]));
                next[i] = updated;
            }

            if (change < N<T>(1e-12))
                break;
        }

        Enforce(boundary, mesh, time + dt, next, components);
        return next;
    }

    static T[] Spatial<T>(
        int symmetry,
        Func<T, T, T[], T[], (T[] C, T[] F, T[] S)> equation,
        Func<T, T[], T, T[], T, (T[] Pl, T[] Ql, T[] Pr, T[] Qr)> boundary,
        T[] mesh,
        T time,
        T[] state,
        int components,
        ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int nodes = mesh.Length;
        var slope = new T[nodes * components];
        var (pl, ql, pr, qr) = BoundaryOf(boundary, mesh, time, state, components);
        var leftFlux = BoundaryFlux(pl, ql);
        var rightFlux = BoundaryFlux(pr, qr);
        ComputingContextExecution.ForEach(context, 0, nodes, node =>
        {
            if (node == 0 && Tiny(ql))
                return;
            if (node == nodes - 1 && Tiny(qr))
                return;

            T[] fluxL;
            T[] fluxR;
            T faceL;
            T faceR;
            if (node == 0)
            {
                faceL = mesh[0];
                faceR = (mesh[0] + mesh[1]) / N<T>(2);
                fluxL = symmetry > 0 && faceL == T.Zero ? new T[components] : Scale(leftFlux, Pow(T.Max(faceL, T.Zero), symmetry));
                fluxR = MidFlux(symmetry, equation, mesh, time, state, components, 0);
            }
            else if (node == nodes - 1)
            {
                faceL = (mesh[nodes - 2] + mesh[nodes - 1]) / N<T>(2);
                faceR = mesh[nodes - 1];
                fluxL = MidFlux(symmetry, equation, mesh, time, state, components, nodes - 2);
                fluxR = Scale(rightFlux, Pow(T.Max(faceR, T.Zero), symmetry));
            }
            else
            {
                faceL = (mesh[node - 1] + mesh[node]) / N<T>(2);
                faceR = (mesh[node] + mesh[node + 1]) / N<T>(2);
                fluxL = MidFlux(symmetry, equation, mesh, time, state, components, node - 1);
                fluxR = MidFlux(symmetry, equation, mesh, time, state, components, node);
            }

            T weight = Weight(symmetry, faceL, faceR);
            var local = Copy(state, node, components);
            var derivative = Slope(mesh, state, components, node);
            var (capacity, _, source) = equation(mesh[node], time, local, derivative);
            if (capacity.Length != components || source.Length != components)
                throw new InvalidOperationException("Parabolic equation must return capacity, flux, and source with one entry per component.");
            for (int component = 0; component < components; component++)
            {
                if (!(capacity[component] > T.Zero))
                    throw new InvalidOperationException("Parabolic capacity must be positive on differential nodes.");
                slope[node * components + component] = (fluxR[component] - fluxL[component]) / (capacity[component] * weight) + source[component] / capacity[component];
            }
        }, workPerItem: components);

        return slope;
    }

    static T[] MidFlux<T>(int symmetry, Func<T, T, T[], T[], (T[] C, T[] F, T[] S)> equation, T[] mesh, T time, T[] state, int components, int left)
        where T : struct, IFloatingPointIeee754<T>
    {
        int right = left + 1;
        T dx = mesh[right] - mesh[left];
        var midState = new T[components];
        var derivative = new T[components];
        for (int component = 0; component < components; component++)
        {
            T leftValue = state[left * components + component];
            T rightValue = state[right * components + component];
            midState[component] = (leftValue + rightValue) / N<T>(2);
            derivative[component] = (rightValue - leftValue) / dx;
        }

        T mid = (mesh[left] + mesh[right]) / N<T>(2);
        var (_, flux, _) = equation(mid, time, midState, derivative);
        if (flux.Length != components)
            throw new InvalidOperationException("Parabolic flux must have one entry per component.");
        return Scale(flux, Pow(T.Max(mid, T.Zero), symmetry));
    }

    static T Weight<T>(int symmetry, T left, T right) where T : struct, IFloatingPointIeee754<T>
    {
        if (symmetry == 0)
            return right - left;
        return (Pow(T.Max(right, T.Zero), symmetry + 1) - Pow(T.Max(left, T.Zero), symmetry + 1)) / N<T>(symmetry + 1);
    }

    static T Pow<T>(T value, int exponent) where T : struct, IFloatingPointIeee754<T>
    {
        T result = T.One;
        for (int i = 0; i < exponent; i++)
            result *= value;
        return result;
    }

    static T[] Slope<T>(T[] mesh, T[] state, int components, int node) where T : struct, IFloatingPointIeee754<T>
    {
        int left = node == 0 ? 0 : node - 1;
        int right = node == mesh.Length - 1 ? node : node == 0 ? 1 : node + 1;
        T dx = mesh[right] - mesh[left];
        var derivative = new T[components];
        for (int component = 0; component < components; component++)
            derivative[component] = (state[right * components + component] - state[left * components + component]) / dx;
        return derivative;
    }

    static void Enforce<T>(Func<T, T[], T, T[], T, (T[] Pl, T[] Ql, T[] Pr, T[] Qr)> boundary, T[] mesh, T time, T[] state, int components)
        where T : struct, IFloatingPointIeee754<T>
    {
        var (_, ql, _, qr) = BoundaryOf(boundary, mesh, time, state, components);
        bool left = Tiny(ql);
        bool right = Tiny(qr);
        if (!left && !right)
            return;

        int unknown = (left ? components : 0) + (right ? components : 0);
        var guess = new T[unknown];
        int slot = 0;
        if (left)
        {
            Array.Copy(state, 0, guess, 0, components);
            slot += components;
        }

        if (right)
            Array.Copy(state, (mesh.Length - 1) * components, guess, slot, components);

        for (int iter = 0; iter < 12; iter++)
        {
            Write(state, mesh.Length, components, left, right, guess);
            var (pl, _, pr, _) = BoundaryOf(boundary, mesh, time, state, components);
            var residual = Residual(pl, pr, left, right, components);
            if (Norm(residual) <= N<T>(1e-10) * (T.One + Norm(guess)))
                return;
            var jacobian = new T[unknown, unknown];
            for (int col = 0; col < unknown; col++)
            {
                var shifted = (T[])guess.Clone();
                T step = N<T>(1e-6) * T.Max(T.One, T.Abs(guess[col]));
                shifted[col] += step;
                Write(state, mesh.Length, components, left, right, shifted);
                var (pl2, _, pr2, _) = BoundaryOf(boundary, mesh, time, state, components);
                var nextResidual = Residual(pl2, pr2, left, right, components);
                for (int row = 0; row < unknown; row++)
                    jacobian[row, col] = (nextResidual[row] - residual[row]) / step;
            }

            Write(state, mesh.Length, components, left, right, guess);
            var delta = Solve(jacobian, residual);
            for (int i = 0; i < unknown; i++)
                guess[i] -= delta[i];
        }

        Write(state, mesh.Length, components, left, right, guess);
    }

    static (T[] Pl, T[] Ql, T[] Pr, T[] Qr) BoundaryOf<T>(Func<T, T[], T, T[], T, (T[] Pl, T[] Ql, T[] Pr, T[] Qr)> boundary, T[] mesh, T time, T[] state, int components)
        where T : struct, IFloatingPointIeee754<T>
    {
        var value = boundary(mesh[0], Copy(state, 0, components), mesh[^1], Copy(state, mesh.Length - 1, components), time);
        if (value.Pl.Length != components || value.Ql.Length != components || value.Pr.Length != components || value.Qr.Length != components)
            throw new InvalidOperationException("Parabolic boundary terms must have one entry per component.");
        return value;
    }

    static T[] BoundaryFlux<T>(T[] p, T[] q) where T : struct, IFloatingPointIeee754<T>
    {
        var flux = new T[p.Length];
        for (int i = 0; i < p.Length; i++)
        {
            if (T.Abs(q[i]) <= N<T>(1e-14))
                continue;
            flux[i] = -p[i] / q[i];
        }

        return flux;
    }

    static bool Tiny<T>(T[] q) where T : struct, IFloatingPointIeee754<T>
    {
        if (q.Length == 0)
            return false;
        foreach (T value in q)
            if (T.Abs(value) > N<T>(1e-14))
                return false;
        return true;
    }

    static T[] Residual<T>(T[] pl, T[] pr, bool left, bool right, int components)
    {
        var residual = new T[(left ? components : 0) + (right ? components : 0)];
        int slot = 0;
        if (left)
        {
            Array.Copy(pl, 0, residual, 0, components);
            slot += components;
        }

        if (right)
            Array.Copy(pr, 0, residual, slot, components);
        return residual;
    }

    static void Write<T>(T[] state, int nodes, int components, bool left, bool right, T[] guess)
    {
        int slot = 0;
        if (left)
        {
            Array.Copy(guess, 0, state, 0, components);
            slot += components;
        }

        if (right)
            Array.Copy(guess, slot, state, (nodes - 1) * components, components);
    }

    static T[] Copy<T>(T[] state, int node, int components)
    {
        var value = new T[components];
        Array.Copy(state, node * components, value, 0, components);
        return value;
    }

    static T[] Scale<T>(T[] value, T factor) where T : struct, IFloatingPointIeee754<T>
    {
        var copy = new T[value.Length];
        for (int i = 0; i < value.Length; i++)
            copy[i] = value[i] * factor;
        return copy;
    }

    static T Norm<T>(T[] value) where T : struct, IFloatingPointIeee754<T>
        => CalculusVectorOps.Norm(value);

    static T[] Solve<T>(T[,] matrix, T[] rhs) where T : struct, IFloatingPointIeee754<T>
        => LinearEquationSolver.GaussianEliminationSolve(new Matrix<T>(matrix), rhs);
}
