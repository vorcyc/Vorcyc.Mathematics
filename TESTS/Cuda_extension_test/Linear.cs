using System.Numerics;
using Vorcyc.Mathematics.Extensions.Cuda;
using Vorcyc.Mathematics.LinearAlgebra;

static partial class CudaExtensionTest
{
    static readonly int[] Orders = [1, 2, 3, 17, 32, 64];

    static void Linear()
    {
        using (var shortA = new CudaBuffer<float>(3))
        using (var square = new CudaBuffer<float>(4))
        using (var pivot = new CudaBuffer<int>(2))
        {
            Throws<ArgumentException>("short gemm", () => CudaLinear.Multiply(shortA, square, square, 2, 2, 2));
            Throws<ArgumentException>("alias gemm", () => CudaLinear.Multiply(square, square, square, 2, 2, 2));
            Throws<ArgumentException>("alias transpose", () => CudaLinear.Transpose(square, square, 2, 2));
            Throws<ArgumentException>("short chol", () => CudaLinear.Cholesky(shortA, 2));
            Throws<ArgumentException>("short lu", () => CudaLinear.LuFactor(square, pivot, 3));
        }

        foreach (int n in Orders)
        {
            Products<float>(n, 2e-4);
            Products<double>(n, 1e-9);
            Factors<float>(n, 2e-3);
            Factors<double>(n, 1e-8);
        }

        Products<float>(17, 5, 9, 2e-4);
        Products<double>(17, 5, 9, 1e-9);
        Least<float>(2e-4);
        Least<double>(1e-9);
        Throws<InvalidOperationException>("singular least squares", () => SingularLeast<float>());
        Throws<InvalidOperationException>("singular least squares double", () => SingularLeast<double>());
    }

    static void Products<T>(int n, double limit) where T : unmanaged, IFloatingPointIeee754<T>
        => Products<T>(n, n, n, limit);

    static void Products<T>(int rows, int depth, int columns, double limit) where T : unmanaged, IFloatingPointIeee754<T>
    {
        var a = Sequence<T>(rows, depth, 1);
        var b = Sequence<T>(depth, columns, 3);
        var expect = Multiply<T>(a, b, rows, depth, columns);
        var got = new T[rows * columns];
        using (var da = new CudaBuffer<T>(a.Length))
        using (var db = new CudaBuffer<T>(b.Length))
        using (var dc = new CudaBuffer<T>(got.Length))
        {
            da.Upload(a);
            db.Upload(b);
            CudaLinear.Multiply(da, db, dc, rows, depth, columns);
            dc.Download(got);
        }

        Rel(TypeName<T>() + " gemm " + rows + "x" + depth + "x" + columns, got, expect, limit);

        var transposed = new T[rows * depth];
        using (var ds = new CudaBuffer<T>(a.Length))
        using (var dt = new CudaBuffer<T>(a.Length))
        {
            ds.Upload(a);
            CudaLinear.Transpose(ds, dt, rows, depth);
            dt.Download(transposed);
        }

        Exact(TypeName<T>() + " transpose " + rows + "x" + depth, transposed, Transpose<T>(a, rows, depth));
    }

    static void Factors<T>(int n, double limit) where T : unmanaged, IFloatingPointIeee754<T>
    {
        var spd = Gram<T>(n, 11 + n);
        var general = Dominant<T>(n, 19 + n);
        Solve<T>("chol", n, 1, spd, limit, cholesky: true);
        Solve<T>("chol", n, 3, spd, limit, cholesky: true);
        Solve<T>("lu", n, 1, general, limit, cholesky: false);
        Solve<T>("lu", n, 3, general, limit, cholesky: false);

        var bad = new T[n * n];
        using var device = new CudaBuffer<T>(bad.Length);
        using var pivot = new CudaBuffer<int>(n);
        device.Upload(bad);
        Throws<InvalidOperationException>(TypeName<T>() + " singular chol " + n, () => CudaLinear.Cholesky(device, n));
        device.Upload(bad);
        Throws<InvalidOperationException>(TypeName<T>() + " singular lu " + n, () => CudaLinear.LuFactor(device, pivot, n));
    }

