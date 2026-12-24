using Vorcyc.Mathematics.Extensions.Cuda.Internal;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>
/// Dense products and factorizations kept in device memory.
/// </summary>
/// <remarks>
/// <para>
/// Storage is row-major: <c>index = row * columns + column</c>. The element type is <see cref="float"/> or <see cref="double"/>.
/// <see cref="Half"/> and <see cref="BFloat16"/> throw <see cref="NotSupportedException"/> before the driver is touched.
/// Calls are serialized on one driver context and do not read <c>ComputingContext</c>.
/// </para>
/// <para>
/// Matrix products use a fixed 16-wide accumulation order, so one launch is deterministic.
/// They are not bit-identical to <c>Matrix&lt;T&gt;.Multiply</c>. Transpose matches <c>Matrix&lt;T&gt;.Transpose</c> entry for entry.
/// There is no batch dimension. A single small product is not the case this path is for.
/// </para>
/// </remarks>
public static class CudaLinear
{
    const int Panel = 32;

    /// <summary>
    /// Computes <c>C = A * B</c>. <paramref name="a"/> is <paramref name="rows"/> by <paramref name="depth"/>,
    /// <paramref name="b"/> is <paramref name="depth"/> by <paramref name="columns"/>, and <paramref name="c"/> receives <paramref name="rows"/> by <paramref name="columns"/>.
    /// </summary>
    /// <exception cref="NotSupportedException">The element type is not <see cref="float"/> or <see cref="double"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive.</exception>
    /// <exception cref="ArgumentNullException">A buffer is null.</exception>
    /// <exception cref="ArgumentException">A buffer is shorter than its matrix, or <paramref name="c"/> aliases an input.</exception>
    public static void Multiply<T>(CudaBuffer<T> a, CudaBuffer<T> b, CudaBuffer<T> c, int rows, int depth, int columns)
        where T : unmanaged
    {
        RequireWidth<T>();
        int left = Count(rows, depth, nameof(rows), nameof(depth));
        int right = Count(depth, columns, nameof(depth), nameof(columns));
        int product = Count(rows, columns, nameof(rows), nameof(columns));
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(c);
        RequireLength(a, left, nameof(a));
        RequireLength(b, right, nameof(b));
        RequireLength(c, product, nameof(c));
        if (ReferenceEquals(c, a) || ReferenceEquals(c, b))
            throw new ArgumentException("The product must be a different buffer from the factors.", nameof(c));

        using var session = DriverSession.Open();
        DspLaunch.Gemm(ElementKind.ComputeWidth<T>(), a.DevicePointer, b.DevicePointer, c.DevicePointer, rows, depth, columns);
    }

    /// <summary>
    /// Writes the transpose into <paramref name="destination"/> without changing <paramref name="source"/>.
    /// <paramref name="source"/> is <paramref name="rows"/> by <paramref name="columns"/>; the result is <paramref name="columns"/> by <paramref name="rows"/>.
    /// </summary>
    /// <exception cref="NotSupportedException">The element type is not <see cref="float"/> or <see cref="double"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive.</exception>
    /// <exception cref="ArgumentNullException">A buffer is null.</exception>
    /// <exception cref="ArgumentException">A buffer is too short, or the two buffers are the same object.</exception>
    public static void Transpose<T>(CudaBuffer<T> source, CudaBuffer<T> destination, int rows, int columns)
        where T : unmanaged
    {
        RequireWidth<T>();
        int count = Count(rows, columns, nameof(rows), nameof(columns));
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        RequireLength(source, count, nameof(source));
        RequireLength(destination, count, nameof(destination));
        if (ReferenceEquals(source, destination))
            throw new ArgumentException("Transpose writes a second buffer.", nameof(destination));

        using var session = DriverSession.Open();
        Ptx.Transpose(ElementKind.ComputeWidth<T>(), source.DevicePointer, destination.DevicePointer, rows, columns, count);
    }

    /// <summary>
    /// Overwrites the lower triangle of a symmetric positive-definite matrix with <c>L</c> from <c>A = L Lᵀ</c>.
    /// Matches <c>Matrix&lt;T&gt;.CholeskyDecomposition</c>: a non-positive diagonal throws.
    /// </summary>
    /// <exception cref="NotSupportedException">The element type is not <see cref="float"/> or <see cref="double"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="n"/> is not positive.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="a"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="a"/> is shorter than <paramref name="n"/>².</exception>
    /// <exception cref="InvalidOperationException">The matrix is not positive definite.</exception>
    public static void Cholesky<T>(CudaBuffer<T> a, int n) where T : unmanaged
    {
        RequireWidth<T>();
        int square = Square(n, nameof(n));
        ArgumentNullException.ThrowIfNull(a);
        RequireLength(a, square, nameof(a));
        using var session = DriverSession.Open();
        CholeskyCore<T>(a.DevicePointer, n);
    }

