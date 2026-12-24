using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Identification;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base;

/// <summary>Bode magnitude and phase samples.</summary>
/// <typeparam name="T">Floating-point type of the response.</typeparam>
/// <param name="Frequency">Frequencies in radians per second, or radians per sample for a discrete model.</param>
/// <param name="MagnitudeDb">Magnitude in decibels.</param>
/// <param name="PhaseDegrees">Phase in degrees.</param>
public readonly record struct BodeData<T>(T[] Frequency, T[] MagnitudeDb, T[] PhaseDegrees)
    where T : struct, IFloatingPointIeee754<T>;

/// <summary>Nyquist samples of a frequency response.</summary>
/// <typeparam name="T">Floating-point type of the response.</typeparam>
/// <param name="Real">Real parts.</param>
/// <param name="Imag">Imaginary parts.</param>
public readonly record struct NyquistData<T>(T[] Real, T[] Imag)
    where T : struct, IFloatingPointIeee754<T>;

/// <summary>Gain and phase margins.</summary>
/// <typeparam name="T">Floating-point type of the margins.</typeparam>
/// <param name="GainMargin">Gain margin as a linear ratio.</param>
/// <param name="PhaseMarginDegrees">Phase margin in degrees.</param>
/// <param name="GainCrossover">Frequency where the magnitude is one.</param>
/// <param name="PhaseCrossover">Frequency where the phase is -180 degrees.</param>
public readonly record struct MarginData<T>(T GainMargin, T PhaseMarginDegrees, T GainCrossover, T PhaseCrossover)
    where T : struct, IFloatingPointIeee754<T>;

/// <summary>Step-response metrics.</summary>
/// <typeparam name="T">Floating-point type of the metrics.</typeparam>
/// <param name="RiseTime">Time from 10 percent to 90 percent of the final value.</param>
/// <param name="SettlingTime">Last time the response leaves the 2 percent band around the final value.</param>
/// <param name="Overshoot">Peak overshoot relative to the final value.</param>
/// <param name="Peak">Largest absolute response.</param>
/// <param name="PeakTime">Time of the largest absolute response.</param>
public readonly record struct StepMetrics<T>(T RiseTime, T SettlingTime, T Overshoot, T Peak, T PeakTime)
    where T : struct, IFloatingPointIeee754<T>;

/// <summary>Frequency-domain and time-domain analysis of transfer functions and state-space models.</summary>
public static partial class ControlAnalysis
{
    /// <summary>Evaluates the continuous Bode response of a transfer function.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="system">Transfer function with coefficients ordered from the highest power.</param>
    /// <param name="frequencies">Frequencies in radians per second.</param>
    /// <param name="context">Execution policy for independent frequency points. Null uses the ambient context.</param>
    /// <returns>Magnitude in decibels and phase in degrees.</returns>
    public static BodeData<T> Bode<T>(TransferFunction<T> system, T[] frequencies, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(frequencies);
        var magnitude = new T[frequencies.Length];
        var phase = new T[frequencies.Length];
        ComputingContextExecution.ForEach(context, 0, frequencies.Length, i =>
        {
            var response = EvaluateContinuous(system.Numerator, system.Denominator, frequencies[i]);
            T abs = Complex<T>.Abs(response);
            magnitude[i] = T.CreateChecked(20) * T.Log10(T.Max(abs, T.CreateChecked(1e-30)));
            phase[i] = T.Atan2(response.Imaginary, response.Real) * T.CreateChecked(180) / T.Pi;
        }, workPerItem: system.Numerator.Length + system.Denominator.Length);

        return new BodeData<T>((T[])frequencies.Clone(), magnitude, phase);
    }

    /// <summary>Evaluates the continuous Nyquist response of a transfer function.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="system">Transfer function.</param>
    /// <param name="frequencies">Frequencies in radians per second.</param>
    /// <param name="context">Execution policy for independent frequency points. Null uses the ambient context.</param>
    /// <returns>Real and imaginary parts of the frequency response.</returns>
    public static NyquistData<T> Nyquist<T>(TransferFunction<T> system, T[] frequencies, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var real = new T[frequencies.Length];
        var imag = new T[frequencies.Length];
        ComputingContextExecution.ForEach(context, 0, frequencies.Length, i =>
        {
            var response = EvaluateContinuous(system.Numerator, system.Denominator, frequencies[i]);
            real[i] = response.Real;
            imag[i] = response.Imaginary;
        }, workPerItem: system.Numerator.Length + system.Denominator.Length);

        return new NyquistData<T>(real, imag);
    }