    static void Solve<T>(string label, int n, int columns, T[] matrix, double limit, bool cholesky)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var x = Sequence<T>(n, columns, 5);
        var b = Multiply<T>(matrix, x, n, n, columns);
        var got = new T[n * columns];
        using var a = new CudaBuffer<T>(matrix.Length);
        using var right = new CudaBuffer<T>(b.Length);
        using var solution = new CudaBuffer<T>(got.Length);
        using var pivot = new CudaBuffer<int>(n);
        a.Upload(matrix);
        right.Upload(b);
        if (cholesky)
        {
            CudaLinear.Cholesky(a, n);
            CudaLinear.CholeskySolve(a, right, solution, n, columns);
        }
        else
        {
            CudaLinear.LuFactor(a, pivot, n);
            CudaLinear.LuSolve(a, pivot, right, solution, n, columns);
        }

        solution.Download(got);
        var cpu = new T[n * columns];
        var host = MatrixOf(matrix, n, n);
        for (int column = 0; column < columns; column++)
        {
            var rhs = new T[n];
            for (int row = 0; row < n; row++)
                rhs[row] = b[row * columns + column];
            T[] answer = cholesky
                ? LinearEquationSolver.CholeskySolve(host, rhs)
                : host.Solve(rhs);
            for (int row = 0; row < n; row++)
                cpu[row * columns + column] = answer[row];
        }

