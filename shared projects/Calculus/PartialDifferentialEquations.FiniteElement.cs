using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics.Calculus;

public static partial class PartialDifferentialEquations
{
    /// <summary>
    /// Solves a one-dimensional parabolic system by the method of lines.
    /// The equation callback returns one capacity, flux, and source entry per component.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the mesh, the times, and the field.</typeparam>
    /// <param name="components">Number of coupled components. The value must be positive.</param>
    /// <param name="symmetry">Symmetry index m: 0 for slab, 1 for cylindrical, 2 for spherical.</param>
    /// <param name="equation">Equation coefficients at (x, t, u, du/dx).</param>
    /// <param name="initial">Initial state at one mesh node.</param>
    /// <param name="boundary">Boundary terms at (xl, ul, xr, ur, t).</param>
    /// <param name="mesh">Strictly increasing space mesh with at least three points.</param>
    /// <param name="times">Output times, with at least two entries.</param>
    /// <param name="context">Execution policy for the spatial balance. Null uses the ambient context.</param>
    /// <param name="relativeTolerance">Relative tolerance of the time integrator. Null uses 1e-4.</param>
    /// <param name="absoluteTolerance">Absolute tolerance of the time integrator. Null uses 1e-6.</param>
    /// <param name="maxStep">Largest time step. Null leaves the step unbounded except by the interval.</param>
    /// <returns>Output times and the field at each output time.</returns>
    public static (T[] Time, T[][] Field) ParabolicSystem1D<T>(
        int components,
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
        if (components <= 0)
            throw new ArgumentOutOfRangeException(nameof(components));
        return Parabolic1D(symmetry, equation, initial, boundary, mesh, times, context, relativeTolerance, absoluteTolerance, maxStep);
    }

    /// <summary>
    /// Builds a planar triangular mesh of the given points.
    /// The returned array stores three vertex indices per triangle.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="x">Point abscissae.</param>
    /// <param name="y">Point ordinates, one per point.</param>
    /// <param name="context">Execution policy forwarded to the triangulation. Null uses the ambient context.</param>
    /// <returns>Triangle vertex indices, three per triangle.</returns>
    public static int[] PlanarMesh<T>(T[] x, T[] y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int[][] triangles = Geometry.Delaunay(x, y, context);
        var packed = new int[triangles.Length * 3];
        ComputingContextExecution.ForEach(context, 0, triangles.Length, i =>
        {
            packed[3 * i] = triangles[i][0];
            packed[3 * i + 1] = triangles[i][1];
            packed[3 * i + 2] = triangles[i][2];
        }, workPerItem: 3);

        return packed;
    }

    /// <summary>
    /// Solves the planar Poisson equation -laplacian(u) = source with linear finite elements.
    /// Boundary nodes take the supplied boundary values.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates and the solution.</typeparam>
    /// <param name="x">Node abscissae.</param>
    /// <param name="y">Node ordinates, one per node.</param>
    /// <param name="triangles">Triangle vertex indices, three per triangle.</param>
    /// <param name="boundaryNodes">Nodes whose values are fixed by <paramref name="boundary"/>.</param>
    /// <param name="source">Source term at a point.</param>
    /// <param name="boundary">Boundary value at a point.</param>
    /// <param name="context">Execution policy for independent element contributions. Null uses the ambient context. Assembly and the linear solve stay sequential.</param>
    /// <returns>Solution at each node.</returns>
    public static T[] PoissonFiniteElement<T>(
        T[] x, T[] y, int[] triangles, int[] boundaryNodes,
        Func<T, T, T> source, Func<T, T, T> boundary, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        var stiffness = new T[n, n];
        var load = new T[n];
        int count = triangles.Length / 3;
        var localK = new T[count][,];
        var localF = new T[count][];
        ComputingContextExecution.ForEach(context, 0, count, element =>
        {
            localK[element] = ElementStiffness(x, y, triangles, element, out T area, out T cx, out T cy);
            localF[element] = [source(cx, cy) * area / T.CreateTruncating(3), source(cx, cy) * area / T.CreateTruncating(3), source(cx, cy) * area / T.CreateTruncating(3)];
        }, workPerItem: 16);
        for (int element = 0; element < count; element++)
        {
            for (int a = 0; a < 3; a++)
            {
                int ia = triangles[3 * element + a];
                load[ia] += localF[element][a];
                for (int b = 0; b < 3; b++)
                    stiffness[ia, triangles[3 * element + b]] += localK[element][a, b];
            }
        }

        ApplyDirichlet(stiffness, load, boundaryNodes, x, y, boundary);
        return SolveDense(stiffness, load, context);
    }

