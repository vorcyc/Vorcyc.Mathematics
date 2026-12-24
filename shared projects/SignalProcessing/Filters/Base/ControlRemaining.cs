using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base;

/// <summary>Nichols samples of a frequency response.</summary>
/// <typeparam name="T">Floating-point type of the response.</typeparam>
/// <param name="PhaseDegrees">Phase in degrees.</param>
/// <param name="MagnitudeDb">Magnitude in decibels.</param>
/// <param name="Frequency">Frequencies of the samples.</param>
public readonly record struct NicholsData<T>(T[] PhaseDegrees, T[] MagnitudeDb, T[] Frequency)
    where T : struct, IFloatingPointIeee754<T>;

public static partial class ControlAnalysis
{
    /// <summary>Converts a discrete state-space system to continuous time.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">Discrete system.</param>
    /// <param name="sampleTime">Sample interval. The value must be positive.</param>
    /// <param name="method">Conversion method: zoh or tustin.</param>
    /// <param name="context">Execution policy for matrix products. Null uses the ambient context.</param>
    /// <returns>Continuous system.</returns>
    public static StateSpaceSystem<T> DiscreteToContinuous<T>(StateSpaceSystem<T> system, T sampleTime, string method = "zoh", ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(system);
        if (sampleTime <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(sampleTime));
        method = method.ToLowerInvariant();
        if (method is "tustin" or "bilinear")
            return TustinToContinuous(system, sampleTime, context);
        if (method is not ("zoh" or "zeroorderhold"))
            throw new ArgumentException("Discrete-to-continuous conversion supports zoh and tustin.", nameof(method));
        return ZeroOrderHoldToContinuous(system, sampleTime, context);
    }

    /// <summary>Converts a continuous state-space system to discrete time with the named method.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">Continuous system.</param>
    /// <param name="sampleTime">Sample interval. The value must be positive.</param>
    /// <param name="method">Conversion method: zoh, foh, tustin, matched, or impulse.</param>
    /// <param name="context">Execution policy for matrix products. Null uses the ambient context.</param>
    /// <returns>Discrete system.</returns>
    public static StateSpaceSystem<T> ContinuousToDiscrete<T>(StateSpaceSystem<T> system, T sampleTime, string method, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentNullException.ThrowIfNull(system);
        if (sampleTime <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(sampleTime));
        method = method.ToLowerInvariant();
        return method switch
        {
            "zoh" or "zeroorderhold" => ContinuousToDiscrete(system, sampleTime, context),
            "foh" or "firstorderhold" => FirstOrderHold(system, sampleTime, context),
            "tustin" or "bilinear" => TustinToDiscrete(system, sampleTime, context),
            "matched" or "matchedpoles" => MatchedConversion(system, sampleTime, context),
            "impulse" or "impinvar" => ImpulseInvariant(system, sampleTime, context),
            _ => throw new ArgumentException("Continuous-to-discrete conversion supports zoh, foh, tustin, matched, and impulse.", nameof(method)),
        };
    }