    /// <summary>
    /// Solves <c>A X = B</c> with the lower factor from <see cref="Cholesky{T}"/>.
    /// <paramref name="right"/> and <paramref name="solution"/> are row-major <paramref name="n"/> by <paramref name="columns"/>.
    /// One factor can serve several right-hand sides. The two sides are different buffers.
    /// </summary>
    /// <exception cref="ArgumentException">A buffer is too short, or the right-hand side aliases the solution.</exception>
    public static void CholeskySolve<T>(CudaBuffer<T> lower, CudaBuffer<T> right, CudaBuffer<T> solution, int n, int columns)
        where T : unmanaged
    {
        RequireWidth<T>();
        int square = Square(n, nameof(n));
        int wide = Count(n, columns, nameof(n), nameof(columns));
        ArgumentNullException.ThrowIfNull(lower);
        ArgumentNullException.ThrowIfNull(right);
        ArgumentNullException.ThrowIfNull(solution);
        RequireLength(lower, square, nameof(lower));
        RequireLength(right, wide, nameof(right));
        RequireLength(solution, wide, nameof(solution));
        RequireDistinct(right, solution, nameof(solution));
        using var session = DriverSession.Open();
        DspLaunch.CholSolve(ElementKind.ComputeWidth<T>(), lower.DevicePointer, right.DevicePointer, solution.DevicePointer, n, columns);
    }

    /// <summary>
    /// In-place partial-pivot LU. <c>U</c> occupies the diagonal and the upper triangle.
    /// Multipliers occupy the strict lower triangle. The unit diagonal is not stored.
    /// <paramref name="pivot"/> records the original row now at each position, using the same strict-greater rule as <c>FactorLu</c>.
    /// A pivot at or below <c>n * epsilon * (max(|A|) + 1)</c> throws.
    /// </summary>
    /// <exception cref="InvalidOperationException">A pivot is at or below that cutoff.</exception>
    public static void LuFactor<T>(CudaBuffer<T> a, CudaBuffer<int> pivot, int n) where T : unmanaged
    {
        RequireWidth<T>();
        int square = Square(n, nameof(n));
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(pivot);
        RequireLength(a, square, nameof(a));
        RequireLength(pivot, n, nameof(pivot));
        using var session = DriverSession.Open();
        LuCore<T>(a.DevicePointer, pivot, n);
    }

    /// <summary>
    /// Applies <paramref name="pivot"/>, then forward- and back-substitution, for a factor from <see cref="LuFactor{T}"/>.
    /// Right-hand sides are row-major <paramref name="n"/> by <paramref name="columns"/> and stay in a different buffer from the solution.
    /// </summary>
    public static void LuSolve<T>(
        CudaBuffer<T> factors, CudaBuffer<int> pivot, CudaBuffer<T> right, CudaBuffer<T> solution, int n, int columns)
        where T : unmanaged
    {
        RequireWidth<T>();
        int square = Square(n, nameof(n));
        int wide = Count(n, columns, nameof(n), nameof(columns));
        ArgumentNullException.ThrowIfNull(factors);
        ArgumentNullException.ThrowIfNull(pivot);
        ArgumentNullException.ThrowIfNull(right);
        ArgumentNullException.ThrowIfNull(solution);
        RequireLength(factors, square, nameof(factors));
        RequireLength(pivot, n, nameof(pivot));
        RequireLength(right, wide, nameof(right));
        RequireLength(solution, wide, nameof(solution));
        RequireDistinct(right, solution, nameof(solution));
        using var session = DriverSession.Open();
        DspLaunch.LuSolve(
            ElementKind.ComputeWidth<T>(), factors.DevicePointer, pivot.DevicePointer,
            right.DevicePointer, solution.DevicePointer, n, columns);
    }

    /// <summary>
    /// Solves <c>min ‖X β − y‖²</c> by normal equations.
    /// <paramref name="design"/> is <paramref name="observations"/> by <paramref name="parameters"/>, and <paramref name="y"/> has one column of that height.
    /// Forms <c>XᵀX</c> and <c>Xᵀy</c> on the device, then <see cref="Cholesky{T}"/>. A non-positive diagonal retries <see cref="LuFactor{T}"/>.
    /// Both failures throw. There is no SVD fallback, so an ill-conditioned design need not match <c>SolveLeastSquares</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The normal equations are singular.</exception>
    public static void LeastSquares<T>(
        CudaBuffer<T> design, CudaBuffer<T> y, CudaBuffer<T> solution, int observations, int parameters)
        where T : unmanaged
        => SolveNormal<T>(design, y, solution, observations, parameters, ridge: false, default, regularizeIntercept: true);

