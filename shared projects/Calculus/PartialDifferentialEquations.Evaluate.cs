using System.Numerics;

namespace Vorcyc.Mathematics.Calculus;

public static partial class PartialDifferentialEquations
{
    /// <summary>
    /// Evaluates a one-dimensional parabolic field at one space point and one time by linear interpolation.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the mesh, the times, and the field.</typeparam>
    /// <param name="mesh">Space mesh used to produce the field.</param>
    /// <param name="times">Output times of the field.</param>
    /// <param name="field">Field indexed as [time][node * components + component].</param>
    /// <param name="components">Number of components at each node.</param>
    /// <param name="x">Query space coordinate.</param>
    /// <param name="time">Query time.</param>
    /// <param name="component">Component index.</param>
    /// <returns>Interpolated field value.</returns>
    public static T EvaluateParabolic<T>(T[] mesh, T[] times, T[][] field, int components, T x, T time, int component = 0)
        where T : struct, IFloatingPointIeee754<T>
    {
        int timeIndex = Bracket(times, time);
        T timeWeight = Weight(times, timeIndex, time);
        T left = SampleParabolic(mesh, field[timeIndex], components, x, component);
        T right = SampleParabolic(mesh, field[Math.Min(timeIndex + 1, field.Length - 1)], components, x, component);
        return left + timeWeight * (right - left);
    }

    /// <summary>
    /// Evaluates a rectangular Poisson solution at one point by bilinear interpolation.
    /// The grid origin is zero, and the spacing is the same in both directions.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the grid values.</typeparam>
    /// <param name="solution">Row-major solution, including the border.</param>
    /// <param name="rows">Number of grid rows.</param>
    /// <param name="cols">Number of grid columns.</param>
    /// <param name="spacing">Grid spacing.</param>
    /// <param name="x">Query coordinate along columns.</param>
    /// <param name="y">Query coordinate along rows.</param>
    /// <returns>Interpolated solution value.</returns>
    public static T EvaluatePoisson<T>(T[] solution, int rows, int cols, T spacing, T x, T y)
        where T : struct, IFloatingPointIeee754<T>
    {
        T column = x / spacing;
        T row = y / spacing;
        int c0 = Math.Clamp(int.CreateSaturating(T.Floor(column)), 0, cols - 2);
        int r0 = Math.Clamp(int.CreateSaturating(T.Floor(row)), 0, rows - 2);
        T tx = column - T.CreateTruncating(c0);
        T ty = row - T.CreateTruncating(r0);
        T v00 = solution[r0 * cols + c0];
        T v01 = solution[r0 * cols + c0 + 1];
        T v10 = solution[(r0 + 1) * cols + c0];
        T v11 = solution[(r0 + 1) * cols + c0 + 1];
        T a = v00 + tx * (v01 - v00);
        T b = v10 + tx * (v11 - v10);
        return a + ty * (b - a);
    }

    /// <summary>
    /// Evaluates a one-dimensional wave field at one position and one time by linear interpolation.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the mesh, the times, and the field.</typeparam>
    /// <param name="mesh">Space mesh used to produce the field.</param>
    /// <param name="times">Time samples of the field.</param>
    /// <param name="field">Field indexed as [time][node].</param>
    /// <param name="x">Query position.</param>
    /// <param name="time">Query time.</param>
    /// <returns>Interpolated displacement.</returns>
    public static T EvaluateWave<T>(T[] mesh, T[] times, T[][] field, T x, T time)
        where T : struct, IFloatingPointIeee754<T>
    {
        int timeIndex = Bracket(times, time);
        T timeWeight = Weight(times, timeIndex, time);
        T left = SampleLine(mesh, field[timeIndex], x);
        T right = SampleLine(mesh, field[Math.Min(timeIndex + 1, field.Length - 1)], x);
        return left + timeWeight * (right - left);
    }