    /// <summary>
    /// Solves -div(c ∇u) + a u = f with linear finite elements on a planar triangle mesh.
    /// The coefficient, reaction, and source are sampled at each element center.
    /// </summary>
    public static T[] EllipticFiniteElement<T>(
        T[] x, T[] y, int[] triangles, int[] boundaryNodes,
        Func<T, T, T> coefficient, Func<T, T, T> reaction, Func<T, T, T> source, Func<T, T, T> boundary,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(coefficient);
        ArgumentNullException.ThrowIfNull(reaction);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(boundary);
        int n = x.Length;
        var stiffness = new T[n, n];
        var load = new T[n];
        int count = triangles.Length / 3;
        var localK = new T[count][,];
        var localF = new T[count][];
        ComputingContextExecution.ForEach(context, 0, count, element =>
        {
            var local = ElementStiffness(x, y, triangles, element, out T area, out T cx, out T cy);
            T weight = coefficient(cx, cy);
            T mass = reaction(cx, cy) * area / T.CreateTruncating(12);
            for (int a = 0; a < 3; a++)
                for (int b = 0; b < 3; b++)
                    local[a, b] = weight * local[a, b] + mass * (a == b ? T.CreateTruncating(2) : T.One);
            T nodal = source(cx, cy) * area / T.CreateTruncating(3);
            localK[element] = local;
            localF[element] = [nodal, nodal, nodal];
        }, workPerItem: 16);
        for (int element = 0; element < count; element++)
        {
            for (int a = 0; a < 3; a++)
            {
                int ia = triangles[3 * element + a];
                load[ia] += localF[element][a];
                for (int b = 0; b < 3; b++)
                    stiffness[ia, triangles[3 * element + b]] += localK[element][a, b];
            }
        }

        ApplyDirichlet(stiffness, load, boundaryNodes, x, y, boundary);
        return SolveDense(stiffness, load, context);
    }

    /// <summary>
    /// Solves the planar heat equation with linear finite elements and implicit Euler steps.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates and the field.</typeparam>
    /// <param name="x">Node abscissae.</param>
    /// <param name="y">Node ordinates, one per node.</param>
    /// <param name="triangles">Triangle vertex indices, three per triangle.</param>
    /// <param name="boundaryNodes">Nodes whose values are fixed by <paramref name="boundary"/>.</param>
    /// <param name="initial">Initial value at each node.</param>
    /// <param name="source">Source term at a point and time.</param>
    /// <param name="boundary">Boundary value at a point and time.</param>
    /// <param name="diffusivity">Thermal diffusivity.</param>
    /// <param name="step">Time step. The value must be positive.</param>
    /// <param name="steps">Number of time steps. The value must be positive.</param>
    /// <param name="context">Execution policy for independent element contributions. Null uses the ambient context. Time stepping stays sequential.</param>
    /// <returns>Times and the nodal field at each stored time, including the initial state.</returns>
    public static (T[] Time, T[][] Field) HeatFiniteElement<T>(
        T[] x, T[] y, int[] triangles, int[] boundaryNodes, T[] initial,
        Func<T, T, T, T> source, Func<T, T, T, T> boundary, T diffusivity, T step, int steps,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (step <= T.Zero || steps <= 0)
            throw new ArgumentOutOfRangeException(nameof(step));
        int n = x.Length;
        var stiffness = new T[n, n];
        var mass = new T[n, n];
        int count = triangles.Length / 3;
        var localK = new T[count][,];
        var localArea = new T[count];
        ComputingContextExecution.ForEach(context, 0, count, element =>
        {
            localK[element] = ElementStiffness(x, y, triangles, element, out T area, out _, out _);
            localArea[element] = area;
        }, workPerItem: 16);
        for (int element = 0; element < count; element++)
        {
            var local = localK[element];
            T area = localArea[element];
            for (int a = 0; a < 3; a++)
                for (int b = 0; b < 3; b++)
                {
                    int ia = triangles[3 * element + a];
                    int ib = triangles[3 * element + b];
                    stiffness[ia, ib] += diffusivity * local[a, b];
                    mass[ia, ib] += area / T.CreateTruncating(12) * (a == b ? T.CreateTruncating(2) : T.One);
                }
        }

        var times = new T[steps + 1];
        var field = new T[steps + 1][];
        var state = (T[])initial.Clone();
        field[0] = (T[])state.Clone();
        for (int s = 0; s < steps; s++)
        {
            T time = step * T.CreateTruncating(s + 1);
            times[s + 1] = time;
            var system = new T[n, n];
            var rhs = new T[n];
            var load = new T[n];
            ComputingContextExecution.ForEach(context, 0, count, element =>
            {
                T cx = T.Zero, cy = T.Zero;
                for (int a = 0; a < 3; a++)
                {
                    cx += x[triangles[3 * element + a]];
                    cy += y[triangles[3 * element + a]];
                }

                cx /= T.CreateTruncating(3);
                cy /= T.CreateTruncating(3);
                T area = TriangleArea(x, y, triangles, element);
                T value = source(cx, cy, time) * area / T.CreateTruncating(3);
                for (int a = 0; a < 3; a++)
                    InterlockedAdd(load, triangles[3 * element + a], value);
            }, workPerItem: 12);
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                T sum = load[i] * step;
                for (int j = 0; j < n; j++)
                {
                    system[i, j] = mass[i, j] + step * stiffness[i, j];
                    sum += mass[i, j] * state[j];
                }

                rhs[i] = sum;
            }, workPerItem: n);