    /// <summary>
    /// Solves <c>min ‖X β − y‖² + λ‖β‖²</c>. After the normal matrix is formed, <paramref name="lambda"/> is added to the diagonal.
    /// <paramref name="regularizeIntercept"/> false starts at column 1, matching <c>SolveRidgeLeastSquares</c>.
    /// The SVD fallback used by the CPU solver for a condition number above <c>1e10</c> is not performed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The regularized normal equations are singular.</exception>
    public static void Ridge<T>(
        CudaBuffer<T> design, CudaBuffer<T> y, CudaBuffer<T> solution,
        int observations, int parameters, T lambda, bool regularizeIntercept = true)
        where T : unmanaged
        => SolveNormal<T>(design, y, solution, observations, parameters, ridge: true, lambda, regularizeIntercept);

    static void SolveNormal<T>(
        CudaBuffer<T> design, CudaBuffer<T> y, CudaBuffer<T> solution,
        int observations, int parameters, bool ridge, T lambda, bool regularizeIntercept)
        where T : unmanaged
    {
        RequireWidth<T>();
        int designCount = Count(observations, parameters, nameof(observations), nameof(parameters));
        int normalCount = Square(parameters, nameof(parameters));
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(y);
        ArgumentNullException.ThrowIfNull(solution);
        RequireLength(design, designCount, nameof(design));
        RequireLength(y, observations, nameof(y));
        RequireLength(solution, parameters, nameof(solution));
        RequireDistinct(design, solution, nameof(solution));
        RequireDistinct(y, solution, nameof(solution));

        int width = ElementKind.ComputeWidth<T>();
        using var session = DriverSession.Open();
        using var xt = new CudaBuffer<T>(designCount);
        using var xtx = new CudaBuffer<T>(normalCount);
        using var factor = new CudaBuffer<T>(normalCount);
        using var xty = new CudaBuffer<T>(parameters);
        using var pivot = new CudaBuffer<int>(parameters);
        Ptx.Transpose(width, design.DevicePointer, xt.DevicePointer, observations, parameters, designCount);
        DspLaunch.Gemm(width, xt.DevicePointer, design.DevicePointer, xtx.DevicePointer, parameters, observations, parameters);
        DspLaunch.Gemm(width, xt.DevicePointer, y.DevicePointer, xty.DevicePointer, parameters, observations, 1);
        if (ridge)
            AddDiagonal(width, xtx.DevicePointer, parameters, regularizeIntercept ? 0 : 1, lambda);

        CopySquare(width, xtx.DevicePointer, factor.DevicePointer, parameters);
        try
        {
            CholeskyCore<T>(factor.DevicePointer, parameters);
            DspLaunch.CholSolve(width, factor.DevicePointer, xty.DevicePointer, solution.DevicePointer, parameters, 1);
        }
        catch (InvalidOperationException)
        {
            CopySquare(width, xtx.DevicePointer, factor.DevicePointer, parameters);
            try
            {
                LuCore<T>(factor.DevicePointer, pivot, parameters);
            }
            catch (InvalidOperationException)
            {
                throw new InvalidOperationException("The normal equations are singular.");
            }

            DspLaunch.LuSolve(width, factor.DevicePointer, pivot.DevicePointer, xty.DevicePointer, solution.DevicePointer, parameters, 1);
        }
    }

    static void CholeskyCore<T>(ulong a, int n) where T : unmanaged
    {
        int width = ElementKind.ComputeWidth<T>();
        int side = Math.Max(n * Math.Min(Panel, n), 1);
        using var flag = new CudaBuffer<int>(1);
        using var left = new CudaBuffer<T>(side);
        using var right = new CudaBuffer<T>(side);
        using var product = new CudaBuffer<T>(n * n);
        flag.Clear();
        for (int k = 0; k < n; k += Panel)
        {
            int kb = Math.Min(Panel, n - k);
            DspLaunch.CholPanel(width, a, n, k, kb, flag.DevicePointer);
            if (Read(flag) != 0)
                throw new InvalidOperationException("The matrix is not positive definite.");

            int row = k + kb;
            int m2 = n - row;
            if (m2 == 0)
                continue;
            DspLaunch.Pack(width, a, n, row, k, m2, kb, left.DevicePointer);
            Ptx.Transpose(width, left.DevicePointer, right.DevicePointer, m2, kb, m2 * kb);
            DspLaunch.Gemm(width, left.DevicePointer, right.DevicePointer, product.DevicePointer, m2, kb, m2);
            DspLaunch.SubBlock(width, a, n, row, row, product.DevicePointer, m2, m2);
        }
    }