    /// <summary>
    /// Advances the two-dimensional heat equation u_t = diffusivity * (u_xx + u_yy) on a rectangle.
    /// Boundary values stay at the initial boundary. Spatial updates follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the field.</typeparam>
    /// <param name="diffusivity">Positive thermal diffusivity.</param>
    /// <param name="initial">Initial field, row-major, with at least three rows and three columns.</param>
    /// <param name="rows">Number of rows.</param>
    /// <param name="cols">Number of columns.</param>
    /// <param name="spacing">Positive grid spacing.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="t1">Final time. The value must be greater than <paramref name="t0"/>.</param>
    /// <param name="context">Execution policy for independent interior nodes. Null uses the ambient context.</param>
    /// <returns>Time samples and the row-major field at each time.</returns>
    public static (T[] Time, T[][] Field) Heat2D<T>(
        T diffusivity, T[] initial, int rows, int cols, T spacing, T t0, T t1, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => Heat2D(diffusivity, initial, rows, cols, spacing, t0, t1, null, false, context);

    /// <summary>
    /// Advances the two-dimensional heat equation with a Dirichlet boundary or a zero-normal-derivative boundary.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the field.</typeparam>
    /// <param name="diffusivity">Positive thermal diffusivity.</param>
    /// <param name="initial">Initial field, row-major, with at least three rows and three columns.</param>
    /// <param name="rows">Number of rows.</param>
    /// <param name="cols">Number of columns.</param>
    /// <param name="spacing">Positive grid spacing.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="t1">Final time. The value must be greater than <paramref name="t0"/>.</param>
    /// <param name="boundary">Row-major Dirichlet values. Border cells are set from this array. Null keeps the initial boundary unless <paramref name="neumann"/> is true.</param>
    /// <param name="neumann">When true, each border cell copies the nearest interior value, which imposes a zero normal derivative.</param>
    /// <param name="context">Execution policy for independent interior nodes. Null uses the ambient context.</param>
    /// <returns>Time samples and the row-major field at each time.</returns>
    public static (T[] Time, T[][] Field) Heat2D<T>(
        T diffusivity, T[] initial, int rows, int cols, T spacing, T t0, T t1, T[]? boundary, bool neumann = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (!(diffusivity > T.Zero) || rows < 3 || cols < 3 || initial.Length < rows * cols)
            throw new ArgumentException("Heat2D requires a positive diffusivity and a grid of at least 3 by 3.");
        if (!(t1 > t0) || !(spacing > T.Zero))
            throw new ArgumentException("Heat2D requires a positive spacing and an increasing time interval.");
        if (boundary != null && boundary.Length < rows * cols)
            throw new ArgumentException("Heat2D boundary values must cover the grid.");
        T dtLimit = spacing * spacing / (T.CreateTruncating(4) * diffusivity);
        int steps = Math.Max(1, int.CreateSaturating(T.Ceiling((t1 - t0) / (dtLimit * T.CreateTruncating(0.9)))));
        T dt = (t1 - t0) / T.CreateTruncating(steps);
        T ratio = diffusivity * dt / (spacing * spacing);
        var current = (T[])initial.Clone();
        ApplyBoundary(current, rows, cols, boundary, neumann);
        var times = new T[steps + 1];
        var field = new T[steps + 1][];
        times[0] = t0;
        field[0] = (T[])current.Clone();
        for (int step = 1; step <= steps; step++)
        {
            var next = (T[])current.Clone();
            ComputingContextExecution.ForEach(context, 1, rows - 1, row =>
            {
                for (int col = 1; col < cols - 1; col++)
                {
                    int id = row * cols + col;
                    next[id] = current[id] + ratio * (current[id - 1] + current[id + 1] + current[id - cols] + current[id + cols] - T.CreateTruncating(4) * current[id]);
                }
            }, workPerItem: cols);
            ApplyBoundary(next, rows, cols, boundary, neumann);
            current = next;
            times[step] = t0 + dt * T.CreateTruncating(step);
            field[step] = (T[])current.Clone();
        }

        return (times, field);
    }

    /// <summary>
    /// Advances the two-dimensional wave equation u_tt = speed^2 * (u_xx + u_yy) on a rectangle by leapfrog.
    /// Boundary values stay at the initial boundary. Spatial updates follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the field.</typeparam>
    /// <param name="speed">Positive wave speed.</param>
    /// <param name="initial">Initial displacement, row-major.</param>
    /// <param name="initialSpeed">Initial time derivative, row-major.</param>
    /// <param name="rows">Number of rows.</param>
    /// <param name="cols">Number of columns.</param>
    /// <param name="spacing">Positive grid spacing.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="t1">Final time. The value must be greater than <paramref name="t0"/>.</param>
    /// <param name="context">Execution policy for independent interior nodes. Null uses the ambient context.</param>
    /// <returns>Time samples and the row-major displacement at each time.</returns>
    public static (T[] Time, T[][] Field) Wave2D<T>(
        T speed, T[] initial, T[] initialSpeed, int rows, int cols, T spacing, T t0, T t1, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => Wave2D(speed, initial, initialSpeed, rows, cols, spacing, t0, t1, null, false, context);

    /// <summary>
    /// Advances the two-dimensional wave equation with a Dirichlet boundary or a zero-normal-derivative boundary.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the field.</typeparam>
    /// <param name="speed">Positive wave speed.</param>
    /// <param name="initial">Initial displacement, row-major.</param>
    /// <param name="initialSpeed">Initial time derivative, row-major.</param>
    /// <param name="rows">Number of rows.</param>
    /// <param name="cols">Number of columns.</param>
    /// <param name="spacing">Positive grid spacing.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="t1">Final time. The value must be greater than <paramref name="t0"/>.</param>
    /// <param name="boundary">Row-major Dirichlet values. Border cells are set from this array. Null keeps the initial boundary unless <paramref name="neumann"/> is true.</param>
    /// <param name="neumann">When true, each border cell copies the nearest interior value, which imposes a zero normal derivative.</param>
    /// <param name="context">Execution policy for independent interior nodes. Null uses the ambient context.</param>
    /// <returns>Time samples and the row-major displacement at each time.</returns>
    public static (T[] Time, T[][] Field) Wave2D<T>(
        T speed, T[] initial, T[] initialSpeed, int rows, int cols, T spacing, T t0, T t1, T[]? boundary, bool neumann = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (!(speed > T.Zero) || rows < 3 || cols < 3 || initial.Length < rows * cols || initialSpeed.Length < rows * cols)
            throw new ArgumentException("Wave2D requires a positive speed and matching initial fields.");
        if (!(t1 > t0) || !(spacing > T.Zero))
            throw new ArgumentException("Wave2D requires a positive spacing and an increasing time interval.");
        if (boundary != null && boundary.Length < rows * cols)
            throw new ArgumentException("Wave2D boundary values must cover the grid.");
        T dtLimit = spacing / (speed * T.CreateTruncating(2));
        int steps = Math.Max(1, int.CreateSaturating(T.Ceiling((t1 - t0) / dtLimit)));
        T dt = (t1 - t0) / T.CreateTruncating(steps);
        T ratio = speed * speed * dt * dt / (spacing * spacing);
        var previous = (T[])initial.Clone();
        ApplyBoundary(previous, rows, cols, boundary, neumann);
        var current = new T[rows * cols];
        for (int i = 0; i < current.Length; i++)
            current[i] = initial[i] + dt * initialSpeed[i];
        ApplyBoundary(current, rows, cols, boundary, neumann);
        var times = new T[steps + 1];
        var field = new T[steps + 1][];
        times[0] = t0;
        field[0] = (T[])previous.Clone();
        for (int step = 1; step <= steps; step++)
        {
            var next = (T[])current.Clone();
            ComputingContextExecution.ForEach(context, 1, rows - 1, row =>
            {
                for (int col = 1; col < cols - 1; col++)
                {
                    int id = row * cols + col;
                    T laplacian = current[id - 1] + current[id + 1] + current[id - cols] + current[id + cols] - T.CreateTruncating(4) * current[id];
                    next[id] = T.CreateTruncating(2) * current[id] - previous[id] + ratio * laplacian;
                }
            }, workPerItem: cols);
            ApplyBoundary(next, rows, cols, boundary, neumann);
            previous = current;
            current = next;
            times[step] = t0 + dt * T.CreateTruncating(step);
            field[step] = (T[])current.Clone();
        }

        return (times, field);
    }

    static void ApplyBoundary<T>(T[] field, int rows, int cols, T[]? boundary, bool neumann)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (!neumann && boundary == null)
            return;
        for (int row = 0; row < rows; row++)
        {
            for (int col = 0; col < cols; col++)
            {
                if (row != 0 && col != 0 && row != rows - 1 && col != cols - 1)
                    continue;
                int id = row * cols + col;
                if (!neumann)
                {
                    field[id] = boundary![id];
                    continue;
                }

                int sourceRow = row == 0 ? 1 : row == rows - 1 ? rows - 2 : row;
                int sourceCol = col == 0 ? 1 : col == cols - 1 ? cols - 2 : col;
                field[id] = field[sourceRow * cols + sourceCol];
            }
        }
    }

    static int Bracket<T>(T[] axis, T value) where T : struct, IFloatingPointIeee754<T>
    {
        if (axis.Length < 2)
            return 0;
        for (int i = 0; i < axis.Length - 1; i++)
        {
            if (value >= T.Min(axis[i], axis[i + 1]) && value <= T.Max(axis[i], axis[i + 1]))
                return i;
        }

        return value < axis[0] ? 0 : axis.Length - 2;
    }

    static T Weight<T>(T[] axis, int index, T value) where T : struct, IFloatingPointIeee754<T>
    {
        if (index + 1 >= axis.Length || axis[index + 1] == axis[index])
            return T.Zero;
        return (value - axis[index]) / (axis[index + 1] - axis[index]);
    }

    static T SampleParabolic<T>(T[] mesh, T[] state, int components, T x, int component)
        where T : struct, IFloatingPointIeee754<T>
    {
        int index = Bracket(mesh, x);
        T weight = Weight(mesh, index, x);
        T left = state[index * components + component];
        T right = state[Math.Min(index + 1, mesh.Length - 1) * components + component];
        return left + weight * (right - left);
    }

    static T SampleLine<T>(T[] mesh, T[] state, T x) where T : struct, IFloatingPointIeee754<T>
    {
        int index = Bracket(mesh, x);
        T weight = Weight(mesh, index, x);
        T left = state[index];
        T right = state[Math.Min(index + 1, state.Length - 1)];
        return left + weight * (right - left);
    }
}