            ApplyDirichlet(system, rhs, boundaryNodes, x, y, (px, py) => boundary(px, py, time));
            state = SolveDense(system, rhs, context);
            field[s + 1] = (T[])state.Clone();
        }

        return (times, field);
    }

    static void InterlockedAdd<T>(T[] target, int index, T value) where T : struct, IFloatingPointIeee754<T>
    {
        lock (target)
            target[index] += value;
    }

    static T[,] ElementStiffness<T>(T[] x, T[] y, int[] triangles, int element, out T area, out T cx, out T cy)
        where T : struct, IFloatingPointIeee754<T>
    {
        int i0 = triangles[3 * element], i1 = triangles[3 * element + 1], i2 = triangles[3 * element + 2];
        T det = (x[i1] - x[i0]) * (y[i2] - y[i0]) - (x[i2] - x[i0]) * (y[i1] - y[i0]);
        area = T.Abs(det) / T.CreateTruncating(2);
        cx = (x[i0] + x[i1] + x[i2]) / T.CreateTruncating(3);
        cy = (y[i0] + y[i1] + y[i2]) / T.CreateTruncating(3);
        T[] gx = [(y[i1] - y[i2]) / det, (y[i2] - y[i0]) / det, (y[i0] - y[i1]) / det];
        T[] gy = [(x[i2] - x[i1]) / det, (x[i0] - x[i2]) / det, (x[i1] - x[i0]) / det];
        var local = new T[3, 3];
        for (int a = 0; a < 3; a++)
            for (int b = 0; b < 3; b++)
                local[a, b] = area * (gx[a] * gx[b] + gy[a] * gy[b]);
        return local;
    }

    static T TriangleArea<T>(T[] x, T[] y, int[] triangles, int element) where T : struct, IFloatingPointIeee754<T>
    {
        int i0 = triangles[3 * element], i1 = triangles[3 * element + 1], i2 = triangles[3 * element + 2];
        T det = (x[i1] - x[i0]) * (y[i2] - y[i0]) - (x[i2] - x[i0]) * (y[i1] - y[i0]);
        return T.Abs(det) / T.CreateTruncating(2);
    }

    static void ApplyDirichlet<T>(T[,] system, T[] rhs, int[] boundaryNodes, T[] x, T[] y, Func<T, T, T> boundary)
        where T : struct, IFloatingPointIeee754<T>
    {
        foreach (int node in boundaryNodes)
        {
            T value = boundary(x[node], y[node]);
            for (int column = 0; column < rhs.Length; column++)
            {
                if (column == node)
                    continue;
                rhs[column] -= system[column, node] * value;
                system[node, column] = T.Zero;
                system[column, node] = T.Zero;
            }

            system[node, node] = T.One;
            rhs[node] = value;
        }
    }

    static T[] SolveDense<T>(T[,] system, T[] rhs, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        int n = rhs.Length;
        var a = (T[,])system.Clone();
        var b = (T[])rhs.Clone();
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
                continue;
            if (pivot != k)
            {
                for (int column = 0; column < n; column++)
                    (a[k, column], a[pivot, column]) = (a[pivot, column], a[k, column]);
                (b[k], b[pivot]) = (b[pivot], b[k]);
            }

            T diagonal = a[k, k];
            int columnStart = k;
            ComputingContextExecution.ForEach(context, k + 1, n, row =>
            {
                T factor = a[row, columnStart] / diagonal;
                for (int column = columnStart; column < n; column++)
                    a[row, column] -= factor * a[columnStart, column];
                b[row] -= factor * b[columnStart];
            }, workPerItem: n - k);
        }

        var solution = new T[n];
        for (int row = n - 1; row >= 0; row--)
        {
            T sum = b[row];
            for (int column = row + 1; column < n; column++)
                sum -= a[row, column] * solution[column];
            solution[row] = a[row, row] == T.Zero ? T.Zero : sum / a[row, row];
        }

        return solution;
    }
}
