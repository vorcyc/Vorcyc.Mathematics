using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>
/// Discrete state-space model <c>x(t+1) = A x(t) + B u(t)</c>, <c>y(t) = C x(t) + D u(t)</c>,
/// with matrices in <typeparamref name="T"/>.
/// </summary>
public sealed class StateSpaceModel<T> : IIdentifiedModel<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Stores the four matrices. Callers can mutate the arrays.</summary>
    public StateSpaceModel(T[,] a, T[,] b, T[,] c, T[,] d)
    {
        A = a;
        B = b;
        C = c;
        D = d;
    }

    /// <summary>State transition.</summary>
    public T[,] A { get; }

    /// <summary>Input matrix.</summary>
    public T[,] B { get; }

    /// <summary>Output matrix.</summary>
    public T[,] C { get; }

    /// <summary>Direct term.</summary>
    public T[,] D { get; }

    /// <summary>State dimension.</summary>
    public int Order => A.GetLength(0);

    /// <summary>
    /// Subspace estimate. The record must contain at least <c>4 * max(order + 1, 2 * order)</c> samples.
    /// A spectral radius above 0.98 scales <c>A</c> by <c>0.98 / ρ</c>.
    /// </summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static StateSpaceModel<T> N4Sid(IdData<T> data, int order, ComputingContext? context = null)
    {
        if (order < 1)
            throw new ArgumentOutOfRangeException(nameof(order));
        var io = RequireIo(data);
        int block = Larger(order + 1, 2 * order);
        int n = io.Output.Length;
        if (n < 4 * block)
            throw new ArgumentException("The record is too short for this subspace order.");

        int columns = n - 2 * block + 1;
        var pastOutput = Hankel(io.Output, 0, block, columns, context);
        var futureOutput = Hankel(io.Output, block, block, columns, context);
        var pastInput = Hankel(io.Input, 0, block, columns, context);
        var futureInput = Hankel(io.Input, block, block, columns, context);
        var past = Vertical(pastOutput, pastInput, context);
        var regressors = Vertical(past, futureInput, context);
        var gram = Matrix<T>.Multiply(regressors, regressors.Transpose(), context);
        int width = gram.Rows;
        T scale = T.Zero;
        for (int k = 0; k < width; k++)
            scale += gram[k, k];
        T ridge = T.CreateTruncating(1e-8) * (T.One + scale / T.CreateTruncating(width));
        for (int k = 0; k < width; k++)
            gram[k, k] += ridge;

        var correlation = Matrix<T>.Multiply(futureOutput, regressors.Transpose(), context);
        var weights = new Matrix<T>(block, width);
        for (int row = 0; row < block; row++)
        {
            var rhs = new T[width];
            for (int col = 0; col < width; col++)
                rhs[col] = correlation[row, col];
            T[] solved = LinearEquationSolver.GaussianEliminationSolve(gram, rhs);
            for (int col = 0; col < width; col++)
                weights[row, col] = solved[col];
        }

        var pastWeights = new Matrix<T>(block, past.Rows);
        for (int row = 0; row < block; row++)
            for (int col = 0; col < pastWeights.Columns; col++)
                pastWeights[row, col] = weights[row, col];

        var projection = Matrix<T>.Multiply(pastWeights, past, context);
        var scatter = Matrix<T>.Multiply(projection, projection.Transpose(), context);
        Symmetrize(scatter);
        var eigen = MatrixDecomposition.SymmetricEigendecomposition(scatter, tolerance: null, maxIterations: 100, context);

        var gamma = new Matrix<T>(block, order);
        for (int row = 0; row < block; row++)
            for (int col = 0; col < order; col++)
                gamma[row, col] = eigen.Eigenvectors[row, col];

        int shift = block - 1;
        var gammaUp = new Matrix<T>(shift, order);
        var gammaDown = new Matrix<T>(shift, order);
        for (int row = 0; row < shift; row++)
        {
            for (int col = 0; col < order; col++)
            {
                gammaUp[row, col] = gamma[row, col];
                gammaDown[row, col] = gamma[row + 1, col];
            }
        }

        var transition = new Matrix<T>(order, order);
        for (int col = 0; col < order; col++)
        {
            var rhs = new T[shift];
            for (int row = 0; row < shift; row++)
                rhs[row] = gammaDown[row, col];
            T[] solved = gammaUp.SolveLeastSquares(rhs, context);
            for (int row = 0; row < order; row++)
                transition[row, col] = solved[row];
        }

        var observation = new Matrix<T>(1, order);
        for (int col = 0; col < order; col++)
            observation[0, col] = gamma[0, col];

        Stabilize(transition);
        var (inputMatrix, direct, _) = EstimateInputMatrices(transition, observation, io.Input, io.Output, context);
        return new StateSpaceModel<T>(
            Materialize(transition),
            Materialize(inputMatrix),
            Materialize(observation),
            Materialize(direct));
    }

    /// <summary>Simulates the input. The initial state is estimated from the measured output of this session.</summary>
    public T[] Simulate(IdData<T> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        T[] input = data.Input ?? new T[data.Samples];
        var transition = new Matrix<T>(A);
        var inputMatrix = new Matrix<T>(B);
        var observation = new Matrix<T>(C);
        var direct = new Matrix<T>(D);
        T[] initial = EstimateInitialState(transition, observation, inputMatrix, direct, input, data.Output);
        return SimulateCore(transition, inputMatrix, observation, direct, input, initial);
    }

    /// <summary>Controllable canonical realization of a polynomial plant. Leading zeros of <paramref name="numerator"/> carry the delay.</summary>
    internal static StateSpaceModel<T> FromPlant(T[] numerator, T[] denominator, int delay)
    {
        var padded = new T[delay + numerator.Length];
        numerator.CopyTo(padded, delay);
        int order = denominator.Length - 1;
        if (order < 1)
        {
            return new StateSpaceModel<T>(new T[1, 1], new T[,] { { T.Zero } }, new T[,] { { T.Zero } }, new T[,] { { padded[0] } });
        }

        while (padded.Length < order + 1)
        {
            var grown = new T[padded.Length + 1];
            padded.CopyTo(grown, 0);
            padded = grown;
        }

        if (padded.Length > order + 1)
            padded = padded[..(order + 1)];

        T directTerm = padded[0];
        var transition = new T[order, order];
        for (int index = 0; index < order; index++)
            transition[0, index] = -denominator[index + 1];
        for (int index = 1; index < order; index++)
            transition[index, index - 1] = T.One;

        var inputMatrix = new T[order, 1];
        inputMatrix[0, 0] = T.One;
        var observation = new T[1, order];
        for (int index = 0; index < order; index++)
            observation[0, index] = padded[index + 1] - directTerm * denominator[index + 1];
        return new StateSpaceModel<T>(transition, inputMatrix, observation, new T[,] { { directTerm } });
    }

    internal static StateSpaceModel<T> Adopt(T[,] a, T[,] b, T[,] c, T[,] d)
        => new((T[,])a.Clone(), (T[,])b.Clone(), (T[,])c.Clone(), (T[,])d.Clone());

    static (Matrix<T> B, Matrix<T> D, T[] Initial) EstimateInputMatrices(
        Matrix<T> transition,
        Matrix<T> observation,
        T[] input,
        T[] output,
        ComputingContext? context)
    {
        int order = transition.Rows;
        int n = output.Length;
        int columns = order + order + 1;
        var design = new Matrix<T>(n, columns);
        var target = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, t =>
        {
            target[t] = output[t];
            design[t, columns - 1] = input[t];
        }, workPerItem: 2);

        for (int state = 0; state < order; state++)
        {
            var x = new T[order];
            x[state] = T.One;
            for (int t = 0; t < n; t++)
            {
                design[t, state] = Observe(observation, x);
                x = Multiply(transition, x);
            }
        }

        for (int state = 0; state < order; state++)
        {
            var x = new T[order];
            for (int t = 0; t < n; t++)
            {
                design[t, order + state] = Observe(observation, x);
                var next = Multiply(transition, x);
                next[state] += input[t];
                x = next;
            }
        }

        T[] solved = design.SolveLeastSquares(target, context);
        var inputMatrix = new Matrix<T>(order, 1);
        for (int state = 0; state < order; state++)
            inputMatrix[state, 0] = solved[order + state];
        var direct = new Matrix<T>(1, 1);
        direct[0, 0] = solved[solved.Length - 1];
        var initial = new T[order];
        for (int state = 0; state < order; state++)
            initial[state] = solved[state];
        return (inputMatrix, direct, initial);
    }

    static T[] EstimateInitialState(
        Matrix<T> transition,
        Matrix<T> observation,
        Matrix<T> inputMatrix,
        Matrix<T> direct,
        T[] input,
        T[] output)
    {
        int order = transition.Rows;
        if (order == 0)
            return [];

        int n = output.Length;
        var forced = new T[n];
        var x = new T[order];
        for (int t = 0; t < n; t++)
        {
            forced[t] = Observe(observation, x) + direct[0, 0] * input[t];
            var next = Multiply(transition, x);
            for (int state = 0; state < order; state++)
                next[state] += inputMatrix[state, 0] * input[t];
            x = next;
        }

        var design = new Matrix<T>(n, order);
        var target = new T[n];
        for (int state = 0; state < order; state++)
        {
            var free = new T[order];
            free[state] = T.One;
            for (int t = 0; t < n; t++)
            {
                design[t, state] = Observe(observation, free);
                free = Multiply(transition, free);
            }
        }

        for (int t = 0; t < n; t++)
            target[t] = output[t] - forced[t];
        return design.SolveLeastSquares(target, context: null);
    }

    static T[] SimulateCore(
        Matrix<T> transition,
        Matrix<T> inputMatrix,
        Matrix<T> observation,
        Matrix<T> direct,
        T[] input,
        T[] initial)
    {
        int n = input.Length;
        var output = new T[n];
        var x = (T[])initial.Clone();
        for (int t = 0; t < n; t++)
        {
            output[t] = Observe(observation, x) + direct[0, 0] * input[t];
            var next = Multiply(transition, x);
            for (int state = 0; state < x.Length; state++)
                next[state] += inputMatrix[state, 0] * input[t];
            x = next;
        }

        return output;
    }

    static void Stabilize(Matrix<T> transition)
    {
        T radius = SpectralRadius(transition);
        T limit = T.CreateTruncating(0.98);
        if (radius > limit)
        {
            T scale = limit / radius;
            int n = transition.Rows;
            for (int row = 0; row < n; row++)
                for (int column = 0; column < n; column++)
                    transition[row, column] *= scale;
        }
    }

    static T SpectralRadius(Matrix<T> transition)
    {
        int n = transition.Rows;
        if (n == 0)
            return T.Zero;
        var vector = new T[n];
        vector[0] = T.One;
        T radius = T.Zero;
        T floor = T.CreateTruncating(1e-15);
        for (int iteration = 0; iteration < 40; iteration++)
        {
            T[] next = Multiply(transition, vector);
            T sum = T.Zero;
            for (int i = 0; i < n; i++)
                sum += next[i] * next[i];
            radius = T.Sqrt(sum);
            if (radius < floor)
                return T.Zero;
            for (int i = 0; i < n; i++)
                vector[i] = next[i] / radius;
        }

        return radius;
    }

    static (T[] Output, T[] Input) RequireIo(IdData<T> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Input == null)
            throw new ArgumentException("Subspace identification needs an input.");
        return (data.Output, data.Input);
    }

    static Matrix<T> Hankel(T[] values, int start, int rows, int columns, ComputingContext? context)
        => MatrixAdvanced.Hankel<T>(values, start, rows, columns, context);

    static Matrix<T> Vertical(Matrix<T> top, Matrix<T> bottom, ComputingContext? context)
    {
        int columns = top.Columns;
        var matrix = new Matrix<T>(top.Rows + bottom.Rows, columns);
        int topRows = top.Rows;
        ComputingContextExecution.ForEach(context, 0, topRows, row =>
        {
            for (int column = 0; column < columns; column++)
                matrix[row, column] = top[row, column];
        }, workPerItem: columns);
        ComputingContextExecution.ForEach(context, 0, bottom.Rows, row =>
        {
            for (int column = 0; column < columns; column++)
                matrix[topRows + row, column] = bottom[row, column];
        }, workPerItem: columns);
        return matrix;
    }

    static void Symmetrize(Matrix<T> matrix)
    {
        int n = matrix.Rows;
        T half = T.CreateTruncating(0.5);
        for (int row = 0; row < n; row++)
        {
            for (int column = row + 1; column < n; column++)
            {
                T average = (matrix[row, column] + matrix[column, row]) * half;
                matrix[row, column] = average;
                matrix[column, row] = average;
            }
        }
    }

    static T Observe(Matrix<T> observation, T[] state)
        => SampleKernels.Dot(observation.GetRow(0), state);

    static T[] Multiply(Matrix<T> matrix, T[] vector)
    {
        var result = new T[matrix.Rows];
        matrix.Multiply(vector, result, context: null);
        return result;
    }

    static T[,] Materialize(Matrix<T> matrix)
    {
        var result = new T[matrix.Rows, matrix.Columns];
        for (int row = 0; row < matrix.Rows; row++)
            for (int column = 0; column < matrix.Columns; column++)
                result[row, column] = matrix[row, column];
        return result;
    }

    static int Larger(int left, int right) => left > right ? left : right;
}