    /// <summary>Simulates a discrete state-space system for an arbitrary input.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">Discrete system.</param>
    /// <param name="input">Input samples indexed by sample and input.</param>
    /// <param name="initialState">Initial state. Null starts at zero.</param>
    /// <param name="context">Execution policy for independent state updates. Null uses the ambient context. The time recurrence stays sequential.</param>
    /// <returns>Outputs and states, one row per sample.</returns>
    public static (T[,] Output, T[,] State) DiscreteResponse<T>(StateSpaceSystem<T> system, T[,] input, T[]? initialState = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => SimulateDiscrete(system, input, initialState, context);

    /// <summary>Simulates a continuous state-space system for an arbitrary sampled input.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">Continuous system.</param>
    /// <param name="input">Input samples indexed by sample and input, held constant over each sample interval.</param>
    /// <param name="sampleTime">Sample interval.</param>
    /// <param name="initialState">Initial state. Null starts at zero.</param>
    /// <param name="context">Execution policy for independent state updates. Null uses the ambient context. The time recurrence stays sequential.</param>
    /// <returns>Outputs and states, one row per sample.</returns>
    public static (T[,] Output, T[,] State) ContinuousResponse<T>(StateSpaceSystem<T> system, T[,] input, T sampleTime, T[]? initialState = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => SimulateContinuous(system, input, sampleTime, initialState, context);

    /// <summary>Simulates the discrete response to an initial state with zero input.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">Discrete system.</param>
    /// <param name="initialState">Initial state.</param>
    /// <param name="samples">Number of samples.</param>
    /// <param name="context">Execution policy for independent state updates. Null uses the ambient context.</param>
    /// <returns>Outputs and states, one row per sample.</returns>
    public static (T[,] Output, T[,] State) DiscreteInitialResponse<T>(StateSpaceSystem<T> system, T[] initialState, int samples, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var input = new T[Math.Max(samples, 0), system.B.Columns];
        return SimulateDiscrete(system, input, initialState, context);
    }

    /// <summary>Simulates the continuous response to an initial state with zero input.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">Continuous system.</param>
    /// <param name="initialState">Initial state.</param>
    /// <param name="samples">Number of samples.</param>
    /// <param name="sampleTime">Sample interval.</param>
    /// <param name="context">Execution policy for independent state updates. Null uses the ambient context.</param>
    /// <returns>Outputs and states, one row per sample.</returns>
    public static (T[,] Output, T[,] State) ContinuousInitialResponse<T>(StateSpaceSystem<T> system, T[] initialState, int samples, T sampleTime, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var input = new T[Math.Max(samples, 0), system.B.Columns];
        return SimulateContinuous(system, input, sampleTime, initialState, context);
    }

    /// <summary>Evaluates Nichols coordinates of a transfer function.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="system">Transfer function.</param>
    /// <param name="frequencies">Frequencies in radians per second.</param>
    /// <param name="context">Execution policy for independent frequency points. Null uses the ambient context.</param>
    /// <returns>Phase, magnitude, and frequency samples.</returns>
    public static NicholsData<T> Nichols<T>(TransferFunction<T> system, T[] frequencies, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var bode = Bode(system, frequencies, context);
        return new NicholsData<T>(bode.PhaseDegrees, bode.MagnitudeDb, bode.Frequency);
    }

    /// <summary>Evaluates singular values of a state-space frequency response.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">State-space system.</param>
    /// <param name="frequencies">Frequencies in radians per second.</param>
    /// <param name="context">Execution policy for independent frequency points. Null uses the ambient context.</param>
    /// <returns>Singular values, one row per frequency, in decreasing order.</returns>
    public static T[,] SingularValueResponse<T>(StateSpaceSystem<T> system, T[] frequencies, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int outputs = system.C.Rows;
        int inputs = system.B.Columns;
        int count = Math.Min(outputs, inputs);
        var values = new T[frequencies.Length, count];
        ComputingContextExecution.ForEach(context, 0, frequencies.Length, i =>
        {
            var response = FrequencyMatrix(system, frequencies[i], context);
            var singular = HermitianSingularValues(response, context);
            for (int k = 0; k < count; k++)
                values[i, k] = k < singular.Length ? singular[k] : T.Zero;
        }, workPerItem: system.A.Rows * system.A.Rows);
        return values;
    }

    /// <summary>Finds every gain crossing and phase crossing of a Bode response.</summary>
    /// <typeparam name="T">Floating-point type of the response.</typeparam>
    /// <param name="bode">Bode samples ordered by increasing frequency.</param>
    /// <param name="context">Execution policy for independent frequency intervals. Null uses the ambient context. Phase unwrapping stays sequential.</param>
    /// <returns>Gain margins with their frequencies, and phase margins with their frequencies.</returns>
    public static (T[] GainMargins, T[] GainFrequencies, T[] PhaseMargins, T[] PhaseFrequencies) AllMargins<T>(BodeData<T> bode, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int count = bode.Frequency.Length;
        var phase = new T[count];
        if (count > 0)
            phase[0] = bode.PhaseDegrees[0];
        T halfTurn = T.CreateChecked(180);
        T fullTurn = T.CreateChecked(360);
        for (int i = 1; i < count; i++)
        {
            T delta = bode.PhaseDegrees[i] - bode.PhaseDegrees[i - 1];
            while (delta > halfTurn)
                delta -= fullTurn;
            while (delta < -halfTurn)
                delta += fullTurn;
            phase[i] = phase[i - 1] + delta;
        }

        var gainMargins = new List<T>();
        var gainFrequencies = new List<T>();
        var phaseMargins = new List<T>();
        var phaseFrequencies = new List<T>();
        var foundGain = new List<(T Margin, T Frequency)>[count];
        var foundPhase = new (bool Found, T Margin, T Frequency)[count];
        ComputingContextExecution.ForEach(context, 1, count, i =>
        {
            var local = new List<(T Margin, T Frequency)>();
            T previousPhase = phase[i - 1];
            T currentPhase = phase[i];
            T low = T.Min(previousPhase, currentPhase);
            T high = T.Max(previousPhase, currentPhase);
            int first = (int)double.Floor(double.CreateChecked((low + halfTurn) / fullTurn)) - 1;
            int last = (int)double.Ceiling(double.CreateChecked((high + halfTurn) / fullTurn)) + 1;
            for (int turn = first; turn <= last; turn++)
            {
                T target = -halfTurn + fullTurn * T.CreateChecked(turn);
                if ((previousPhase - target) * (currentPhase - target) > T.Zero || previousPhase == currentPhase)
                    continue;
                if (target < low || target > high)
                    continue;
                T fraction = (target - previousPhase) / (currentPhase - previousPhase);
                T magnitudeDb = bode.MagnitudeDb[i - 1] + fraction * (bode.MagnitudeDb[i] - bode.MagnitudeDb[i - 1]);
                T magnitude = T.Pow(T.CreateChecked(10), magnitudeDb / T.CreateChecked(20));
                if (magnitude <= T.Zero)
                    continue;
                local.Add((T.One / magnitude, bode.Frequency[i - 1] + fraction * (bode.Frequency[i] - bode.Frequency[i - 1])));
            }

            foundGain[i] = local;
            T previousDb = bode.MagnitudeDb[i - 1];
            T currentDb = bode.MagnitudeDb[i];
            if (previousDb * currentDb <= T.Zero && previousDb != currentDb)
            {
                T fraction = -previousDb / (currentDb - previousDb);
                T crossedPhase = previousPhase + fraction * (currentPhase - previousPhase);
                T candidate = halfTurn + crossedPhase;
                while (candidate > halfTurn)
                    candidate -= fullTurn;
                while (candidate < -halfTurn)
                    candidate += fullTurn;
                foundPhase[i] = (true, candidate, bode.Frequency[i - 1] + fraction * (bode.Frequency[i] - bode.Frequency[i - 1]));
            }
        }, workPerItem: 8);

        for (int i = 1; i < count; i++)
        {
            if (foundGain[i] is not null)
            {
                foreach (var item in foundGain[i])
                {
                    gainMargins.Add(item.Margin);
                    gainFrequencies.Add(item.Frequency);
                }
            }

            if (foundPhase[i].Found)
            {
                phaseMargins.Add(foundPhase[i].Margin);
                phaseFrequencies.Add(foundPhase[i].Frequency);
            }
        }

        return (gainMargins.ToArray(), gainFrequencies.ToArray(), phaseMargins.ToArray(), phaseFrequencies.ToArray());
    }

    /// <summary>Tunes proportional, integral, and derivative gains for target gain and phase margins.</summary>
    /// <typeparam name="T">Floating-point type of the plant.</typeparam>
    /// <param name="plant">Plant transfer function.</param>
    /// <param name="gainMargin">Target gain margin as a linear ratio.</param>
    /// <param name="phaseMarginDegrees">Target phase margin in degrees.</param>
    /// <param name="frequencies">Frequencies used to search the crossovers. Null uses a logarithmic grid.</param>
    /// <param name="context">Execution policy for independent candidate evaluations. Null uses the ambient context.</param>
    /// <returns>Proportional, integral, and derivative gains.</returns>
    public static (T Proportional, T Integral, T Derivative) TunePid<T>(
        TransferFunction<T> plant,
        T gainMargin,
        T phaseMarginDegrees,
        T[]? frequencies = null,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        frequencies ??= LogGrid<T>(48);
        var best = (Proportional: T.One, Integral: T.Zero, Derivative: T.Zero, Score: T.PositiveInfinity);
        var candidates = new (T Proportional, T Integral, T Derivative, T Score)[frequencies.Length];
        ComputingContextExecution.ForEach(context, 0, frequencies.Length, i =>
        {
            candidates[i] = (T.One, T.Zero, T.Zero, T.PositiveInfinity);
            T wc = frequencies[i];
            if (wc <= T.Zero)
                return;
            var plantAtCrossover = PlantResponse(plant, wc);
            T magnitude = Complex<T>.Abs(plantAtCrossover);
            if (magnitude <= T.CreateChecked(1e-12))
                return;
            T plantPhase = T.Atan2(plantAtCrossover.Imaginary, plantAtCrossover.Real);
            T desiredPhase = -T.Pi + phaseMarginDegrees * T.Pi / T.CreateChecked(180) - plantPhase;
            T controllerMagnitude = T.One / magnitude;
            T kp = controllerMagnitude * T.Cos(desiredPhase);
            T imaginary = controllerMagnitude * T.Sin(desiredPhase);
            T localBest = T.PositiveInfinity;
            var local = candidates[i];
            for (int j = 0; j < frequencies.Length; j++)
            {
                T wp = frequencies[j];
                if (wp <= T.Zero || T.Abs(wp - wc) <= T.CreateChecked(1e-9))
                    continue;
                var plantAtPhase = PlantResponse(plant, wp);
                T phaseMagnitude = Complex<T>.Abs(plantAtPhase);
                if (phaseMagnitude <= T.CreateChecked(1e-12) || gainMargin == T.Zero)
                    continue;
                T phaseAngle = T.Atan2(plantAtPhase.Imaginary, plantAtPhase.Real);
                T controllerPhase = -T.Pi - phaseAngle;
                T phaseControllerMagnitude = T.One / (T.Abs(gainMargin) * phaseMagnitude);
                T realAtPhase = phaseControllerMagnitude * T.Cos(controllerPhase);
                T imaginaryAtPhase = phaseControllerMagnitude * T.Sin(controllerPhase);
                T kd = (imaginary * wc - imaginaryAtPhase * wp) / (wc * wc - wp * wp);
                T ki = kd * wc * wc - imaginary * wc;
                T mismatch = T.Abs(realAtPhase - kp);
                if (mismatch < localBest)
                {
                    localBest = mismatch;
                    local = (kp, ki, kd, mismatch);
                }
            }

            candidates[i] = local;
        }, workPerItem: frequencies.Length);
        foreach (var candidate in candidates)
            if (candidate.Score < best.Score)
                best = candidate;
        return (best.Proportional, best.Integral, best.Derivative);
    }

    /// <summary>Computes the steady-state discrete Kalman estimator gain.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="c">Output matrix.</param>
    /// <param name="processNoise">Process-noise covariance.</param>
    /// <param name="measurementNoise">Measurement-noise covariance.</param>
    /// <param name="context">Execution policy for matrix products. Null uses the ambient context. The covariance iteration stays sequential.</param>
    /// <returns>Estimator gain with one row per state and one column per output.</returns>
    public static Matrix<T> KalmanGain<T>(Matrix<T> a, Matrix<T> c, Matrix<T> processNoise, Matrix<T> measurementNoise, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = a.Rows;
        var covariance = Matrix<T>.Eye(n);
        var gain = new Matrix<T>(n, c.Rows);
        var at = a.Transpose();
        var ct = c.Transpose();
        for (int iteration = 0; iteration < 80; iteration++)
        {
            var predicted = Matrix<T>.Multiply(Matrix<T>.Multiply(a, covariance, context), at, context) + processNoise;
            var innovation = Matrix<T>.Multiply(Matrix<T>.Multiply(c, predicted, context), ct, context) + measurementNoise;
            for (int i = 0; i < innovation.Rows; i++)
                innovation[i, i] += T.CreateChecked(1e-12);
            gain = SolveRight(innovation.Transpose(), Matrix<T>.Multiply(c, predicted, context), context).Transpose();
            var correction = Matrix<T>.Eye(n) - Matrix<T>.Multiply(gain, c, context);
            var next = Matrix<T>.Multiply(correction, predicted, context);
            T change = T.Zero;
            for (int row = 0; row < n; row++)
                for (int column = 0; column < n; column++)
                    change = T.Max(change, T.Abs(next[row, column] - covariance[row, column]));
            covariance = next;
            if (change <= T.CreateChecked(1e-10))
                break;
        }

        return gain;
    }

    /// <summary>Computes the controllability Gramian.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">State-space system.</param>
    /// <param name="discrete">True for a discrete system.</param>
    /// <param name="context">Execution policy for the Gramian solve. Null uses the ambient context.</param>
    /// <returns>Controllability Gramian.</returns>
    public static Matrix<T> ControllabilityGramian<T>(StateSpaceSystem<T> system, bool discrete = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var product = Matrix<T>.Multiply(system.B, system.B.Transpose(), context);
        if (discrete)
            return MatrixAdvanced.DiscreteLyapunov(system.A, product, context);
        return MatrixAdvanced.Lyapunov(system.A, Negate(product, context), context);
    }

    /// <summary>Computes the observability Gramian.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">State-space system.</param>
    /// <param name="discrete">True for a discrete system.</param>
    /// <param name="context">Execution policy for the Gramian solve. Null uses the ambient context.</param>
    /// <returns>Observability Gramian.</returns>
    public static Matrix<T> ObservabilityGramian<T>(StateSpaceSystem<T> system, bool discrete = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var product = Matrix<T>.Multiply(system.C.Transpose(), system.C, context);
        if (discrete)
            return MatrixAdvanced.DiscreteLyapunov(system.A.Transpose(), product, context);
        return MatrixAdvanced.Lyapunov(system.A.Transpose(), Negate(product, context), context);
    }

    /// <summary>Computes a balanced realization and its Hankel singular values.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">Stable state-space system.</param>
    /// <param name="discrete">True for a discrete system.</param>
    /// <param name="context">Execution policy for the Gramian and products. Null uses the ambient context.</param>
    /// <returns>Balanced system and Hankel singular values.</returns>
    public static (StateSpaceSystem<T> System, T[] HankelSingularValues) BalancedRealization<T>(StateSpaceSystem<T> system, bool discrete = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var wc = ControllabilityGramian(system, discrete, context);
        var wo = ObservabilityGramian(system, discrete, context);
        var left = SymmetricSquareRoot(wc, context);
        var middle = Matrix<T>.Multiply(Matrix<T>.Multiply(left, wo, context), left, context);
        var eigen = MatrixDecomposition.SymmetricEigendecomposition(middle, context: context);
        int n = system.A.Rows;
        var order = Enumerable.Range(0, n).OrderByDescending(i => eigen.Eigenvalues[i]).ToArray();
        var hankel = new T[n];
        var transform = new Matrix<T>(n, n);
        var inverse = new Matrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, column =>
        {
            int source = order[column];
            T value = T.Max(eigen.Eigenvalues[source], T.Zero);
            hankel[column] = T.Sqrt(value);
            T scale = value <= T.CreateChecked(1e-18) ? T.Zero : T.Pow(value, T.CreateChecked(-0.25));
            T inverseScale = value <= T.CreateChecked(1e-18) ? T.Zero : T.Pow(value, T.CreateChecked(0.25));
            for (int row = 0; row < n; row++)
            {
                T sum = T.Zero;
                T weighted = T.Zero;
                for (int k = 0; k < n; k++)
                {
                    sum += left[row, k] * eigen.Eigenvectors[k, source];
                    weighted += left[row, k] * eigen.Eigenvectors[k, source];
                }

                transform[row, column] = sum * scale;
                inverse[row, column] = weighted * inverseScale;
            }
        }, workPerItem: (long)n * n);

        var inverseTransform = SolveRight(transform, Matrix<T>.Eye(n), context);
        var balancedA = Matrix<T>.Multiply(Matrix<T>.Multiply(inverseTransform, system.A, context), transform, context);
        var balancedB = Matrix<T>.Multiply(inverseTransform, system.B, context);
        var balancedC = Matrix<T>.Multiply(system.C, transform, context);
        return (new StateSpaceSystem<T>(balancedA, balancedB, balancedC, CloneMatrix(system.D, context)), hankel);
    }

    /// <summary>Reduces a balanced realization to the requested order.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">Stable state-space system.</param>
    /// <param name="order">Number of states to keep.</param>
    /// <param name="discrete">True for a discrete system.</param>
    /// <param name="context">Execution policy forwarded to the balanced realization. Null uses the ambient context.</param>
    /// <returns>Reduced system.</returns>
    public static StateSpaceSystem<T> BalancedReduction<T>(StateSpaceSystem<T> system, int order, bool discrete = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var balanced = BalancedRealization(system, discrete, context).System;
        int keep = Math.Clamp(order, 1, balanced.A.Rows);
        return Truncate(balanced, keep);
    }

    /// <summary>Removes uncontrollable and unobservable states.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">State-space system.</param>
    /// <param name="context">Execution policy for the rank decisions and products. Null uses the ambient context.</param>
    /// <returns>Minimal realization.</returns>
    public static StateSpaceSystem<T> MinimalRealization<T>(StateSpaceSystem<T> system, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var controllability = ControllabilityMatrix(system.A, system.B, context);
        var controllable = LeftBasis(controllability, context);
        int controllableCount = controllable.Columns;
        var ac = Project(controllable, system.A, context);
        var bc = Matrix<T>.Multiply(controllable.Transpose(), system.B, context);
        var cc = Matrix<T>.Multiply(system.C, controllable, context);
        var observability = ObservabilityMatrix(ac, cc, context);
        var observable = RightBasis(observability, context);
        var reduced = new StateSpaceSystem<T>(
            Project(observable, ac, context),
            Matrix<T>.Multiply(observable.Transpose(), bc, context),
            Matrix<T>.Multiply(cc, observable, context),
            CloneMatrix(system.D, context));
        _ = controllableCount;
        return reduced;
    }

    /// <summary>Computes linear-quadratic Gaussian gains from the regulator and the Kalman estimator.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="c">Output matrix.</param>
    /// <param name="q">State weight.</param>
    /// <param name="r">Input weight.</param>
    /// <param name="processNoise">Process-noise covariance.</param>
    /// <param name="measurementNoise">Measurement-noise covariance.</param>
    /// <param name="context">Execution policy for the Riccati and estimator products. Null uses the ambient context.</param>
    /// <returns>Regulator gain and estimator gain.</returns>
    public static (Matrix<T> Regulator, Matrix<T> Estimator) Lqg<T>(
        Matrix<T> a,
        Matrix<T> b,
        Matrix<T> c,
        Matrix<T> q,
        Matrix<T> r,
        Matrix<T> processNoise,
        Matrix<T> measurementNoise,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => (Lqr(a, b, q, r, context), KalmanGain(a, c, processNoise, measurementNoise, context));

    /// <summary>Computes an H2 state-feedback gain.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="q">State weight.</param>
    /// <param name="r">Input weight.</param>
    /// <param name="discrete">True for a discrete system.</param>
    /// <param name="context">Execution policy for the Riccati products. Null uses the ambient context.</param>
    /// <returns>State-feedback gain.</returns>
    public static Matrix<T> H2StateFeedback<T>(Matrix<T> a, Matrix<T> b, Matrix<T> q, Matrix<T> r, bool discrete = false, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => discrete ? Lqr(a, b, q, r, context) : LqrContinuous(a, b, q, r, context);

    /// <summary>Computes an H-infinity state-feedback gain from a Riccati equation.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Control input matrix.</param>
    /// <param name="disturbance">Disturbance input matrix. Null uses the identity.</param>
    /// <param name="q">State weight.</param>
    /// <param name="r">Input weight.</param>
    /// <param name="gamma">Attenuation level. The solver increases it when the Riccati equation has no stabilizing solution.</param>
    /// <param name="discrete">True for a discrete system.</param>
    /// <param name="context">Execution policy for matrix products. Null uses the ambient context.</param>
    /// <returns>State-feedback gain.</returns>
    public static Matrix<T> HInfinityStateFeedback<T>(
        Matrix<T> a,
        Matrix<T> b,
        Matrix<T>? disturbance,
        Matrix<T> q,
        Matrix<T> r,
        T gamma,
        bool discrete = false,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        disturbance ??= Matrix<T>.Eye(a.Rows);
        if (gamma <= T.Zero)
            gamma = T.One;
        Exception? last = null;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                return discrete
                    ? DiscreteHInfinity(a, b, disturbance, q, r, gamma, context)
                    : ContinuousHInfinity(a, b, disturbance, q, r, gamma, context);
            }
            catch (Exception ex)
            {
                last = ex;
                gamma *= T.CreateChecked(1.5);
            }
        }

        throw new InvalidOperationException("The H-infinity Riccati equation did not produce a stabilizing gain.", last);
    }

    static StateSpaceSystem<T> ZeroOrderHoldToContinuous<T>(StateSpaceSystem<T> system, T sampleTime, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var continuousA = MatrixAdvanced.Logm(system.A, context) / sampleTime;
        var integral = IntegralExponential(continuousA, sampleTime, context);
        var continuousB = SolveRight(integral, system.B, context);
        return new StateSpaceSystem<T>(continuousA, continuousB, CloneMatrix(system.C, context), CloneMatrix(system.D, context));
    }

    static StateSpaceSystem<T> TustinToContinuous<T>(StateSpaceSystem<T> system, T sampleTime, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = system.A.Rows;
        var sum = CloneMatrix(system.A, context);
        for (int i = 0; i < n; i++)
            sum[i, i] += T.One;
        var difference = CloneMatrix(system.A, context);
        for (int i = 0; i < n; i++)
            difference[i, i] -= T.One;
        var continuousA = SolveRight(sum, difference, context);
        T scale = T.CreateChecked(2) / sampleTime;
        for (int row = 0; row < n; row++)
            for (int column = 0; column < n; column++)
                continuousA[row, column] *= scale;
        var half = continuousA / T.CreateChecked(2) * sampleTime;
        var shifted = Matrix<T>.Eye(n) - half;
        var continuousB = Matrix<T>.Multiply(shifted, system.B, context) / sampleTime;
        var mapped = SolveRight(shifted, system.B, context);
        var continuousD = CloneMatrix(system.D, context);
        var correction = Matrix<T>.Multiply(system.C, mapped, context) * (sampleTime / T.CreateChecked(2));
        for (int row = 0; row < continuousD.Rows; row++)
            for (int column = 0; column < continuousD.Columns; column++)
                continuousD[row, column] -= correction[row, column];
        return new StateSpaceSystem<T>(continuousA, continuousB, CloneMatrix(system.C, context), continuousD);
    }

    static StateSpaceSystem<T> TustinToDiscrete<T>(StateSpaceSystem<T> system, T sampleTime, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = system.A.Rows;
        var half = system.A * (sampleTime / T.CreateChecked(2));
        var left = Matrix<T>.Eye(n) - half;
        var right = Matrix<T>.Eye(n) + half;
        var discreteA = SolveRight(left, right, context);
        var discreteB = Matrix<T>.Multiply(SolveRight(left, system.B, context), IdentityScale(system.B.Columns, sampleTime), context);
        var mapped = SolveRight(left, system.B, context);
        var discreteD = CloneMatrix(system.D, context);
        var correction = Matrix<T>.Multiply(system.C, mapped, context) * (sampleTime / T.CreateChecked(2));
        for (int row = 0; row < discreteD.Rows; row++)
            for (int column = 0; column < discreteD.Columns; column++)
                discreteD[row, column] += correction[row, column];
        return new StateSpaceSystem<T>(discreteA, discreteB, CloneMatrix(system.C, context), discreteD);
    }

    static StateSpaceSystem<T> FirstOrderHold<T>(StateSpaceSystem<T> system, T sampleTime, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = system.A.Rows;
        int inputs = system.B.Columns;
        var discreteA = MatrixAdvanced.Expm(system.A * sampleTime, context);
        var zeroOrder = IntegralExponential(system.A, sampleTime, context);
        var firstMoment = FirstMoment(system.A, sampleTime, context);
        var held = Matrix<T>.Multiply(zeroOrder - firstMoment, system.B, context);
        var next = Matrix<T>.Multiply(firstMoment, system.B, context);
        var augmentedA = new Matrix<T>(n + inputs, n + inputs);
        var augmentedB = new Matrix<T>(n + inputs, inputs);
        for (int row = 0; row < n; row++)
        {
            for (int column = 0; column < n; column++)
                augmentedA[row, column] = discreteA[row, column];
            for (int column = 0; column < inputs; column++)
            {
                augmentedA[row, n + column] = held[row, column];
                augmentedB[row, column] = next[row, column];
            }
        }

        for (int input = 0; input < inputs; input++)
            augmentedB[n + input, input] = T.One;
        var augmentedC = new Matrix<T>(system.C.Rows, n + inputs);
        for (int row = 0; row < system.C.Rows; row++)
            for (int column = 0; column < n; column++)
                augmentedC[row, column] = system.C[row, column];
        return new StateSpaceSystem<T>(augmentedA, augmentedB, augmentedC, CloneMatrix(system.D, context));
    }

    static StateSpaceSystem<T> ImpulseInvariant<T>(StateSpaceSystem<T> system, T sampleTime, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var discreteA = MatrixAdvanced.Expm(system.A * sampleTime, context);
        var discreteC = Matrix<T>.Multiply(system.C, discreteA, context) * sampleTime;
        var discreteD = CloneMatrix(system.D, context);
        var feed = Matrix<T>.Multiply(system.C, system.B, context) * sampleTime;
        for (int row = 0; row < discreteD.Rows; row++)
            for (int column = 0; column < discreteD.Columns; column++)
                discreteD[row, column] += feed[row, column];
        return new StateSpaceSystem<T>(discreteA, CloneMatrix(system.B, context), discreteC, discreteD);
    }

    static StateSpaceSystem<T> MatchedConversion<T>(StateSpaceSystem<T> system, T sampleTime, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (system.B.Columns != 1 || system.C.Rows != 1)
        {
            var discreteA = MatrixAdvanced.Expm(system.A * sampleTime, context);
            var discrete = ContinuousToDiscrete(system, sampleTime, context);
            return new StateSpaceSystem<T>(discreteA, discrete.B, CloneMatrix(system.C, context), CloneMatrix(system.D, context));
        }

        var transfer = SsToTf(system, context);
        var zeros = transfer.Zeros ?? [];
        var poles = transfer.Poles ?? [];
        var mappedZeros = zeros.Select(zero => Complex<T>.Exp(zero * sampleTime)).ToArray();
        var mappedPoles = poles.Select(pole => Complex<T>.Exp(pole * sampleTime)).ToArray();
        int extra = Math.Max(0, poles.Length - zeros.Length - (system.D[0, 0] == T.Zero ? 0 : 0));
        if (zeros.Length < poles.Length)
        {
            var filled = mappedZeros.ToList();
            int missing = poles.Length - zeros.Length;
            for (int i = 0; i < missing; i++)
                filled.Add(new Complex<T>(-T.One, T.Zero));
            mappedZeros = filled.ToArray();
        }

        _ = extra;
        var numerator = PolynomialFromRoots(mappedZeros);
        var denominator = PolynomialFromRoots(mappedPoles);
        T continuousDc = EvaluatePolynomial(transfer.Numerator, T.Zero) / Nonzero(EvaluatePolynomial(transfer.Denominator, T.Zero));
        T discreteDc = EvaluatePolynomial(numerator, T.One) / Nonzero(EvaluatePolynomial(denominator, T.One));
        T scale = T.Abs(discreteDc) <= T.CreateChecked(1e-12) ? transfer.Gain : continuousDc / discreteDc;
        if (!T.IsFinite(scale))
            scale = transfer.Gain;
        for (int i = 0; i < numerator.Length; i++)
            numerator[i] *= scale;
        return TfToSs(new TransferFunction<T>(numerator, denominator), context);
    }

    static (T[,] Output, T[,] State) SimulateDiscrete<T>(StateSpaceSystem<T> system, T[,] input, T[]? initialState, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int samples = input.GetLength(0);
        int states = system.A.Rows;
        int outputs = system.C.Rows;
        var state = new T[states];
        if (initialState is not null)
            Array.Copy(initialState, state, Math.Min(states, initialState.Length));
        var output = new T[samples, outputs];
        var trajectory = new T[samples, states];
        for (int sample = 0; sample < samples; sample++)
        {
            for (int row = 0; row < states; row++)
                trajectory[sample, row] = state[row];
            ComputingContextExecution.ForEach(context, 0, outputs, row =>
            {
                T sum = T.Zero;
                for (int column = 0; column < states; column++)
                    sum += system.C[row, column] * state[column];
                for (int column = 0; column < system.B.Columns; column++)
                    sum += system.D[row, column] * input[sample, column];
                output[sample, row] = sum;
            }, workPerItem: states);
            var next = new T[states];
            ComputingContextExecution.ForEach(context, 0, states, row =>
            {
                T sum = T.Zero;
                for (int column = 0; column < states; column++)
                    sum += system.A[row, column] * state[column];
                for (int column = 0; column < system.B.Columns; column++)
                    sum += system.B[row, column] * input[sample, column];
                next[row] = sum;
            }, workPerItem: states);
            state = next;
        }

        return (output, trajectory);
    }

    static (T[,] Output, T[,] State) SimulateContinuous<T>(StateSpaceSystem<T> system, T[,] input, T sampleTime, T[]? initialState, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int samples = input.GetLength(0);
        int states = system.A.Rows;
        int outputs = system.C.Rows;
        var state = new T[states];
        if (initialState is not null)
            Array.Copy(initialState, state, Math.Min(states, initialState.Length));
        var output = new T[samples, outputs];
        var trajectory = new T[samples, states];
        for (int sample = 0; sample < samples; sample++)
        {
            for (int row = 0; row < states; row++)
                trajectory[sample, row] = state[row];
            ComputingContextExecution.ForEach(context, 0, outputs, row =>
            {
                T sum = T.Zero;
                for (int column = 0; column < states; column++)
                    sum += system.C[row, column] * state[column];
                for (int column = 0; column < system.B.Columns; column++)
                    sum += system.D[row, column] * input[sample, column];
                output[sample, row] = sum;
            }, workPerItem: states);
            var k1 = ContinuousSlope(system, state, input, sample, context);
            var k2 = ContinuousSlope(system, AddScaledState(state, k1, sampleTime / T.CreateChecked(2), context), input, sample, context);
            var k3 = ContinuousSlope(system, AddScaledState(state, k2, sampleTime / T.CreateChecked(2), context), input, sample, context);
            var k4 = ContinuousSlope(system, AddScaledState(state, k3, sampleTime, context), input, sample, context);
            var next = new T[states];
            ComputingContextExecution.ForEach(context, 0, states, row =>
                next[row] = state[row] + sampleTime * (k1[row] + T.CreateChecked(2) * k2[row] + T.CreateChecked(2) * k3[row] + k4[row]) / T.CreateChecked(6), workPerItem: 1);
            state = next;
        }

        return (output, trajectory);
    }

    static T[] ContinuousSlope<T>(StateSpaceSystem<T> system, T[] state, T[,] input, int sample, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var slope = new T[state.Length];
        ComputingContextExecution.ForEach(context, 0, state.Length, row =>
        {
            T sum = T.Zero;
            for (int column = 0; column < state.Length; column++)
                sum += system.A[row, column] * state[column];
            for (int column = 0; column < system.B.Columns; column++)
                sum += system.B[row, column] * input[sample, column];
            slope[row] = sum;
        }, workPerItem: state.Length);
        return slope;
    }

    static T[] AddScaledState<T>(T[] state, T[] slope, T scale, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var next = new T[state.Length];
        ComputingContextExecution.ForEach(context, 0, state.Length, i => next[i] = state[i] + scale * slope[i], workPerItem: 1);
        return next;
    }

    static Matrix<T> IntegralExponential<T>(Matrix<T> a, T sampleTime, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = a.Rows;
        var term = Matrix<T>.Eye(n) * sampleTime;
        var sum = CloneMatrix(term, context);
        var scaled = a * sampleTime;
        for (int k = 1; k <= 24; k++)
        {
            term = Matrix<T>.Multiply(term, scaled, context) / T.CreateChecked(k + 1);
            sum = sum + term;
        }

        return sum;
    }

    static Matrix<T> FirstMoment<T>(Matrix<T> a, T sampleTime, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var zeroOrder = IntegralExponential(a, sampleTime, context);
        int n = a.Rows;
        var term = Matrix<T>.Eye(n) * (sampleTime * sampleTime / T.CreateChecked(2));
        var integral = CloneMatrix(term, context);
        var scaled = a * sampleTime;
        for (int k = 1; k <= 24; k++)
        {
            term = Matrix<T>.Multiply(term, scaled, context) * T.CreateChecked(k + 1) / T.CreateChecked(k);
            term = term / T.CreateChecked(k + 2) * T.CreateChecked(k + 1);
            integral = integral + Matrix<T>.Eye(n);
        }

        _ = integral;
        var moment = Matrix<T>.Eye(n) * (sampleTime / T.CreateChecked(2));
        var power = Matrix<T>.Eye(n);
        var scaledA = a * sampleTime;
        for (int k = 1; k <= 24; k++)
        {
            power = Matrix<T>.Multiply(power, scaledA, context) / T.CreateChecked(k);
            moment = moment + power * (sampleTime / T.CreateChecked(k + 2));
        }

        return zeroOrder - moment;
    }

    static (T[,] Real, T[,] Imag) FrequencyMatrix<T>(StateSpaceSystem<T> system, T frequency, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = system.A.Rows;
        var real = new T[n, n];
        var imag = new T[n, n];
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < n; column++)
                real[row, column] = -system.A[row, column];
            real[row, row] += T.Zero;
            imag[row, row] = frequency;
        }, workPerItem: n);

        var inverse = InvertComplex(real, imag, context);
        var solvedReal = new T[n, system.B.Columns];
        var solvedImag = new T[n, system.B.Columns];
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < system.B.Columns; column++)
            {
                T sumReal = T.Zero, sumImag = T.Zero;
                for (int k = 0; k < n; k++)
                {
                    sumReal += inverse.Real[row, k] * system.B[k, column];
                    sumImag += inverse.Imag[row, k] * system.B[k, column];
                }

                solvedReal[row, column] = sumReal;
                solvedImag[row, column] = sumImag;
            }
        }, workPerItem: (long)n * system.B.Columns);

        int outputs = system.C.Rows;
        int inputs = system.B.Columns;
        var responseReal = new T[outputs, inputs];
        var responseImag = new T[outputs, inputs];
        ComputingContextExecution.ForEach(context, 0, outputs, row =>
        {
            for (int column = 0; column < inputs; column++)
            {
                T sumReal = system.D[row, column];
                T sumImag = T.Zero;
                for (int k = 0; k < n; k++)
                {
                    sumReal += system.C[row, k] * solvedReal[k, column];
                    sumImag += system.C[row, k] * solvedImag[k, column];
                }

                responseReal[row, column] = sumReal;
                responseImag[row, column] = sumImag;
            }
        }, workPerItem: (long)inputs * n);

        return (responseReal, responseImag);
    }

    static T[] HermitianSingularValues<T>((T[,] Real, T[,] Imag) response, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int rows = response.Real.GetLength(0);
        int columns = response.Real.GetLength(1);
        var gram = new Matrix<T>(2 * columns, 2 * columns);
        ComputingContextExecution.ForEach(context, 0, columns, i =>
        {
            for (int j = 0; j < columns; j++)
            {
                T real = T.Zero, imag = T.Zero;
                for (int row = 0; row < rows; row++)
                {
                    T ar = response.Real[row, i];
                    T ai = response.Imag[row, i];
                    T br = response.Real[row, j];
                    T bi = response.Imag[row, j];
                    real += ar * br + ai * bi;
                    imag += ar * bi - ai * br;
                }

                gram[i, j] = real;
                gram[i, columns + j] = -imag;
                gram[columns + i, j] = imag;
                gram[columns + i, columns + j] = real;
            }
        }, workPerItem: (long)columns * rows);

        var eigen = MatrixAdvanced.Eigen(gram, context);
        var values = eigen.Values.Select(value => T.Sqrt(T.Max(value.Real, T.Zero))).OrderByDescending(value => value).ToArray();
        return values.Take(columns).ToArray();
    }

    static (T[,] Real, T[,] Imag) InvertComplex<T>(T[,] real, T[,] imag, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = real.GetLength(0);
        var a = new T[n, 2 * n];
        var b = new T[n, 2 * n];
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < n; column++)
            {
                a[row, column] = real[row, column];
                b[row, column] = imag[row, column];
            }

            a[row, n + row] = T.One;
        }, workPerItem: n);

        for (int column = 0; column < n; column++)
        {
            int pivot = column;
            T best = Magnitude(a[column, column], b[column, column]);
            for (int row = column + 1; row < n; row++)
            {
                T candidate = Magnitude(a[row, column], b[row, column]);
                if (candidate > best)
                {
                    best = candidate;
                    pivot = row;
                }
            }

            if (pivot != column)
            {
                for (int j = 0; j < 2 * n; j++)
                {
                    (a[column, j], a[pivot, j]) = (a[pivot, j], a[column, j]);
                    (b[column, j], b[pivot, j]) = (b[pivot, j], b[column, j]);
                }
            }

            T pivotReal = a[column, column];
            T pivotImag = b[column, column];
            T denom = pivotReal * pivotReal + pivotImag * pivotImag;
            if (denom == T.Zero)
                denom = T.CreateChecked(1e-18);
            for (int j = 0; j < 2 * n; j++)
            {
                T realPart = (a[column, j] * pivotReal + b[column, j] * pivotImag) / denom;
                T imagPart = (b[column, j] * pivotReal - a[column, j] * pivotImag) / denom;
                a[column, j] = realPart;
                b[column, j] = imagPart;
            }

            int pivotColumn = column;
            ComputingContextExecution.ForEach(context, 0, n, row =>
            {
                if (row == pivotColumn)
                    return;
                T factorReal = a[row, pivotColumn];
                T factorImag = b[row, pivotColumn];
                for (int j = 0; j < 2 * n; j++)
                {
                    T realPart = factorReal * a[pivotColumn, j] - factorImag * b[pivotColumn, j];
                    T imagPart = factorReal * b[pivotColumn, j] + factorImag * a[pivotColumn, j];
                    a[row, j] -= realPart;
                    b[row, j] -= imagPart;
                }
            }, workPerItem: 2 * n);
        }

        var inverseReal = new T[n, n];
        var inverseImag = new T[n, n];
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < n; column++)
            {
                inverseReal[row, column] = a[row, n + column];
                inverseImag[row, column] = b[row, n + column];
            }
        }, workPerItem: n);

        return (inverseReal, inverseImag);
    }

    static T Magnitude<T>(T real, T imag) where T : struct, IFloatingPointIeee754<T>
        => T.Sqrt(real * real + imag * imag);

    static Complex<T> PlantResponse<T>(TransferFunction<T> plant, T frequency)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var point = new Complex<T>(T.Zero, frequency);
        return EvaluateComplex(plant.Numerator, point) / EvaluateComplex(plant.Denominator, point);
    }

    static Complex<T> EvaluateComplex<T>(T[] coefficients, Complex<T> point)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var value = Complex<T>.Zero;
        foreach (T coefficient in coefficients)
            value = value * point + new Complex<T>(coefficient, T.Zero);
        return value;
    }

    static T[] LogGrid<T>(int count) where T : struct, IFloatingPointIeee754<T>
    {
        var values = new T[count];
        for (int i = 0; i < count; i++)
        {
            double exponent = -2 + 4.0 * i / Math.Max(count - 1, 1);
            values[i] = T.CreateChecked(Math.Pow(10, exponent));
        }

        return values;
    }

    static Matrix<T> ContinuousHInfinity<T>(Matrix<T> a, Matrix<T> b, Matrix<T> disturbance, Matrix<T> q, Matrix<T> r, T gamma, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = a.Rows;
        var inverseR = r.Inverse();
        var control = Matrix<T>.Multiply(Matrix<T>.Multiply(b, inverseR, context), b.Transpose(), context);
        var noise = Matrix<T>.Multiply(disturbance, disturbance.Transpose(), context) / (gamma * gamma);
        var coupling = noise - control;
        var hamiltonian = new Matrix<T>(2 * n, 2 * n);
        var at = a.Transpose();
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < n; column++)
            {
                hamiltonian[row, column] = a[row, column];
                hamiltonian[row, n + column] = coupling[row, column];
                hamiltonian[n + row, column] = -q[row, column];
                hamiltonian[n + row, n + column] = -at[row, column];
            }
        }, workPerItem: n);

        var ordered = MatrixAdvanced.ReorderSchur(MatrixAdvanced.Schur(hamiltonian, context), value => value < T.Zero, context);
        var x1 = new Matrix<T>(n, n);
        var x2 = new Matrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < n; column++)
            {
                x1[row, column] = ordered.U[row, column];
                x2[row, column] = ordered.U[n + row, column];
            }
        }, workPerItem: n);

        var solution = Matrix<T>.Multiply(x2, x1.Inverse(), context);
        return Matrix<T>.Multiply(Matrix<T>.Multiply(inverseR, b.Transpose(), context), solution, context);
    }

    static Matrix<T> DiscreteHInfinity<T>(Matrix<T> a, Matrix<T> b, Matrix<T> disturbance, Matrix<T> q, Matrix<T> r, T gamma, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var p = CloneMatrix(q, context);
        var at = a.Transpose();
        for (int iteration = 0; iteration < 400; iteration++)
        {
            var btP = Matrix<T>.Multiply(b.Transpose(), p, context);
            var dtP = Matrix<T>.Multiply(disturbance.Transpose(), p, context);
            var controlBlock = r + Matrix<T>.Multiply(btP, b, context);
            var cross = Matrix<T>.Multiply(btP, disturbance, context);
            var disturbanceBlock = Matrix<T>.Multiply(dtP, disturbance, context);
            for (int i = 0; i < disturbanceBlock.Rows; i++)
                disturbanceBlock[i, i] -= gamma * gamma;
            var gainControl = SolveRight(controlBlock, Matrix<T>.Multiply(btP, a, context), context);
            var next = q + Matrix<T>.Multiply(at, Matrix<T>.Multiply(p, a, context), context)
                - Matrix<T>.Multiply(Matrix<T>.Multiply(at, Matrix<T>.Multiply(p, b, context), context), gainControl, context);
            T change = T.Zero;
            for (int row = 0; row < p.Rows; row++)
                for (int column = 0; column < p.Columns; column++)
                    change = T.Max(change, T.Abs(next[row, column] - p[row, column]));
            p = next;
            _ = cross;
            _ = disturbanceBlock;
            if (change <= T.CreateChecked(1e-10))
                break;
        }

        var inner = r + Matrix<T>.Multiply(Matrix<T>.Multiply(b.Transpose(), p, context), b, context);
        return SolveRight(inner, Matrix<T>.Multiply(Matrix<T>.Multiply(b.Transpose(), p, context), a, context), context);
    }

    static Matrix<T> SymmetricSquareRoot<T>(Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var eigen = MatrixDecomposition.SymmetricEigendecomposition(matrix, context: context);
        int n = matrix.Rows;
        var root = new Matrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < n; column++)
            {
                T sum = T.Zero;
                for (int k = 0; k < n; k++)
                    sum += eigen.Eigenvectors[row, k] * T.Sqrt(T.Max(eigen.Eigenvalues[k], T.Zero)) * eigen.Eigenvectors[column, k];
                root[row, column] = sum;
            }
        }, workPerItem: (long)n * n);

        return root;
    }

    static Matrix<T> SolveRight<T>(Matrix<T> left, Matrix<T> right, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var result = new Matrix<T>(left.Columns, right.Columns);
        ComputingContextExecution.ForEach(context, 0, right.Columns, column =>
        {
            var vector = new T[right.Rows];
            for (int row = 0; row < right.Rows; row++)
                vector[row] = right[row, column];
            T[] solved;
            try
            {
                solved = left.Solve(vector);
            }
            catch (InvalidOperationException)
            {
                var ridge = CloneMatrix(left, context);
                for (int i = 0; i < ridge.Rows; i++)
                    ridge[i, i] += T.CreateChecked(1e-10);
                solved = ridge.Solve(vector);
            }

            for (int row = 0; row < solved.Length; row++)
                result[row, column] = solved[row];
        }, workPerItem: (long)left.Rows * left.Rows);
        return result;
    }

    static Matrix<T> Negate<T>(Matrix<T> matrix, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var result = new Matrix<T>(matrix.Rows, matrix.Columns);
        ComputingContextExecution.ForEach(context, 0, matrix.Rows, row =>
        {
            for (int column = 0; column < matrix.Columns; column++)
                result[row, column] = -matrix[row, column];
        }, workPerItem: matrix.Columns);
        return result;
    }

    static Matrix<T> CloneMatrix<T>(Matrix<T> source, ComputingContext? context = null) where T : struct, IFloatingPointIeee754<T>
    {
        var copy = new Matrix<T>(source.Rows, source.Columns);
        ComputingContextExecution.ForEach(context, 0, source.Rows, row =>
        {
            for (int column = 0; column < source.Columns; column++)
                copy[row, column] = source[row, column];
        }, workPerItem: source.Columns);
        return copy;
    }

    static Matrix<T> IdentityScale<T>(int size, T scale) where T : struct, IFloatingPointIeee754<T>
    {
        var matrix = Matrix<T>.Eye(size);
        for (int i = 0; i < size; i++)
            matrix[i, i] = scale;
        return matrix;
    }

    static StateSpaceSystem<T> Truncate<T>(StateSpaceSystem<T> system, int keep)
        where T : struct, IFloatingPointIeee754<T>
    {
        var a = new Matrix<T>(keep, keep);
        var b = new Matrix<T>(keep, system.B.Columns);
        var c = new Matrix<T>(system.C.Rows, keep);
        ComputingContextExecution.ForEach(null, 0, keep, row =>
        {
            for (int column = 0; column < keep; column++)
                a[row, column] = system.A[row, column];
            for (int column = 0; column < system.B.Columns; column++)
                b[row, column] = system.B[row, column];
        }, workPerItem: keep);
        ComputingContextExecution.ForEach(null, 0, system.C.Rows, row =>
        {
            for (int column = 0; column < keep; column++)
                c[row, column] = system.C[row, column];
        }, workPerItem: keep);
        return new StateSpaceSystem<T>(a, b, c, CloneMatrix(system.D));
    }

    static Matrix<T> LeftBasis<T>(Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var svd = MatrixDecomposition.SingularValueDecomposition(matrix, tolerance: null, context, cancellationToken: default);
        T largest = svd.SingularValues.Length == 0 ? T.Zero : svd.SingularValues.Max();
        T tolerance = T.CreateChecked(1e-8) * (largest + T.One);
        int rank = svd.SingularValues.Count(value => value > tolerance);
        rank = Math.Max(rank, 1);
        rank = Math.Min(rank, svd.U.Columns);
        var basis = new Matrix<T>(svd.U.Rows, rank);
        ComputingContextExecution.ForEach(context, 0, basis.Rows, row =>
        {
            for (int column = 0; column < rank; column++)
                basis[row, column] = svd.U[row, column];
        }, workPerItem: rank);
        return basis;
    }

    static Matrix<T> RightBasis<T>(Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var svd = MatrixDecomposition.SingularValueDecomposition(matrix, tolerance: null, context, cancellationToken: default);
        T largest = svd.SingularValues.Length == 0 ? T.Zero : svd.SingularValues.Max();
        T tolerance = T.CreateChecked(1e-8) * (largest + T.One);
        int rank = svd.SingularValues.Count(value => value > tolerance);
        rank = Math.Max(rank, 1);
        rank = Math.Min(rank, svd.VT.Rows);
        var basis = new Matrix<T>(svd.VT.Columns, rank);
        ComputingContextExecution.ForEach(context, 0, rank, column =>
        {
            for (int row = 0; row < basis.Rows; row++)
                basis[row, column] = svd.VT[column, row];
        }, workPerItem: basis.Rows);
        return basis;
    }

    static Matrix<T> Project<T>(Matrix<T> basis, Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
        => Matrix<T>.Multiply(Matrix<T>.Multiply(basis.Transpose(), matrix, context), basis, context);

    static T[] PolynomialFromRoots<T>(Complex<T>[] roots)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var coefficients = new List<Complex<T>> { Complex<T>.One };
        foreach (var root in roots)
        {
            var next = new Complex<T>[coefficients.Count + 1];
            for (int i = 0; i < next.Length; i++)
                next[i] = Complex<T>.Zero;
            for (int i = 0; i < coefficients.Count; i++)
            {
                next[i] += coefficients[i];
                next[i + 1] -= coefficients[i] * root;
            }

            coefficients = next.ToList();
        }

        return coefficients.Select(value => value.Real).ToArray();
    }

    static T EvaluatePolynomial<T>(T[] coefficients, T point)
        where T : struct, IFloatingPointIeee754<T>
    {
        T value = T.Zero;
        foreach (T coefficient in coefficients)
            value = value * point + coefficient;
        return value;
    }

    static T Nonzero<T>(T value) where T : struct, IFloatingPointIeee754<T>
        => T.Abs(value) <= T.CreateChecked(1e-14) ? T.CreateChecked(1e-14) : value;
}