    static void LuCore<T>(ulong a, CudaBuffer<int> pivot, int n) where T : unmanaged
    {
        int width = ElementKind.ComputeWidth<T>();
        var identity = new int[n];
        for (int i = 0; i < n; i++)
            identity[i] = i;
        pivot.Upload(identity);

        using var scale = new CudaBuffer<T>(1);
        DspLaunch.MaxAbs(width, a, scale.DevicePointer, n * n);
        DriverSession.Sync();
        var host = new T[1];
        scale.Download(host);

        int side = Math.Max(n * Math.Min(Panel, n), 1);
        using var flag = new CudaBuffer<int>(1);
        using var left = new CudaBuffer<T>(side);
        using var right = new CudaBuffer<T>(side);
        using var product = new CudaBuffer<T>(n * n);
        flag.Clear();
        for (int k = 0; k < n; k += Panel)
        {
            int kb = Math.Min(Panel, n - k);
            if (typeof(T) == typeof(double))
            {
                double magnitude = (double)(object)host[0];
                double cutoff = n * double.Epsilon * (magnitude + 1.0);
                DspLaunch.LuPanel(width, a, n, k, kb, pivot.DevicePointer, flag.DevicePointer, cutoff);
            }
            else
            {
                float magnitude = (float)(object)host[0];
                float cutoff = n * float.Epsilon * (magnitude + 1f);
                DspLaunch.LuPanel(width, a, n, k, kb, pivot.DevicePointer, flag.DevicePointer, cutoff);
            }

            if (Read(flag) != 0)
                throw new InvalidOperationException("The matrix is singular at the requested tolerance.");

            int row = k + kb;
            int m2 = n - row;
            if (m2 == 0)
                continue;
            DspLaunch.Pack(width, a, n, row, k, m2, kb, left.DevicePointer);
            DspLaunch.Pack(width, a, n, k, row, kb, m2, right.DevicePointer);
            DspLaunch.Gemm(width, left.DevicePointer, right.DevicePointer, product.DevicePointer, m2, kb, m2);
            DspLaunch.SubBlock(width, a, n, row, row, product.DevicePointer, m2, m2);
        }
    }

    static void AddDiagonal<T>(int width, ulong a, int n, int start, T lambda) where T : unmanaged
    {
        if (start >= n)
            return;
        if (typeof(T) == typeof(double))
            DspLaunch.DiagAdd(width, a, n, start, (double)(object)lambda!);
        else
            DspLaunch.DiagAdd(width, a, n, start, (float)(object)lambda!);
    }

    static void CopySquare(int width, ulong source, ulong destination, int n)
        => DspLaunch.Pack(width, source, n, 0, 0, n, n, destination);

    static int Read(CudaBuffer<int> flag)
    {
        DriverSession.Sync();
        Span<int> host = stackalloc int[1];
        flag.Download(host);
        return host[0];
    }

    static void RequireWidth<T>() where T : unmanaged
    {
        if (typeof(T) == typeof(float) || typeof(T) == typeof(double))
            return;
        throw new NotSupportedException("Dense linear kernels accept float and double.");
    }

    static int Square(int n, string name)
    {
        if (n <= 0)
            throw new ArgumentOutOfRangeException(name, "Order must be positive.");
        if (n > 46340)
            throw new ArgumentOutOfRangeException(name, "Order is too large.");
        return n * n;
    }

    static int Count(int rows, int columns, string rowName, string columnName)
    {
        if (rows <= 0)
            throw new ArgumentOutOfRangeException(rowName, "Dimensions must be positive.");
        if (columns <= 0)
            throw new ArgumentOutOfRangeException(columnName, "Dimensions must be positive.");
        if (rows > int.MaxValue / columns)
            throw new ArgumentOutOfRangeException(rowName, "Dimensions are too large.");
        return rows * columns;
    }

    static void RequireLength<T>(CudaBuffer<T> buffer, int needed, string name) where T : unmanaged
    {
        if (buffer.Length < needed)
            throw new ArgumentException("The buffer is shorter than the matrix.", name);
    }

    static void RequireDistinct<T>(CudaBuffer<T> left, CudaBuffer<T> right, string name) where T : unmanaged
    {
        if (ReferenceEquals(left, right))
            throw new ArgumentException("The solution must be a different buffer.", name);
    }
}
