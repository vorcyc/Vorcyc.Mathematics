using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Identification;

public static partial class MimoIdentification
{
    /// <summary>Estimates a multi-input state-space model whose order is the largest singular-value gap.</summary>
    /// <typeparam name="T">Sample type.</typeparam>
    /// <param name="data">Identification record.</param>
    /// <param name="maxOrder">Largest order to consider.</param>
    /// <param name="context">Execution policy forwarded to the estimate. Null uses the ambient context.</param>
    /// <returns>Estimated state-space model.</returns>
    public static MimoStateSpaceModel<T> StateSpaceEstimateByGap<T>(MimoIdData<T> data, int maxOrder, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int order = Math.Max(maxOrder, 1);
        var probe = StateSpaceEstimate(data, order, context);
        var singular = HankelSingularValues(data, order, context);
        int selected = 1;
        T bestGap = T.Zero;
        for (int i = 0; i < singular.Length - 1; i++)
        {
            T gap = singular[i] - singular[i + 1];
            if (gap > bestGap)
            {
                bestGap = gap;
                selected = i + 1;
            }
        }

        _ = probe;
        return StateSpaceEstimate(data, selected, context);
    }

    /// <summary>Estimates parameters of a nonlinear state equation by prediction error.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="stateEquation">Derivative of the state from time, state, input, and parameters.</param>
    /// <param name="parameters">Initial parameter values.</param>
    /// <param name="inputs">Input samples indexed by sample and input.</param>
    /// <param name="outputs">Measured outputs indexed by sample and output.</param>
    /// <param name="sampleTime">Sample interval.</param>
    /// <param name="initialState">Initial state.</param>
    /// <param name="context">Execution policy for independent parameter perturbations. Null uses the ambient context. The simulation stays sequential.</param>
    /// <returns>Estimated parameters.</returns>
    public static T[] GreyBoxIdentify<T>(
        Func<T, T[], T[], T[], T[]> stateEquation,
        T[] parameters,
        T[,] inputs,
        T[,] outputs,
        T sampleTime,
        T[] initialState,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(stateEquation);
        var estimate = (T[])parameters.Clone();
        T damping = T.CreateChecked(1e-3);
        for (int iteration = 0; iteration < 20; iteration++)
        {
            var residual = PredictionResidual(stateEquation, estimate, inputs, outputs, sampleTime, initialState, context);
            var jacobian = new T[residual.Length, estimate.Length];
            ComputingContextExecution.ForEach(context, 0, estimate.Length, column =>
            {
                var shifted = (T[])estimate.Clone();
                T step = T.Max(T.Abs(shifted[column]), T.One) * T.CreateChecked(1e-6);
                shifted[column] += step;
                var perturbed = PredictionResidual(stateEquation, shifted, inputs, outputs, sampleTime, initialState, context);
                for (int row = 0; row < residual.Length; row++)
                    jacobian[row, column] = (perturbed[row] - residual[row]) / step;
            }, workPerItem: residual.Length);
            var gram = new Matrix<T>(estimate.Length, estimate.Length);
            var rhs = new T[estimate.Length];
            ComputingContextExecution.ForEach(context, 0, estimate.Length, column =>
            {
                T right = T.Zero;
                for (int row = 0; row < residual.Length; row++)
                    right -= jacobian[row, column] * residual[row];
                rhs[column] = right;
                for (int other = 0; other < estimate.Length; other++)
                {
                    T sum = T.Zero;
                    for (int row = 0; row < residual.Length; row++)
                        sum += jacobian[row, column] * jacobian[row, other];
                    gram[column, other] = sum;
                }

                gram[column, column] += damping;
            }, workPerItem: residual.Length);

            T[] delta;
            try
            {
                delta = gram.Solve(rhs);
            }
            catch (InvalidOperationException)
            {
                break;
            }

            T change = T.Zero;
            for (int i = 0; i < estimate.Length; i++)
            {
                estimate[i] += delta[i];
                change = T.Max(change, T.Abs(delta[i]));
            }

            if (change <= T.CreateChecked(1e-8))
                break;
        }

        return estimate;
    }