    /// <summary>Estimates gain and phase margins from a Bode response.</summary>
    /// <typeparam name="T">Floating-point type of the response.</typeparam>
    /// <param name="bode">Bode samples ordered by increasing frequency.</param>
    /// <param name="context">Execution policy for independent frequency intervals. Null uses the ambient context. Phase unwrapping stays sequential.</param>
    /// <returns>Gain margin, phase margin, and the corresponding crossover frequencies.</returns>
    public static MarginData<T> Margins<T>(BodeData<T> bode, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T gainMargin = T.PositiveInfinity;
        T phaseMargin = T.NaN;
        T gainCrossover = T.NaN;
        T phaseCrossover = T.NaN;
        int count = bode.Frequency.Length;
        if (count == 0)
            return new MarginData<T>(gainMargin, phaseMargin, gainCrossover, phaseCrossover);

        var phase = new T[count];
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

        var gainCandidates = new T[count];
        var gainFrequencies = new T[count];
        var phaseCandidates = new T[count];
        var phaseFrequencies = new T[count];
        var hasGain = new bool[count];
        var hasPhase = new bool[count];
        ComputingContextExecution.ForEach(context, 1, count, i =>
        {
            T previousPhase = phase[i - 1];
            T currentPhase = phase[i];
            T low = T.Min(previousPhase, currentPhase);
            T high = T.Max(previousPhase, currentPhase);
            int first = (int)double.Floor(double.CreateChecked((low + halfTurn) / fullTurn)) - 1;
            int last = (int)double.Ceiling(double.CreateChecked((high + halfTurn) / fullTurn)) + 1;
            T bestGain = T.PositiveInfinity;
            T bestGainFrequency = T.NaN;
            bool foundGain = false;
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
                T candidate = T.One / magnitude;
                if (candidate < bestGain)
                {
                    bestGain = candidate;
                    bestGainFrequency = bode.Frequency[i - 1] + fraction * (bode.Frequency[i] - bode.Frequency[i - 1]);
                    foundGain = true;
                }
            }

            if (foundGain)
            {
                gainCandidates[i] = bestGain;
                gainFrequencies[i] = bestGainFrequency;
                hasGain[i] = true;
            }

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
                phaseCandidates[i] = candidate;
                phaseFrequencies[i] = bode.Frequency[i - 1] + fraction * (bode.Frequency[i] - bode.Frequency[i - 1]);
                hasPhase[i] = true;
            }
        }, workPerItem: 8);

        T bestGainMargin = T.PositiveInfinity;
        T bestPhaseMargin = T.PositiveInfinity;
        for (int i = 1; i < count; i++)
        {
            if (hasGain[i] && gainCandidates[i] < bestGainMargin)
            {
                bestGainMargin = gainCandidates[i];
                gainMargin = gainCandidates[i];
                phaseCrossover = gainFrequencies[i];
            }

            if (hasPhase[i] && phaseCandidates[i] < bestPhaseMargin)
            {
                bestPhaseMargin = phaseCandidates[i];
                phaseMargin = phaseCandidates[i];
                gainCrossover = phaseFrequencies[i];
            }
        }

        return new MarginData<T>(gainMargin, phaseMargin, gainCrossover, phaseCrossover);
    }

    /// <summary>Computes closed-loop poles for a set of feedback gains.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="system">Open-loop transfer function.</param>
    /// <param name="gains">Feedback gains.</param>
    /// <param name="context">Execution policy for independent gains. Null uses the ambient context.</param>
    /// <returns>Closed-loop poles for each gain.</returns>
    public static Complex<T>[][] RootLocus<T>(TransferFunction<T> system, T[] gains, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var locus = new Complex<T>[gains.Length][];
        ComputingContextExecution.ForEach(context, 0, gains.Length, g =>
        {
            var polynomial = AddScaled(system.Denominator, system.Numerator, gains[g]);
            locus[g] = Roots(polynomial);
        }, workPerItem: system.Denominator.Length * system.Denominator.Length);

        return locus;
    }

    /// <summary>Simulates the unit-step response of a discrete transfer function.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="system">Transfer function.</param>
    /// <param name="samples">Number of samples.</param>
    /// <returns>Step response.</returns>
    public static T[] StepResponse<T>(TransferFunction<T> system, int samples)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var response = new T[samples];
        var input = new T[samples];
        Array.Fill(input, T.One);
        var y = new T[samples];
        T[] b = system.Numerator;
        T[] a = system.Denominator;
        for (int n = 0; n < samples; n++)
        {
            T value = T.Zero;
            for (int k = 0; k < b.Length; k++)
            {
                if (n >= k)
                    value += b[k] * input[n - k];
            }

            for (int k = 1; k < a.Length; k++)
            {
                if (n >= k)
                    value -= a[k] * y[n - k];
            }

            y[n] = value / a[0];
            response[n] = y[n];
        }

        return response;
    }

    /// <summary>Simulates the unit-step response of a continuous transfer function.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="system">Continuous transfer function.</param>
    /// <param name="samples">Number of samples. The value must be positive.</param>
    /// <param name="sampleTime">Time between samples. The value must be positive.</param>
    /// <param name="context">Execution policy for the realization copy and a constant response fill. Null uses the ambient context. The integration recurrence stays sequential.</param>
    /// <returns>Step response sampled at multiples of <paramref name="sampleTime"/>, starting at time zero.</returns>
    public static T[] StepResponseContinuous<T>(TransferFunction<T> system, int samples, T sampleTime, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentNullException.ThrowIfNull(system);
        if (samples <= 0)
            throw new ArgumentOutOfRangeException(nameof(samples));
        if (sampleTime <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(sampleTime));
        if (system.Denominator.Length <= 1)
        {
            T gain = system.Denominator[0] == T.Zero ? T.PositiveInfinity : system.Numerator[^1] / system.Denominator[0];
            var constant = new T[samples];
            ComputingContextExecution.ForEach(context, 0, samples, i => constant[i] = gain, workPerItem: 1);
            return constant;
        }

        var realization = TfToSs(system, context);
        return StepStateSpace(realization, samples, sampleTime, context);
    }

    /// <summary>Computes rise time, settling time, overshoot, peak, and peak time of a step response.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="response">Step response.</param>
    /// <param name="sampleTime">Time between samples.</param>
    /// <param name="context">Execution policy for independent sample predicates. Null uses the ambient context. The first crossing and the last unsettled sample are selected in sample order.</param>
    /// <returns>Step metrics.</returns>
    public static StepMetrics<T> StepInfo<T>(T[] response, T sampleTime, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (response.Length == 0)
            throw new ArgumentException("The step response is empty.", nameof(response));
        T finalValue = response[^1];
        var magnitudes = new T[response.Length];
        ComputingContextExecution.ForEach(context, 0, response.Length, i => magnitudes[i] = T.Abs(response[i]), workPerItem: 1);
        T peak = response[0];
        int peakIndex = 0;
        for (int i = 1; i < response.Length; i++)
        {
            if (magnitudes[i] > magnitudes[peakIndex])
            {
                peak = response[i];
                peakIndex = i;
            }
        }

        T ten = finalValue * T.CreateChecked(0.1);
        T ninety = finalValue * T.CreateChecked(0.9);
        var reachedTen = new bool[response.Length];
        var reachedNinety = new bool[response.Length];
        var outsideBand = new bool[response.Length];
        T band = T.Abs(finalValue) * T.CreateChecked(0.02);
        ComputingContextExecution.ForEach(context, 0, response.Length, i =>
        {
            reachedTen[i] = (finalValue >= T.Zero && response[i] >= ten) || (finalValue < T.Zero && response[i] <= ten);
            reachedNinety[i] = (finalValue >= T.Zero && response[i] >= ninety) || (finalValue < T.Zero && response[i] <= ninety);
            outsideBand[i] = T.Abs(response[i] - finalValue) > band;
        }, workPerItem: 1);

        int riseStart = 0, riseEnd = response.Length - 1;
        for (int i = 0; i < response.Length; i++)
        {
            if (reachedTen[i])
            {
                riseStart = i;
                break;
            }
        }

        for (int i = riseStart; i < response.Length; i++)
        {
            if (reachedNinety[i])
            {
                riseEnd = i;
                break;
            }
        }

        int settle = 0;
        for (int i = 0; i < response.Length; i++)
        {
            if (outsideBand[i])
                settle = i;
        }

        T overshoot = T.Zero;
        if (finalValue > T.Zero)
        {
            T directed = response[0];
            for (int i = 1; i < response.Length; i++)
                directed = T.Max(directed, response[i]);
            if (directed > finalValue)
                overshoot = (directed - finalValue) / finalValue;
        }
        else if (finalValue < T.Zero)
        {
            T directed = response[0];
            for (int i = 1; i < response.Length; i++)
                directed = T.Min(directed, response[i]);
            if (directed < finalValue)
                overshoot = (directed - finalValue) / finalValue;
        }
        return new StepMetrics<T>(
            T.CreateChecked(riseEnd - riseStart) * sampleTime,
            T.CreateChecked(settle) * sampleTime,
            overshoot,
            peak,
            T.CreateChecked(peakIndex) * sampleTime);
    }

    /// <summary>Computes the damping ratio of a pole.</summary>
    /// <typeparam name="T">Floating-point type of the pole.</typeparam>
    /// <param name="pole">Pole location.</param>
    /// <returns>Damping ratio, equal to the negative real part divided by the magnitude.</returns>
    public static T Damping<T>(Complex<T> pole)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T magnitude = Complex<T>.Abs(pole);
        return magnitude == T.Zero ? T.One : -pole.Real / magnitude;
    }

    /// <summary>Computes the continuous-time DC gain, the response at frequency zero.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="system">Transfer function with coefficients ordered from the highest power.</param>
    /// <returns>DC gain.</returns>
    public static T DcGain<T>(TransferFunction<T> system)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T numerator = system.Numerator[^1];
        T denominator = system.Denominator[^1];
        return denominator == T.Zero ? T.PositiveInfinity : numerator / denominator;
    }

    /// <summary>Computes the discrete-time DC gain, the response at z = 1.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="system">Transfer function.</param>
    /// <returns>DC gain.</returns>
    public static T DcGainDiscrete<T>(TransferFunction<T> system)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T numerator = T.Zero, denominator = T.Zero;
        foreach (T value in system.Numerator)
            numerator += value;
        foreach (T value in system.Denominator)
            denominator += value;
        return denominator == T.Zero ? T.PositiveInfinity : numerator / denominator;
    }

    /// <summary>Applies one step of a parallel PID controller.</summary>
    /// <typeparam name="T">Floating-point type of the signals.</typeparam>
    /// <param name="error">Current error.</param>
    /// <param name="previousError">Previous error.</param>
    /// <param name="integral">Integral state, updated in place through the returned state.</param>
    /// <param name="proportional">Proportional gain.</param>
    /// <param name="integralGain">Integral gain.</param>
    /// <param name="derivativeGain">Derivative gain.</param>
    /// <param name="sampleTime">Sample interval.</param>
    /// <returns>Control output and the updated integral state.</returns>
    public static (T Output, T Integral) Pid<T>(
        T error,
        T previousError,
        T integral,
        T proportional,
        T integralGain,
        T derivativeGain,
        T sampleTime)
        where T : struct, IFloatingPointIeee754<T>
    {
        T nextIntegral = integral + error * sampleTime;
        T derivative = sampleTime == T.Zero ? T.Zero : (error - previousError) / sampleTime;
        T output = proportional * error + integralGain * nextIntegral + derivativeGain * derivative;
        return (output, nextIntegral);
    }

    /// <summary>Solves the continuous algebraic Riccati equation.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="q">State weight.</param>
    /// <param name="r">Input weight.</param>
    /// <param name="context">Execution policy for the matrix products. Null uses the ambient context. Schur reduction stays sequential.</param>
    /// <returns>Stabilizing solution.</returns>
    public static Matrix<T> ContinuousRiccati<T>(Matrix<T> a, Matrix<T> b, Matrix<T> q, Matrix<T> r, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = a.Rows;
        var inverseR = r.Inverse();
        var brb = Matrix<T>.Multiply(Matrix<T>.Multiply(b, inverseR, context), b.Transpose(), context);
        var hamiltonian = new Matrix<T>(2 * n, 2 * n);
        var at = a.Transpose();
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < n; column++)
            {
                hamiltonian[row, column] = a[row, column];
                hamiltonian[row, n + column] = -brb[row, column];
                hamiltonian[n + row, column] = -q[row, column];
                hamiltonian[n + row, n + column] = -at[row, column];
            }
        }, workPerItem: n);

        var ordered = MatrixAdvanced.ReorderSchur(MatrixAdvanced.Schur(hamiltonian, context), value => value < T.Zero, context);
        var x1 = new Matrix<T>(n, n);
        var x2 = new Matrix<T>(n, n);
        for (int row = 0; row < n; row++)
        {
            for (int column = 0; column < n; column++)
            {
                x1[row, column] = ordered.U[row, column];
                x2[row, column] = ordered.U[n + row, column];
            }
        }

        var solution = Matrix<T>.Multiply(x2, x1.Inverse(), context);
        for (int row = 0; row < n; row++)
        {
            for (int column = row + 1; column < n; column++)
            {
                T average = (solution[row, column] + solution[column, row]) / T.CreateChecked(2);
                solution[row, column] = average;
                solution[column, row] = average;
            }
        }

        return solution;
    }

    /// <summary>Solves the discrete algebraic Riccati equation.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="q">State weight.</param>
    /// <param name="r">Input weight.</param>
    /// <param name="context">Execution policy for the matrix products. Null uses the ambient context. The iteration stays sequential.</param>
    /// <returns>Stabilizing solution.</returns>
    public static Matrix<T> DiscreteRiccati<T>(Matrix<T> a, Matrix<T> b, Matrix<T> q, Matrix<T> r, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var p = Clone(q);
        var bt = b.Transpose();
        var at = a.Transpose();
        T tolerance = T.CreateChecked(1e-10);
        for (int iteration = 0; iteration < 2000; iteration++)
        {
            var inner = (r + Matrix<T>.Multiply(Matrix<T>.Multiply(bt, p, context), b, context)).Inverse();
            var atp = Matrix<T>.Multiply(at, p, context);
            var mapped = q + Matrix<T>.Multiply(atp, a, context)
                - Matrix<T>.Multiply(Matrix<T>.Multiply(Matrix<T>.Multiply(atp, b, context), inner, context), Matrix<T>.Multiply(bt, Matrix<T>.Multiply(p, a, context), context), context);
            T residual = T.Zero;
            T change = T.Zero;
            for (int row = 0; row < p.Rows; row++)
            {
                for (int column = 0; column < p.Columns; column++)
                {
                    residual = T.Max(residual, T.Abs(mapped[row, column] - p[row, column]));
                    change = T.Max(change, T.Abs(mapped[row, column] - p[row, column]));
                }
            }

            p = mapped;
            if (residual <= tolerance && change <= tolerance)
                return p;
        }

        throw new InvalidOperationException("The discrete Riccati iteration did not converge.");
    }

    /// <summary>Computes the discrete linear-quadratic regulator gain.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="q">State weight.</param>
    /// <param name="r">Input weight.</param>
    /// <param name="context">Execution policy for the Riccati products. Null uses the ambient context.</param>
    /// <returns>State-feedback gain.</returns>
    public static Matrix<T> Lqr<T>(Matrix<T> a, Matrix<T> b, Matrix<T> q, Matrix<T> r, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var p = DiscreteRiccati(a, b, q, r, context);
        var bt = b.Transpose();
        var inner = (r + Matrix<T>.Multiply(Matrix<T>.Multiply(bt, p, context), b, context)).Inverse();
        return Matrix<T>.Multiply(Matrix<T>.Multiply(Matrix<T>.Multiply(inner, bt, context), p, context), a, context);
    }

    /// <summary>Computes the continuous linear-quadratic regulator gain.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="q">State weight.</param>
    /// <param name="r">Input weight.</param>
    /// <param name="context">Execution policy for the Riccati products. Null uses the ambient context.</param>
    /// <returns>State-feedback gain.</returns>
    public static Matrix<T> LqrContinuous<T>(Matrix<T> a, Matrix<T> b, Matrix<T> q, Matrix<T> r, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var p = ContinuousRiccati(a, b, q, r, context);
        return Matrix<T>.Multiply(Matrix<T>.Multiply(r.Inverse(), b.Transpose(), context), p, context);
    }

    /// <summary>Places closed-loop poles of a multi-input system.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix, with one column per input.</param>
    /// <param name="poles">Desired closed-loop poles.</param>
    /// <param name="context">Execution policy for controllability products and rank. Null uses the ambient context.</param>
    /// <returns>State-feedback gain.</returns>
    public static Matrix<T> PlacePolesMulti<T>(Matrix<T> a, Matrix<T> b, T[] poles, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (b.Columns == 1)
        {
            var input = new T[b.Rows];
            for (int i = 0; i < b.Rows; i++)
                input[i] = b[i, 0];
            var gain = MatrixAdvanced.PlacePoles(a, input, poles, context);
            var row = new Matrix<T>(1, gain.Length);
            for (int i = 0; i < gain.Length; i++)
                row[0, i] = gain[i];
            return row;
        }

        if (Rank(ControllabilityMatrix(a, b, context), context) < a.Rows)
            throw new InvalidOperationException("The system is not controllable.");

        var direction = FindControllableDirection(a, b, context);
        var combined = new T[b.Rows];
        for (int i = 0; i < b.Rows; i++)
        {
            T sum = T.Zero;
            for (int j = 0; j < b.Columns; j++)
                sum += b[i, j] * direction[j];
            combined[i] = sum;
        }

        var single = MatrixAdvanced.PlacePoles(a, combined, poles, context);
        var result = new Matrix<T>(b.Columns, a.Rows);
        for (int j = 0; j < b.Columns; j++)
            for (int i = 0; i < a.Rows; i++)
                result[j, i] = direction[j] * single[i];
        return result;
    }

    /// <summary>Connects two state-space systems in series.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="first">Upstream system.</param>
    /// <param name="second">Downstream system.</param>
    /// <param name="context">Execution policy for the matrix products and independent copies. Null uses the ambient context.</param>
    /// <returns>Series connection.</returns>
    public static StateSpaceSystem<T> Series<T>(StateSpaceSystem<T> first, StateSpaceSystem<T> second, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n1 = first.A.Rows, n2 = second.A.Rows;
        var a = new Matrix<T>(n1 + n2, n1 + n2);
        Copy(first.A, a, 0, 0, context);
        var secondFirst = Matrix<T>.Multiply(second.B, first.C, context);
        Copy(secondFirst, a, n2 == 0 ? 0 : n1, 0, context);
        Copy(second.A, a, n1, n1, context);
        var b = new Matrix<T>(n1 + n2, first.B.Columns);
        Copy(first.B, b, 0, 0, context);
        Copy(Matrix<T>.Multiply(second.B, first.D, context), b, n1, 0, context);
        var c = new Matrix<T>(second.C.Rows, n1 + n2);
        Copy(Matrix<T>.Multiply(second.D, first.C, context), c, 0, 0, context);
        Copy(second.C, c, 0, n1, context);
        var d = Matrix<T>.Multiply(second.D, first.D, context);
        return new StateSpaceSystem<T>(a, b, c, d);
    }

    /// <summary>Connects two state-space systems in parallel.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="left">First system.</param>
    /// <param name="right">Second system.</param>
    /// <param name="context">Execution policy for independent copies and feedthrough addition. Null uses the ambient context.</param>
    /// <returns>Parallel connection.</returns>
    public static StateSpaceSystem<T> Parallel<T>(StateSpaceSystem<T> left, StateSpaceSystem<T> right, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n1 = left.A.Rows, n2 = right.A.Rows;
        var a = new Matrix<T>(n1 + n2, n1 + n2);
        Copy(left.A, a, 0, 0, context);
        Copy(right.A, a, n1, n1, context);
        var b = new Matrix<T>(n1 + n2, left.B.Columns);
        Copy(left.B, b, 0, 0, context);
        Copy(right.B, b, n1, 0, context);
        var c = new Matrix<T>(left.C.Rows, n1 + n2);
        Copy(left.C, c, 0, 0, context);
        Copy(right.C, c, 0, n1, context);
        var d = new Matrix<T>(left.D.Rows, left.D.Columns);
        ComputingContextExecution.ForEach(context, 0, left.D.Rows, row =>
        {
            for (int column = 0; column < left.D.Columns; column++)
                d[row, column] = left.D[row, column] + right.D[row, column];
        }, workPerItem: left.D.Columns);
        return new StateSpaceSystem<T>(a, b, c, d);
    }

    /// <summary>Closes a negative feedback loop around a state-space system.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="plant">Forward system.</param>
    /// <param name="feedback">Feedback system.</param>
    /// <param name="context">Execution policy for the matrix products. Null uses the ambient context.</param>
    /// <returns>Closed-loop system.</returns>
    public static StateSpaceSystem<T> Feedback<T>(StateSpaceSystem<T> plant, StateSpaceSystem<T> feedback, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (plant.D.Rows != feedback.D.Columns || plant.D.Columns != feedback.D.Rows)
            throw new ArgumentException("Feedback dimensions do not match the plant.");
        int outputs = plant.D.Rows;
        var coupling = Matrix<T>.Eye(outputs) + Matrix<T>.Multiply(plant.D, feedback.D, context);
        var inverse = coupling.Inverse();
        int plantStates = plant.A.Rows;
        int feedbackStates = feedback.A.Rows;
        var plantFromOutput = Matrix<T>.Multiply(Matrix<T>.Multiply(feedback.D, inverse, context), plant.C, context);
        var feedbackFromState = feedback.C - Matrix<T>.Multiply(Matrix<T>.Multiply(Matrix<T>.Multiply(feedback.D, inverse, context), plant.D, context), feedback.C, context);
        var closedA = new Matrix<T>(plantStates + feedbackStates, plantStates + feedbackStates);
        var plantA = plant.A - Matrix<T>.Multiply(plant.B, plantFromOutput, context);
        var plantFeedback = Matrix<T>.Multiply(plant.B, feedbackFromState, context) * T.CreateChecked(-1);
        var feedbackPlant = Matrix<T>.Multiply(Matrix<T>.Multiply(feedback.B, inverse, context), plant.C, context);
        var feedbackA = feedback.A - Matrix<T>.Multiply(Matrix<T>.Multiply(Matrix<T>.Multiply(feedback.B, inverse, context), plant.D, context), feedback.C, context);
        Copy(plantA, closedA, 0, 0, context);
        Copy(plantFeedback, closedA, 0, plantStates, context);
        Copy(feedbackPlant, closedA, plantStates, 0, context);
        Copy(feedbackA, closedA, plantStates, plantStates, context);
        var closedB = new Matrix<T>(plantStates + feedbackStates, plant.B.Columns);
        Copy(Matrix<T>.Multiply(plant.B, Matrix<T>.Eye(plant.D.Columns) - Matrix<T>.Multiply(Matrix<T>.Multiply(feedback.D, inverse, context), plant.D, context), context), closedB, 0, 0, context);
        Copy(Matrix<T>.Multiply(Matrix<T>.Multiply(feedback.B, inverse, context), plant.D, context), closedB, plantStates, 0, context);
        var closedC = new Matrix<T>(plant.C.Rows, plantStates + feedbackStates);
        Copy(plant.C - Matrix<T>.Multiply(plant.D, plantFromOutput, context), closedC, 0, 0, context);
        Copy(Matrix<T>.Multiply(plant.D, feedbackFromState, context) * T.CreateChecked(-1), closedC, 0, plantStates, context);
        var closedD = Matrix<T>.Multiply(plant.D, Matrix<T>.Eye(plant.D.Columns) - Matrix<T>.Multiply(Matrix<T>.Multiply(feedback.D, inverse, context), plant.D, context), context);
        return new StateSpaceSystem<T>(closedA, closedB, closedC, closedD);
    }

    /// <summary>Converts a transfer function to controllable canonical state space.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="system">Transfer function.</param>
    /// <param name="context">Execution policy for independent state coefficients. Null uses the ambient context.</param>
    /// <returns>State-space realization.</returns>
    public static StateSpaceSystem<T> TfToSs<T>(TransferFunction<T> system, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var canonical = system.StateSpace;
        int n = canonical.A.Rows;
        var b = new Matrix<T>(n, 1);
        var c = new Matrix<T>(1, n);
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            b[i, 0] = i < canonical.B.Length ? canonical.B[i] : T.Zero;
            c[0, i] = i < canonical.C.Length ? canonical.C[i] : T.Zero;
        }, workPerItem: 1);

        var d = new Matrix<T>(1, 1);
        d[0, 0] = canonical.D.Length == 0 ? T.Zero : canonical.D[0];
        return new StateSpaceSystem<T>(canonical.A, b, c, d);
    }

    /// <summary>Converts a single-input single-output state-space system to a transfer function.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">State-space system.</param>
    /// <param name="context">Execution policy for independent coefficient copies. Null uses the ambient context.</param>
    /// <returns>Transfer function.</returns>
    public static TransferFunction<T> SsToTf<T>(StateSpaceSystem<T> system, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var b = new T[system.B.Rows];
        var c = new T[system.C.Columns];
        ComputingContextExecution.ForEach(context, 0, b.Length, i => b[i] = system.B[i, 0], workPerItem: 1);
        ComputingContextExecution.ForEach(context, 0, c.Length, i => c[i] = system.C[0, i], workPerItem: 1);
        var canonical = new StateSpace<T>
        {
            A = system.A,
            B = b,
            C = c,
            D = [system.D[0, 0]]
        };
        return new TransferFunction<T>(canonical);
    }

    /// <summary>Converts a multi-input multi-output state-space system to a transfer-function matrix.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">State-space system.</param>
    /// <param name="context">Execution policy for independent input-output channels and matrix products. Null uses the ambient context. The characteristic recurrence stays sequential.</param>
    /// <returns>Transfer functions indexed by output and input.</returns>
    public static TransferFunction<T>[,] SsToTfMatrix<T>(StateSpaceSystem<T> system, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentNullException.ThrowIfNull(system);
        int n = system.A.Rows;
        int outputs = system.C.Rows;
        int inputs = system.B.Columns;
        var result = new TransferFunction<T>[outputs, inputs];
        if (n == 0)
        {
            for (int output = 0; output < outputs; output++)
                for (int input = 0; input < inputs; input++)
                    result[output, input] = new TransferFunction<T>([system.D[output, input]]);
            return result;
        }

        var powers = new Matrix<T>[n + 1];
        var coefficients = new T[n + 1];
        coefficients[0] = T.One;
        powers[0] = new Matrix<T>(n, n);
        var current = Matrix<T>.Eye(n);
        for (int k = 1; k <= n; k++)
        {
            powers[k] = current;
            current = Matrix<T>.Multiply(system.A, current, context);
            T trace = T.Zero;
            for (int i = 0; i < n; i++)
                trace += current[i, i];
            coefficients[k] = -trace / T.CreateChecked(k);
            for (int i = 0; i < n; i++)
                current[i, i] += coefficients[k];
        }

        ComputingContextExecution.ForEach(context, 0, outputs * inputs, index =>
        {
            int output = index / inputs;
            int input = index % inputs;
            var numerator = new T[n + 1];
            numerator[0] = system.D[output, input];
            for (int k = 1; k <= n; k++)
            {
                T markov = T.Zero;
                for (int row = 0; row < n; row++)
                {
                    T rowSum = T.Zero;
                    for (int column = 0; column < n; column++)
                        rowSum += powers[k][row, column] * system.B[column, input];
                    markov += system.C[output, row] * rowSum;
                }

                numerator[k] = markov + system.D[output, input] * coefficients[k];
            }

            result[output, input] = new TransferFunction<T>(numerator, (T[])coefficients.Clone());
        }, workPerItem: (long)n * n);

        return result;
    }

    /// <summary>Builds the controllability matrix [B, A B, ..., A^(n-1) B].</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="context">Execution policy for the matrix products. Null uses the ambient context. The power recurrence stays sequential.</param>
    /// <returns>Controllability matrix.</returns>
    public static Matrix<T> ControllabilityMatrix<T>(Matrix<T> a, Matrix<T> b, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = a.Rows;
        int inputs = b.Columns;
        var result = new Matrix<T>(n, n * inputs);
        var block = Clone(b);
        for (int power = 0; power < n; power++)
        {
            for (int row = 0; row < n; row++)
                for (int column = 0; column < inputs; column++)
                    result[row, power * inputs + column] = block[row, column];
            block = Matrix<T>.Multiply(a, block, context);
        }

        return result;
    }

    /// <summary>Builds the observability matrix stacked from C through C A^(n-1).</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="c">Output matrix.</param>
    /// <param name="context">Execution policy for the matrix products. Null uses the ambient context. The power recurrence stays sequential.</param>
    /// <returns>Observability matrix.</returns>
    public static Matrix<T> ObservabilityMatrix<T>(Matrix<T> a, Matrix<T> c, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = a.Rows;
        int outputs = c.Rows;
        var result = new Matrix<T>(n * outputs, n);
        var block = Clone(c);
        for (int power = 0; power < n; power++)
        {
            for (int row = 0; row < outputs; row++)
                for (int column = 0; column < n; column++)
                    result[power * outputs + row, column] = block[row, column];
            block = Matrix<T>.Multiply(block, a, context);
        }

        return result;
    }

    /// <summary>Computes an observer gain that places the poles of A - L C.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="a">State matrix.</param>
    /// <param name="c">Output matrix.</param>
    /// <param name="poles">Desired observer poles.</param>
    /// <param name="context">Execution policy for the dual placement. Null uses the ambient context.</param>
    /// <returns>Observer gain with one row per state and one column per output.</returns>
    public static Matrix<T> ObserverGain<T>(Matrix<T> a, Matrix<T> c, T[] poles, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var dual = PlacePolesMulti(a.Transpose(), c.Transpose(), poles, context);
        return dual.Transpose();
    }

    /// <summary>Converts a continuous state-space system to discrete time with a zero-order hold.</summary>
    /// <typeparam name="T">Floating-point type of the matrices.</typeparam>
    /// <param name="system">Continuous system.</param>
    /// <param name="sampleTime">Sample interval. The value must be positive.</param>
    /// <param name="context">Execution policy for the matrix products. Null uses the ambient context. The series recurrence stays sequential.</param>
    /// <returns>Discrete system.</returns>
    public static StateSpaceSystem<T> ContinuousToDiscrete<T>(StateSpaceSystem<T> system, T sampleTime, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(system);
        if (sampleTime <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(sampleTime));
        int n = system.A.Rows;
        int inputs = system.B.Columns;
        var augmented = new Matrix<T>(n + inputs, n + inputs);
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < n; column++)
                augmented[row, column] = system.A[row, column] * sampleTime;
            for (int column = 0; column < inputs; column++)
                augmented[row, n + column] = system.B[row, column] * sampleTime;
        }, workPerItem: n + inputs);

        var exponential = MatrixExponential(augmented, context);
        var ad = new Matrix<T>(n, n);
        var bd = new Matrix<T>(n, inputs);
        for (int row = 0; row < n; row++)
        {
            for (int column = 0; column < n; column++)
                ad[row, column] = exponential[row, column];
            for (int column = 0; column < inputs; column++)
                bd[row, column] = exponential[row, n + column];
        }

        return new StateSpaceSystem<T>(ad, bd, Clone(system.C), Clone(system.D));
    }

    /// <summary>Converts zeros, poles, and gain to a transfer function. Empty zeros become the polynomial [1].</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="zeros">Zeros.</param>
    /// <param name="poles">Poles.</param>
    /// <param name="gain">Gain.</param>
    /// <returns>Transfer function.</returns>
    public static TransferFunction<T> ZpkToTf<T>(Complex<T>[]? zeros, Complex<T>[]? poles, T gain)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => new(zeros, poles, gain);

    /// <summary>Converts a transfer function to zeros, poles, and gain.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="system">Transfer function.</param>
    /// <returns>Zeros, poles, and gain.</returns>
    public static (Complex<T>[] Zeros, Complex<T>[] Poles, T Gain) TfToZpk<T>(TransferFunction<T> system)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => (system.Zeros ?? [], system.Poles ?? [], system.Gain);

    static Complex<T> EvaluateContinuous<T>(T[] numerator, T[] denominator, T frequency)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var s = new Complex<T>(T.Zero, frequency);
        return Evaluate(numerator, s) / Evaluate(denominator, s);
    }

    static Complex<T> Evaluate<T>(T[] coefficients, Complex<T> point)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var value = Complex<T>.Zero;
        foreach (T coefficient in coefficients)
            value = value * point + new Complex<T>(coefficient, T.Zero);
        return value;
    }

    static T[] AddScaled<T>(T[] denominator, T[] numerator, T gain)
        where T : struct, IFloatingPointIeee754<T>
    {
        int length = Math.Max(denominator.Length, numerator.Length);
        var result = new T[length];
        for (int i = 0; i < length; i++)
        {
            int di = i - (length - denominator.Length);
            int ni = i - (length - numerator.Length);
            T left = di >= 0 ? denominator[di] : T.Zero;
            T right = ni >= 0 ? numerator[ni] * gain : T.Zero;
            result[i] = left + right;
        }

        return result;
    }

    static Complex<T>[] Roots<T>(T[] polynomial)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int start = 0;
        while (start < polynomial.Length - 1 && polynomial[start] == T.Zero)
            start++;
        var trimmed = polynomial[start..];
        if (trimmed.Length <= 1)
            return [];
        if (trimmed.Length == 2)
            return [new Complex<T>(-trimmed[1] / trimmed[0], T.Zero)];
        return VMath.PolynomialRoots(trimmed) ?? [];
    }

    static T[] StepStateSpace<T>(StateSpaceSystem<T> system, int samples, T sampleTime, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = system.A.Rows;
        var state = new T[n];
        var response = new T[samples];
        T half = sampleTime / T.CreateChecked(2);
        for (int sample = 0; sample < samples; sample++)
        {
            T output = T.Zero;
            for (int row = 0; row < n; row++)
                output += system.C[0, row] * state[row];
            response[sample] = output + system.D[0, 0];
            var k1 = Derivative(system, state, context);
            var k2 = Derivative(system, Advance(state, k1, half, context), context);
            var k3 = Derivative(system, Advance(state, k2, half, context), context);
            var k4 = Derivative(system, Advance(state, k3, sampleTime, context), context);
            ComputingContextExecution.ForEach(context, 0, n, i =>
                state[i] += sampleTime * (k1[i] + T.CreateChecked(2) * k2[i] + T.CreateChecked(2) * k3[i] + k4[i]) / T.CreateChecked(6), workPerItem: 1);
        }

        return response;
    }

    static T[] Derivative<T>(StateSpaceSystem<T> system, T[] state, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var result = new T[state.Length];
        ComputingContextExecution.ForEach(context, 0, state.Length, row =>
        {
            T sum = system.B[row, 0];
            for (int column = 0; column < state.Length; column++)
                sum += system.A[row, column] * state[column];
            result[row] = sum;
        }, workPerItem: state.Length);

        return result;
    }

    static T[] Advance<T>(T[] state, T[] slope, T step, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var next = new T[state.Length];
        ComputingContextExecution.ForEach(context, 0, state.Length, i => next[i] = state[i] + step * slope[i], workPerItem: 1);
        return next;
    }

    static T[] FindControllableDirection<T>(Matrix<T> a, Matrix<T> b, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int inputs = b.Columns;
        var candidates = new List<T[]>();
        for (int input = 0; input < inputs; input++)
        {
            var unit = new T[inputs];
            unit[input] = T.One;
            candidates.Add(unit);
        }

        var ones = new T[inputs];
        var ramp = new T[inputs];
        var alternating = new T[inputs];
        for (int input = 0; input < inputs; input++)
        {
            ones[input] = T.One;
            ramp[input] = T.CreateChecked(input + 1);
            alternating[input] = input % 2 == 0 ? T.One : -T.One;
        }

        candidates.Add(ones);
        candidates.Add(ramp);
        candidates.Add(alternating);
        for (int attempt = 1; attempt <= 16; attempt++)
        {
            var mixed = new T[inputs];
            for (int input = 0; input < inputs; input++)
                mixed[input] = T.CreateChecked(((attempt + 3) * (input + 1)) % 7 - 3);
            candidates.Add(mixed);
        }

        foreach (var direction in candidates)
        {
            var combined = new Matrix<T>(b.Rows, 1);
            bool nonzero = false;
            for (int row = 0; row < b.Rows; row++)
            {
                T sum = T.Zero;
                for (int input = 0; input < inputs; input++)
                    sum += b[row, input] * direction[input];
                combined[row, 0] = sum;
                nonzero |= sum != T.Zero;
            }

            if (nonzero && Rank(ControllabilityMatrix(a, combined, context), context) == a.Rows)
                return direction;
        }

        throw new InvalidOperationException("No controllable input direction was found.");
    }

    static int Rank<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var svd = MatrixDecomposition.SingularValueDecomposition(matrix, null, context);
        T largest = T.Zero;
        foreach (T value in svd.SingularValues)
            largest = T.Max(largest, value);
        T tolerance = T.CreateChecked(Math.Max(matrix.Rows, matrix.Columns)) * T.Epsilon * (largest + T.One) * T.CreateChecked(32);
        int rank = 0;
        foreach (T value in svd.SingularValues)
        {
            if (value > tolerance)
                rank++;
        }

        return rank;
    }

    static Matrix<T> MatrixExponential<T>(Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = matrix.Rows;
        T norm = T.Zero;
        for (int row = 0; row < n; row++)
        {
            T sum = T.Zero;
            for (int column = 0; column < n; column++)
                sum += T.Abs(matrix[row, column]);
            norm = T.Max(norm, sum);
        }

        int squares = 0;
        var scaled = Clone(matrix);
        while (norm > T.CreateChecked(0.5))
        {
            scaled = scaled / T.CreateChecked(2);
            norm /= T.CreateChecked(2);
            squares++;
        }

        var result = Matrix<T>.Eye(n);
        var term = Matrix<T>.Eye(n);
        for (int k = 1; k <= 24; k++)
        {
            term = Matrix<T>.Multiply(term, scaled, context) / T.CreateChecked(k);
            result = result + term;
        }

        for (int i = 0; i < squares; i++)
            result = Matrix<T>.Multiply(result, result, context);
        return result;
    }

    static Matrix<T> Clone<T>(Matrix<T> source) where T : struct, IFloatingPointIeee754<T>
    {
        var copy = new Matrix<T>(source.Rows, source.Columns);
        for (int row = 0; row < source.Rows; row++)
            for (int column = 0; column < source.Columns; column++)
                copy[row, column] = source[row, column];
        return copy;
    }

    static void Copy<T>(Matrix<T> source, Matrix<T> target, int rowOffset, int columnOffset, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        ComputingContextExecution.ForEach(context, 0, source.Rows, row =>
        {
            for (int column = 0; column < source.Columns; column++)
                target[rowOffset + row, columnOffset + column] = source[row, column];
        }, workPerItem: source.Columns);
    }
}