        Rel(TypeName<T>() + " " + label + " " + n + " rhs " + columns, got, cpu, limit);
    }

    static void Least<T>(double limit) where T : unmanaged, IFloatingPointIeee754<T>
    {
        const int observations = 24;
        const int parameters = 3;
        var design = new T[observations * parameters];
        var y = new T[observations];
        var beta = new T[] { T.CreateTruncating(1.5), T.CreateTruncating(-0.35), T.CreateTruncating(0.2) };
        for (int row = 0; row < observations; row++)
        {
            double t = (row - 11.5) / 11.5;
            design[row * parameters] = T.One;
            design[row * parameters + 1] = T.CreateTruncating(t);
            design[row * parameters + 2] = T.CreateTruncating(t * t * 0.5);
            double sample = 1.5 - 0.35 * t + 0.2 * (t * t * 0.5);
            y[row] = T.CreateTruncating(sample);
        }

        var host = MatrixOf(design, observations, parameters);
        if (host.IsIllConditioned(T.CreateTruncating(1e10)))
            Fail(TypeName<T>() + " least-squares design is ill-conditioned");

        var cpu = LinearEquationSolver.SolveLeastSquares(host, y);
        var got = new T[parameters];
        using var x = new CudaBuffer<T>(design.Length);
        using var obs = new CudaBuffer<T>(y.Length);
        using var solution = new CudaBuffer<T>(parameters);
        x.Upload(design);
        obs.Upload(y);
        CudaLinear.LeastSquares(x, obs, solution, observations, parameters);
        solution.Download(got);
        Rel(TypeName<T>() + " least squares", got, cpu, limit);

        T lambda = T.CreateTruncating(0.3);
        var ridge = LinearEquationSolver.SolveRidgeLeastSquares(host, y, lambda, regularizeIntercept: false);
        CudaLinear.Ridge(x, obs, solution, observations, parameters, lambda, regularizeIntercept: false);
        solution.Download(got);
        Rel(TypeName<T>() + " ridge", got, ridge, limit);
    }

    static void SingularLeast<T>() where T : unmanaged, IFloatingPointIeee754<T>
    {
        const int observations = 6;
        const int parameters = 2;
        var design = new T[observations * parameters];
        var y = new T[observations];
        for (int row = 0; row < observations; row++)
        {
            design[row * parameters] = T.CreateTruncating(row + 1);
            design[row * parameters + 1] = T.Zero;
            y[row] = T.One;
        }

        using var x = new CudaBuffer<T>(design.Length);
        using var obs = new CudaBuffer<T>(y.Length);
        using var solution = new CudaBuffer<T>(parameters);
        x.Upload(design);
        obs.Upload(y);
        CudaLinear.LeastSquares(x, obs, solution, observations, parameters);
    }

    static T[] Gram<T>(int n, int seed) where T : unmanaged, IFloatingPointIeee754<T>
    {
        var random = new Random(seed);
        var factor = new double[n * n];
        for (int i = 0; i < factor.Length; i++)
            factor[i] = random.NextDouble() - 0.5;
        var a = new T[n * n];
        for (int row = 0; row < n; row++)
        {
            for (int column = 0; column <= row; column++)
            {
                double sum = row == column ? n : 0;
                for (int k = 0; k < n; k++)
                    sum += factor[k * n + row] * factor[k * n + column];
                T value = T.CreateTruncating(sum);
                a[row * n + column] = value;
                a[column * n + row] = value;
            }
        }

        return a;
    }

    static T[] Dominant<T>(int n, int seed) where T : unmanaged, IFloatingPointIeee754<T>
    {
        var random = new Random(seed);
        var a = new T[n * n];
        for (int row = 0; row < n; row++)
        {
            for (int column = 0; column < n; column++)
                a[row * n + column] = T.CreateTruncating(random.NextDouble() - 0.5);
            a[row * n + row] = T.CreateTruncating(n);
        }

        return a;
    }

    static T[] Sequence<T>(int rows, int columns, int seed) where T : unmanaged, IFloatingPointIeee754<T>
    {
        var a = new T[rows * columns];
        for (int i = 0; i < a.Length; i++)
            a[i] = T.CreateTruncating((i + seed) % 7 - 3);
        return a;
    }

    static T[] Multiply<T>(T[] a, T[] b, int rows, int depth, int columns) where T : unmanaged, IFloatingPointIeee754<T>
    {
        var hostA = MatrixOf(a, rows, depth);
        var hostB = MatrixOf(b, depth, columns);
        var product = Matrix<T>.Multiply(hostA, hostB);
        var result = new T[rows * columns];
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
                result[row * columns + column] = product[row, column];
        return result;
    }

    static T[] Transpose<T>(T[] a, int rows, int columns) where T : unmanaged, IFloatingPointIeee754<T>
    {
        var result = new T[rows * columns];
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
                result[column * rows + row] = a[row * columns + column];
        return result;
    }

    static Matrix<T> MatrixOf<T>(T[] values, int rows, int columns) where T : unmanaged, IFloatingPointIeee754<T>
    {
        var matrix = new Matrix<T>(rows, columns);
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
                matrix[row, column] = values[row * columns + column];
        return matrix;
    }

    static void Rel<T>(string label, T[] got, T[] expect, double limit) where T : unmanaged, IFloatingPointIeee754<T>
    {
        _checked++;
        double num = 0, den = 0;
        int at = 0;
        for (int i = 0; i < got.Length; i++)
        {
            double g = double.CreateTruncating(got[i]);
            double e = double.CreateTruncating(expect[i]);
            double d = g - e;
            num += d * d;
            den += e * e;
            if (Math.Abs(d) > Math.Abs(double.CreateTruncating(got[at]) - double.CreateTruncating(expect[at])))
                at = i;
        }

        double rel = den == 0 ? Math.Sqrt(num) : Math.Sqrt(num / den);
        if (rel > _worst)
            _worst = rel;
        if (rel > limit)
            Fail(label + " rel " + rel.ToString("E3") + " at " + at.ToString()
                + " got " + got[at] + " expect " + expect[at]);
    }

    static void Exact<T>(string label, T[] got, T[] expect) where T : unmanaged, IEquatable<T>
    {
        _checked++;
        for (int i = 0; i < got.Length; i++)
        {
            if (!got[i].Equals(expect[i]))
            {
                Fail(label + " [" + i.ToString() + "] got " + got[i] + " expect " + expect[i]);
                return;
            }
        }
    }

    static string TypeName<T>() => typeof(T) == typeof(double) ? "f64" : "f32";
}