    static T[,] CoefficientCovariance<T>(MimoIdData<T> data, int output, int na, int nb, int nk, T[] coefficients, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int inputs = data.Inputs.GetLength(1);
        int start = Math.Max(na, nb + nk - 1);
        int rows = Math.Max(data.Samples - start, 1);
        int columns = na + inputs * nb;
        var design = new Matrix<T>(rows, columns);
        var target = new T[rows];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            int t = Math.Min(start + row, data.Samples - 1);
            target[row] = data.Outputs[t, output];
            for (int lag = 0; lag < na; lag++)
                design[row, lag] = -data.Outputs[Math.Max(t - lag - 1, 0), output];
            for (int input = 0; input < inputs; input++)
                for (int lag = 0; lag < nb; lag++)
                    design[row, na + input * nb + lag] = data.Inputs[Math.Max(t - nk - lag, 0), input];
        }, workPerItem: columns);
        var residualParts = new T[rows];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            T fit = T.Zero;
            for (int column = 0; column < columns; column++)
                fit += design[row, column] * coefficients[column];
            T error = target[row] - fit;
            residualParts[row] = error * error;
        }, workPerItem: columns);
        T residual = T.Zero;
        for (int row = 0; row < rows; row++)
            residual += residualParts[row];

        T variance = residual / T.CreateChecked(Math.Max(rows - columns, 1));
        var gram = new Matrix<T>(columns, columns);
        ComputingContextExecution.ForEach(context, 0, columns, i =>
        {
            for (int j = 0; j < columns; j++)
            {
                T sum = T.Zero;
                for (int row = 0; row < rows; row++)
                    sum += design[row, i] * design[row, j];
                gram[i, j] = sum;
            }
        }, workPerItem: (long)columns * rows);

        var covariance = new T[columns, columns];
        ComputingContextExecution.ForEach(context, 0, columns, column =>
        {
            var unit = new T[columns];
            unit[column] = T.One;
            T[] solved;
            try
            {
                solved = gram.Solve(unit);
            }
            catch (InvalidOperationException)
            {
                solved = new T[columns];
            }

            for (int row = 0; row < columns; row++)
                covariance[row, column] = variance * solved[row];
        }, workPerItem: (long)columns * columns);

        return covariance;
    }

    static T[,] MarkovCovariance<T>(Matrix<T> design, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int columns = design.Columns;
        var gram = new Matrix<T>(columns, columns);
        ComputingContextExecution.ForEach(context, 0, columns, i =>
        {
            for (int j = 0; j < columns; j++)
            {
                T sum = T.Zero;
                for (int row = 0; row < design.Rows; row++)
                    sum += design[row, i] * design[row, j];
                gram[i, j] = sum;
            }
        }, workPerItem: design.Rows);
        var covariance = new T[columns, columns];
        ComputingContextExecution.ForEach(context, 0, columns, column =>
        {
            var unit = new T[columns];
            unit[column] = T.One;
            T[] solved;
            try
            {
                solved = gram.Solve(unit);
            }
            catch (InvalidOperationException)
            {
                solved = new T[columns];
            }

            for (int row = 0; row < columns; row++)
                covariance[row, column] = solved[row];
        }, workPerItem: (long)columns * columns);

        return covariance;
    }

    static T[] HankelSingularValues<T>(MimoIdData<T> data, int order, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var model = StateSpaceEstimate(data, order, context);
        try
        {
            return Vorcyc.Mathematics.SignalProcessing.Filters.Base.ControlAnalysis.BalancedRealization(model.System, discrete: true, context).HankelSingularValues;
        }
        catch (Exception)
        {
            int n = model.System.A.Rows;
            var values = new T[n];
            ComputingContextExecution.ForEach(context, 0, n, i => values[i] = T.Abs(model.System.A[i, i]), workPerItem: 1);
            Array.Sort(values);
            Array.Reverse(values);
            return values;
        }
    }

    static T[] PredictionResidual<T>(
        Func<T, T[], T[], T[], T[]> stateEquation,
        T[] parameters,
        T[,] inputs,
        T[,] outputs,
        T sampleTime,
        T[] initialState,
        ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int samples = outputs.GetLength(0);
        int outputCount = outputs.GetLength(1);
        var state = (T[])initialState.Clone();
        var residual = new T[samples * outputCount];
        for (int sample = 0; sample < samples; sample++)
        {
            int captured = sample;
            var current = state;
            ComputingContextExecution.ForEach(context, 0, outputCount, output =>
                residual[captured * outputCount + output] = (output < current.Length ? current[output] : T.Zero) - outputs[captured, output], workPerItem: 1);
            var input = new T[inputs.GetLength(1)];
            for (int column = 0; column < input.Length; column++)
                input[column] = inputs[sample, column];
            T time = sampleTime * T.CreateChecked(sample);
            var k1 = stateEquation(time, state, input, parameters);
            var k2 = stateEquation(time + sampleTime / T.CreateChecked(2), AdvanceState(state, k1, sampleTime / T.CreateChecked(2), context), input, parameters);
            var k3 = stateEquation(time + sampleTime / T.CreateChecked(2), AdvanceState(state, k2, sampleTime / T.CreateChecked(2), context), input, parameters);
            var k4 = stateEquation(time + sampleTime, AdvanceState(state, k3, sampleTime, context), input, parameters);
            var next = new T[state.Length];
            ComputingContextExecution.ForEach(context, 0, state.Length, i =>
                next[i] = state[i] + sampleTime * (k1[i] + T.CreateChecked(2) * k2[i] + T.CreateChecked(2) * k3[i] + k4[i]) / T.CreateChecked(6), workPerItem: 1);
            state = next;
        }

        return residual;
    }

    static T[] AdvanceState<T>(T[] state, T[] slope, T step, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var next = new T[state.Length];
        ComputingContextExecution.ForEach(context, 0, state.Length, i => next[i] = state[i] + step * slope[i], workPerItem: 1);
        return next;
    }
}