/// <summary>Multi-input multi-output state-space system.</summary>
/// <typeparam name="T">Floating-point type of the matrices.</typeparam>
public class StateSpaceSystem<T>
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Creates a state-space system.</summary>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="c">Output matrix.</param>
    /// <param name="d">Feedthrough matrix.</param>
    public StateSpaceSystem(Matrix<T> a, Matrix<T> b, Matrix<T> c, Matrix<T> d)
    {
        A = a;
        B = b;
        C = c;
        D = d;
    }

    /// <summary>State matrix.</summary>
    public Matrix<T> A { get; }

    /// <summary>Input matrix.</summary>
    public Matrix<T> B { get; }

    /// <summary>Output matrix.</summary>
    public Matrix<T> C { get; }

    /// <summary>Feedthrough matrix.</summary>
    public Matrix<T> D { get; }
}

/// <summary>Single-precision multi-input state-space system.</summary>
public sealed class StateSpaceSystemFp32 : StateSpaceSystem<float>
{
    /// <summary>Creates a single-precision state-space system.</summary>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="c">Output matrix.</param>
    /// <param name="d">Feedthrough matrix.</param>
    public StateSpaceSystemFp32(Matrix<float> a, Matrix<float> b, Matrix<float> c, Matrix<float> d)
        : base(a, b, c, d)
    {
    }
}

/// <summary>Double-precision multi-input state-space system.</summary>
public sealed class StateSpaceSystemFp64 : StateSpaceSystem<double>
{
    /// <summary>Creates a double-precision state-space system.</summary>
    /// <param name="a">State matrix.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="c">Output matrix.</param>
    /// <param name="d">Feedthrough matrix.</param>
    public StateSpaceSystemFp64(Matrix<double> a, Matrix<double> b, Matrix<double> c, Matrix<double> d)
        : base(a, b, c, d)
    {
    }
}
