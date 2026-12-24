using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>Model that can simulate an output record from <see cref="IdData{T}"/>.</summary>
public interface IIdentifiedModel<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Noise-free simulation. Sample recurrences stay in order.</summary>
    T[] Simulate(IdData<T> data);
}

/// <summary>
/// Polynomial plant <c>A y = B/F u + C/D e</c> with coefficients in <typeparamref name="T"/>.
/// Coefficients use the monic left-side convention: <c>A = [1, a1, …]</c> means <c>y + a1 y(t-1) + …</c>.
/// </summary>
public sealed class PolynomialModel<T> : IIdentifiedModel<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private PolynomialModel(string kind, T[] a, T[] b, T[] c, T[] d, T[] f, int delay)
    {
        Kind = kind;
        A = a;
        B = b;
        C = c;
        D = d;
        F = f;
        Delay = delay;
    }

    /// <summary>Estimator name: <c>arx</c>, <c>armax</c>, <c>oe</c>, or <c>bj</c>.</summary>
    public string Kind { get; }

    /// <summary>Monic autoregressive polynomial.</summary>
    public T[] A { get; }

    /// <summary>Input polynomial. The leading delay is stored separately in <see cref="Delay"/>.</summary>
    public T[] B { get; }

    /// <summary>Moving-average polynomial. Monic.</summary>
    public T[] C { get; }

    /// <summary>Noise-denominator polynomial. Monic.</summary>
    public T[] D { get; }

    /// <summary>Input-denominator polynomial. Monic.</summary>
    public T[] F { get; }

    /// <summary>Input delay in samples.</summary>
    public int Delay { get; }

    /// <summary>ARX model. One least-squares pass, <c>C = D = F = 1</c>.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModel<T> Arx(IdData<T> data, int na, int nb, int nk = 1, ComputingContext? context = null)
    {
        RequireOrders(na, nb, nk);
        var (a, b, _) = ExtendedLeastSquares(RequireIo(data), na, nb, nc: 0, nk, iterations: 1, context);
        return new PolynomialModel<T>("arx", a, b, [T.One], [T.One], [T.One], nk);
    }

    /// <summary>ARMAX model. Extended least squares, eight iterations.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModel<T> Armax(IdData<T> data, int na, int nb, int nc, int nk = 1, ComputingContext? context = null)
    {
        RequireOrders(na, nb, nk);
        if (nc < 0)
            throw new ArgumentOutOfRangeException(nameof(nc));
        var (a, b, c) = ExtendedLeastSquares(RequireIo(data), na, nb, nc, nk, iterations: 8, context);
        return new PolynomialModel<T>("armax", a, b, c, [T.One], [T.One], nk);
    }

    /// <summary>Output-error model. Seeded from ARX, then twelve simulation iterations. The lowest simulation error is kept.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModel<T> Oe(IdData<T> data, int nb, int nf, int nk = 1, ComputingContext? context = null)
    {
        if (nb < 1 || nf < 1 || nk < 0)
            throw new ArgumentOutOfRangeException(nameof(nb));
        var io = RequireIo(data);
        var seed = Arx(data, nf, nb, nk, context);
        T[] b = (T[])seed.B.Clone();
        T[] f = (T[])seed.A.Clone();
        T[] bestB = (T[])b.Clone();
        T[] bestF = (T[])f.Clone();
        T best = T.MaxValue;

        for (int iteration = 0; iteration < 12; iteration++)
        {
            T[] simulated = SimulatePlant(b, f, nk, io.Input, io.Output);
            T sse = SumSquares(io.Output, simulated);
            if (sse < best)
            {
                best = sse;
                bestB = (T[])b.Clone();
                bestF = (T[])f.Clone();
            }

            int rows = io.Output.Length - Larger(nf, nk + nb - 1);
            if (rows < nf + nb)
                break;
            int start = io.Output.Length - rows;
            int columns = nf + nb;
            var design = new Matrix<T>(rows, columns);
            var target = new T[rows];
            T[] output = io.Output;
            T[] input = io.Input;
            int lagF = nf;
            int lagB = nb;
            int delay = nk;
            ComputingContextExecution.ForEach(context, 0, rows, row =>
            {
                int t = start + row;
                target[row] = output[t];
                for (int i = 0; i < lagF; i++)
                    design[row, i] = -(t - 1 - i >= 0 ? simulated[t - 1 - i] : T.Zero);
                for (int j = 0; j < lagB; j++)
                {
                    int index = t - delay - j;
                    design[row, lagF + j] = index >= 0 ? input[index] : T.Zero;
                }
            }, workPerItem: columns);

            T[] solved = design.SolveLeastSquares(target, context);
            f = new T[nf + 1];
            f[0] = T.One;
            for (int i = 0; i < nf; i++)
                f[i + 1] = solved[i];
            b = new T[nb];
            for (int j = 0; j < nb; j++)
                b[j] = solved[nf + j];
        }

        return new PolynomialModel<T>("oe", [T.One], bestB, [T.One], [T.One], bestF, nk);
    }

    /// <summary>Box–Jenkins model. Output-error plant, then an ARMA fit of the simulation residual for <c>C</c> and <c>D</c>.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModel<T> Bj(IdData<T> data, int nb, int nc, int nd, int nf, int nk = 1, ComputingContext? context = null)
    {
        if (nc < 0 || nd < 0)
            throw new ArgumentOutOfRangeException(nameof(nc));
        var plant = Oe(data, nb, nf, nk, context);
        T[] simulated = plant.Simulate(data);
        var noise = new T[simulated.Length];
        for (int i = 0; i < noise.Length; i++)
            noise[i] = data.Output[i] - simulated[i];
        var (d, _, c) = ExtendedLeastSquares((noise, Array.Empty<T>()), nd, 0, nc, 1, 6, context);
        if (nd == 0)
            d = [T.One];
        return new PolynomialModel<T>("bj", [T.One], plant.B, c, d, plant.F, nk);
    }

    /// <summary>Noise-free simulation. The denominator is <see cref="F"/> when it has more than one coefficient, otherwise <see cref="A"/>.</summary>
    public T[] Simulate(IdData<T> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        T[] input = data.Input ?? new T[data.Samples];
        if (input.Length != data.Output.Length)
            throw new ArgumentException("Input and output must have the same length.");
        T[] denominator = F.Length > 1 ? F : A;
        return SimulatePlant(B, denominator, Delay, input, data.Output);
    }

    /// <summary>
    /// Noise-free plant simulation. The first <c>max(order, delay)</c> measured samples are copied when <paramref name="measured"/> is supplied.
    /// The sample recurrence is sequential.
    /// </summary>
    public static T[] SimulatePlant(T[] b, T[] denominator, int delay, T[] input, T[]? measured)
    {
        int n = input.Length;
        var output = new T[n];
        int order = Larger(0, denominator.Length - 1);
        int warmup = measured == null ? 0 : Smaller(n, Larger(order, delay));
        for (int t = 0; t < warmup; t++)
            output[t] = measured![t];

        for (int t = warmup; t < n; t++)
        {
            T value = T.Zero;
            for (int i = 1; i <= order && t - i >= 0; i++)
                value -= denominator[i] * output[t - i];
            for (int j = 0; j < b.Length; j++)
            {
                int index = t - delay - j;
                if (index >= 0)
                    value += b[j] * input[index];
            }

            output[t] = value;
        }

        return output;
    }

    internal static PolynomialModel<T> Adopt(string kind, T[] a, T[] b, T[] c, T[] d, T[] f, int delay)
        => new(kind, (T[])a.Clone(), (T[])b.Clone(), (T[])c.Clone(), (T[])d.Clone(), (T[])f.Clone(), delay);

    static (T[] Output, T[] Input) RequireIo(IdData<T> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Input == null)
            throw new ArgumentException("This polynomial model needs an input.");
        return (data.Output, data.Input);
    }

    static void RequireOrders(int na, int nb, int nk)
    {
        if (na < 0 || nb < 1 || nk < 0)
            throw new ArgumentOutOfRangeException(nameof(nb));
    }

    static (T[] A, T[] B, T[] C) ExtendedLeastSquares((T[] Output, T[] Input) io, int na, int nb, int nc, int nk, int iterations, ComputingContext? context)
    {
        int n = io.Output.Length;
        var errors = new T[n];
        T[] a = Ones(na);
        T[] b = new T[nb];
        T[] c = Ones(nc);
        int columns = na + nb + nc;
        if (columns == 0)
            return (a, b, c);

        int inputLag = nb == 0 ? 0 : nk + nb - 1;
        int maxLag = Larger(na, Larger(inputLag, nc));
        int rows = n - maxLag;
        if (rows <= columns)
            throw new ArgumentException("The record is too short for these polynomial orders.");

        T[] output = io.Output;
        T[] input = io.Input;
        int passes = Larger(iterations, 1);
        for (int iteration = 0; iteration < passes; iteration++)
        {
            var design = new Matrix<T>(rows, columns);
            var target = new T[rows];
            int orderA = na;
            int orderB = nb;
            int orderC = nc;
            int delay = nk;
            int lag = maxLag;
            ComputingContextExecution.ForEach(context, 0, rows, row =>
            {
                int t = row + lag;
                target[row] = output[t];
                int column = 0;
                for (int i = 0; i < orderA; i++)
                    design[row, column++] = -output[t - 1 - i];
                for (int j = 0; j < orderB; j++)
                    design[row, column++] = input[t - delay - j];
                for (int k = 0; k < orderC; k++)
                    design[row, column++] = t - 1 - k >= 0 ? errors[t - 1 - k] : T.Zero;
            }, workPerItem: columns);

            T[] solved = design.SolveLeastSquares(target, context);
            int cursor = 0;
            a = Ones(na);
            for (int i = 0; i < na; i++)
                a[i + 1] = solved[cursor++];
            b = new T[nb];
            for (int j = 0; j < nb; j++)
                b[j] = solved[cursor++];
            c = Ones(nc);
            for (int k = 0; k < nc; k++)
                c[k + 1] = solved[cursor++];

            for (int t = 0; t < n; t++)
            {
                if (t < maxLag)
                {
                    errors[t] = T.Zero;
                    continue;
                }

                T prediction = T.Zero;
                for (int i = 1; i < a.Length && t - i >= 0; i++)
                    prediction -= a[i] * output[t - i];
                for (int j = 0; j < b.Length; j++)
                {
                    int index = t - nk - j;
                    if (index >= 0 && input.Length > 0)
                        prediction += b[j] * input[index];
                }

                for (int k = 1; k < c.Length && t - k >= 0; k++)
                    prediction += c[k] * errors[t - k];
                errors[t] = output[t] - prediction;
            }
        }

        return (a, b, c);
    }

    static T[] Ones(int order)
    {
        var values = new T[order + 1];
        values[0] = T.One;
        return values;
    }

    static T SumSquares(T[] left, T[] right)
    {
        T sum = T.Zero;
        for (int i = 0; i < left.Length; i++)
        {
            T error = left[i] - right[i];
            sum += error * error;
        }

        return sum;
    }

    static int Larger(int left, int right) => left > right ? left : right;

    static int Smaller(int left, int right) => left < right ? left : right;
}
