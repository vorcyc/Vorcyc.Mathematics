using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>Multi-input multi-output identification record.</summary>
/// <typeparam name="T">Sample type.</typeparam>
public class MimoIdData<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Creates a multi-input multi-output record.</summary>
    /// <param name="inputs">Inputs indexed as [sample, input].</param>
    /// <param name="outputs">Outputs indexed as [sample, output].</param>
    /// <param name="sampleTime">Sample interval.</param>
    public MimoIdData(T[,] inputs, T[,] outputs, double sampleTime)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(outputs);
        if (inputs.GetLength(0) != outputs.GetLength(0) || inputs.GetLength(0) == 0)
            throw new ArgumentException("Inputs and outputs must have the same positive sample count.");
        if (sampleTime <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleTime));
        Inputs = (T[,])inputs.Clone();
        Outputs = (T[,])outputs.Clone();
        SampleTime = sampleTime;
    }

    /// <summary>Inputs indexed as [sample, input].</summary>
    public T[,] Inputs { get; }

    /// <summary>Outputs indexed as [sample, output].</summary>
    public T[,] Outputs { get; }

    /// <summary>Sample interval.</summary>
    public double SampleTime { get; }

    /// <summary>Number of samples.</summary>
    public int Samples => Outputs.GetLength(0);
}

/// <summary>Single-precision multi-input identification record.</summary>
public sealed class MimoIdDataFp32 : MimoIdData<float>
{
    /// <summary>Creates a single-precision record.</summary>
    /// <param name="inputs">Inputs indexed as [sample, input].</param>
    /// <param name="outputs">Outputs indexed as [sample, output].</param>
    /// <param name="sampleTime">Sample interval.</param>
    public MimoIdDataFp32(float[,] inputs, float[,] outputs, double sampleTime)
        : base(inputs, outputs, sampleTime)
    {
    }
}

/// <summary>Double-precision multi-input identification record.</summary>
public sealed class MimoIdDataFp64 : MimoIdData<double>
{
    /// <summary>Creates a double-precision record.</summary>
    /// <param name="inputs">Inputs indexed as [sample, input].</param>
    /// <param name="outputs">Outputs indexed as [sample, output].</param>
    /// <param name="sampleTime">Sample interval.</param>
    public MimoIdDataFp64(double[,] inputs, double[,] outputs, double sampleTime)
        : base(inputs, outputs, sampleTime)
    {
    }
}

/// <summary>Multi-input ARX coefficients.</summary>
/// <typeparam name="T">Coefficient type.</typeparam>
public class MimoArxModel<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Creates a multi-input ARX model.</summary>
    /// <param name="coefficients">Coefficients for each output.</param>
    public MimoArxModel(T[][] coefficients, T[][,]? parameterCovariance = null)
    {
        Coefficients = coefficients;
        ParameterCovariance = parameterCovariance ?? [];
    }

    /// <summary>Coefficients for each output.</summary>
    public T[][] Coefficients { get; }

    /// <summary>Covariance of the coefficients, one matrix per output.</summary>
    public T[][,] ParameterCovariance { get; }
}

/// <summary>Single-precision multi-input ARX model.</summary>
public sealed class MimoArxModelFp32 : MimoArxModel<float>
{
    /// <summary>Creates a single-precision model.</summary>
    /// <param name="coefficients">Coefficients for each output.</param>
    public MimoArxModelFp32(float[][] coefficients) : base(coefficients) { }
}

/// <summary>Double-precision multi-input ARX model.</summary>
public sealed class MimoArxModelFp64 : MimoArxModel<double>
{
    /// <summary>Creates a double-precision model.</summary>
    /// <param name="coefficients">Coefficients for each output.</param>
    public MimoArxModelFp64(double[][] coefficients) : base(coefficients) { }
}

/// <summary>Multi-input transfer-function estimate.</summary>
/// <typeparam name="T">Coefficient type.</typeparam>
public class MimoTransferModel<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Creates a multi-input transfer-function model.</summary>
    /// <param name="numerators">Numerators indexed by output and input.</param>
    /// <param name="denominators">Denominators indexed by output.</param>
    public MimoTransferModel(T[][,] numerators, T[][] denominators)
    {
        Numerators = numerators;
        Denominators = denominators;
    }

    /// <summary>Numerators indexed by output and input.</summary>
    public T[][,] Numerators { get; }

    /// <summary>Denominators indexed by output.</summary>
    public T[][] Denominators { get; }
}

/// <summary>Single-precision multi-input transfer-function model.</summary>
public sealed class MimoTransferModelFp32 : MimoTransferModel<float>
{
    /// <summary>Creates a single-precision model.</summary>
    /// <param name="numerators">Numerators indexed by output and input.</param>
    /// <param name="denominators">Denominators indexed by output.</param>
    public MimoTransferModelFp32(float[][,] numerators, float[][] denominators) : base(numerators, denominators) { }
}

/// <summary>Double-precision multi-input transfer-function model.</summary>
public sealed class MimoTransferModelFp64 : MimoTransferModel<double>
{
    /// <summary>Creates a double-precision model.</summary>
    /// <param name="numerators">Numerators indexed by output and input.</param>
    /// <param name="denominators">Denominators indexed by output.</param>
    public MimoTransferModelFp64(double[][,] numerators, double[][] denominators) : base(numerators, denominators) { }
}

/// <summary>Multi-input state-space estimate.</summary>
/// <typeparam name="T">Coefficient type.</typeparam>
public class MimoStateSpaceModel<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Creates a multi-input state-space model.</summary>
    /// <param name="system">Estimated system.</param>
    public MimoStateSpaceModel(StateSpaceSystem<T> system, T[,]? parameterCovariance = null)
    {
        System = system;
        ParameterCovariance = parameterCovariance ?? new T[0, 0];
    }

    /// <summary>Estimated system.</summary>
    public StateSpaceSystem<T> System { get; }

    /// <summary>Covariance of the estimated Markov coefficients.</summary>
    public T[,] ParameterCovariance { get; }
}

/// <summary>Single-precision multi-input state-space model.</summary>
public sealed class MimoStateSpaceModelFp32 : MimoStateSpaceModel<float>
{
    /// <summary>Creates a single-precision model.</summary>
    /// <param name="system">Estimated system.</param>
    public MimoStateSpaceModelFp32(StateSpaceSystem<float> system) : base(system) { }
}

/// <summary>Double-precision multi-input state-space model.</summary>
public sealed class MimoStateSpaceModelFp64 : MimoStateSpaceModel<double>
{
    /// <summary>Creates a double-precision model.</summary>
    /// <param name="system">Estimated system.</param>
    public MimoStateSpaceModelFp64(StateSpaceSystem<double> system) : base(system) { }
}

/// <summary>Multi-input identification estimators. Single-input entries stay on <see cref="SystemIdentification"/>.</summary>
public static partial class MimoIdentification
{
    /// <summary>Estimates a multi-input ARX model by least squares.</summary>
    /// <typeparam name="T">Sample type.</typeparam>
    /// <param name="data">Identification record.</param>
    /// <param name="na">Output lag count.</param>
    /// <param name="nb">Input lag count.</param>
    /// <param name="nk">Input delay.</param>
    /// <param name="context">Execution policy for independent outputs and least squares. Null uses the ambient context.</param>
    /// <returns>ARX coefficients for each output.</returns>
    public static MimoArxModel<T> Arx<T>(MimoIdData<T> data, int na, int nb, int nk = 1, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int outputs = data.Outputs.GetLength(1);
        var coefficients = new T[outputs][];
        ComputingContextExecution.ForEach(context, 0, outputs, output =>
        {
            coefficients[output] = FitOutput(data, output, na, nb, nk, context);
        }, workPerItem: data.Samples);
        var covariance = new T[outputs][,];
        for (int output = 0; output < outputs; output++)
            covariance[output] = CoefficientCovariance(data, output, na, nb, nk, coefficients[output], context);
        return new MimoArxModel<T>(coefficients, covariance);
    }

    /// <summary>Estimates a multi-input transfer function from the ARX coefficients.</summary>
    /// <typeparam name="T">Sample type.</typeparam>
    /// <param name="data">Identification record.</param>
    /// <param name="na">Denominator order.</param>
    /// <param name="nb">Numerator order.</param>
    /// <param name="context">Execution policy for the ARX fit. Null uses the ambient context.</param>
    /// <returns>Numerators and denominators.</returns>
    public static MimoTransferModel<T> TransferFunctionEstimate<T>(MimoIdData<T> data, int na, int nb, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var arx = Arx(data, na, nb, context: context);
        int outputs = data.Outputs.GetLength(1);
        int inputs = data.Inputs.GetLength(1);
        var numerators = new T[outputs][,];
        var denominators = new T[outputs][];
        for (int output = 0; output < outputs; output++)
        {
            var coefficients = arx.Coefficients[output];
            denominators[output] = new T[na + 1];
            denominators[output][0] = T.One;
            for (int i = 0; i < na; i++)
                denominators[output][i + 1] = coefficients[i];
            numerators[output] = new T[inputs, nb];
            for (int input = 0; input < inputs; input++)
                for (int lag = 0; lag < nb; lag++)
                    numerators[output][input, lag] = coefficients[na + input * nb + lag];
        }

        return new MimoTransferModel<T>(numerators, denominators);
    }

    /// <summary>Estimates a multi-input state-space model from the block Hankel matrix of the outputs.</summary>
    /// <typeparam name="T">Sample type.</typeparam>
    /// <param name="data">Identification record.</param>
    /// <param name="order">State order.</param>
    /// <param name="context">Execution policy for design rows, least squares, and the Hankel decomposition. Null uses the ambient context.</param>
    /// <returns>Estimated state-space model.</returns>
    public static MimoStateSpaceModel<T> StateSpaceEstimate<T>(MimoIdData<T> data, int order, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int samples = data.Samples;
        int inputs = data.Inputs.GetLength(1);
        int outputs = data.Outputs.GetLength(1);
        int states = Math.Max(order, 1);
        int block = states + 1;
        int lags = Math.Max(2 * block, 2 * states + 2);
        if (samples <= lags + 1)
            lags = Math.Max(1, samples / 3);
        int rows = Math.Max(samples - lags, 1);
        var design = new Matrix<T>(rows, (lags + 1) * inputs);
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            int time = Math.Min(lags + row, samples - 1);
            for (int lag = 0; lag <= lags; lag++)
            {
                int source = Math.Max(time - lag, 0);
                for (int input = 0; input < inputs; input++)
                    design[row, lag * inputs + input] = data.Inputs[source, input];
            }
        }, workPerItem: (lags + 1) * inputs);

        var markov = new T[lags + 1][,];
        for (int lag = 0; lag <= lags; lag++)
            markov[lag] = new T[outputs, inputs];
        ComputingContextExecution.ForEach(context, 0, outputs, output =>
        {
            var target = new T[rows];
            for (int row = 0; row < rows; row++)
                target[row] = data.Outputs[Math.Min(lags + row, samples - 1), output];
            var solved = design.SolveLeastSquares(target, context);
            for (int lag = 0; lag <= lags; lag++)
                for (int input = 0; input < inputs; input++)
                    markov[lag][output, input] = solved[lag * inputs + input];
        }, workPerItem: rows);

        int blockColumns = block;
        var hankel = new Matrix<T>(block * outputs, blockColumns * inputs);
        for (int rowBlock = 0; rowBlock < block; rowBlock++)
        {
            for (int columnBlock = 0; columnBlock < blockColumns; columnBlock++)
            {
                int lag = Math.Min(rowBlock + columnBlock + 1, lags);
                for (int output = 0; output < outputs; output++)
                    for (int input = 0; input < inputs; input++)
                        hankel[rowBlock * outputs + output, columnBlock * inputs + input] = markov[lag][output, input];
            }
        }

        var svd = MatrixDecomposition.SingularValueDecomposition(hankel, null, context);
        int kept = Math.Min(states, svd.SingularValues.Length);
        var observability = new Matrix<T>(hankel.Rows, states);
        var controllability = new Matrix<T>(states, hankel.Columns);
        ComputingContextExecution.ForEach(context, 0, kept, column =>
        {
            T scale = T.Sqrt(T.Max(svd.SingularValues[column], T.Zero));
            for (int row = 0; row < hankel.Rows; row++)
                observability[row, column] = svd.U[row, column] * scale;
            for (int columnIndex = 0; columnIndex < hankel.Columns; columnIndex++)
                controllability[column, columnIndex] = scale * svd.VT[column, columnIndex];
        }, workPerItem: hankel.Rows + hankel.Columns);

        var observation = new Matrix<T>(outputs, states);
        for (int output = 0; output < outputs; output++)
            for (int state = 0; state < states; state++)
                observation[output, state] = observability[output, state];

        var inputMatrix = new Matrix<T>(states, inputs);
        for (int state = 0; state < states; state++)
            for (int input = 0; input < inputs; input++)
                inputMatrix[state, input] = controllability[state, input];

        var transition = Matrix<T>.Eye(states);
        int shiftRows = (block - 1) * outputs;
        if (shiftRows > 0)
        {
            var upper = new Matrix<T>(shiftRows, states);
            for (int row = 0; row < shiftRows; row++)
                for (int state = 0; state < states; state++)
                    upper[row, state] = observability[row, state];
            ComputingContextExecution.ForEach(context, 0, states, state =>
            {
                var target = new T[shiftRows];
                for (int row = 0; row < shiftRows; row++)
                    target[row] = observability[row + outputs, state];
                var solved = upper.SolveLeastSquares(target, context);
                for (int row = 0; row < states; row++)
                    transition[row, state] = solved[row];
            }, workPerItem: shiftRows);
        }

        var direct = new Matrix<T>(outputs, inputs);
        for (int output = 0; output < outputs; output++)
            for (int input = 0; input < inputs; input++)
                direct[output, input] = markov[0][output, input];

        return new MimoStateSpaceModel<T>(new StateSpaceSystem<T>(transition, inputMatrix, observation, direct), MarkovCovariance(design, context));
    }

    /// <summary>Estimates a continuous-time transfer function from sampled data.</summary>
    /// <typeparam name="T">Sample type.</typeparam>
    /// <param name="data">Single-input record interpreted in continuous time.</param>
    /// <param name="order">Denominator order.</param>
    /// <param name="context">Execution policy for design rows and least squares. Null uses the ambient context.</param>
    /// <returns>Continuous-time numerator and denominator, highest power first.</returns>
    public static (T[] Numerator, T[] Denominator) ContinuousTransfer<T>(IdData<T> data, int order, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Input == null)
            throw new ArgumentException("Continuous identification needs an input.");
        if (order < 1)
            throw new ArgumentOutOfRangeException(nameof(order));

        int samples = data.Samples;
        T dt = T.CreateChecked(data.SampleTime);
        int rows = Math.Max(samples - order - 1, 1);
        int columns = order + order;
        var design = new Matrix<T>(rows, columns);
        var target = new T[rows];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            int t = row + order;
            target[row] = Derivative(data.Output, t, order, dt);
            for (int k = 0; k < order; k++)
                design[row, k] = -Derivative(data.Output, t, order - 1 - k, dt);
            for (int k = 0; k < order; k++)
                design[row, order + k] = Derivative(data.Input, t, order - 1 - k, dt);
        }, workPerItem: columns);

        var solved = design.SolveLeastSquares(target, context);
        var denominator = new T[order + 1];
        denominator[0] = T.One;
        var numerator = new T[order];
        for (int i = 0; i < order; i++)
        {
            denominator[i + 1] = solved[i];
            numerator[i] = solved[order + i];
        }

        return (numerator, denominator);
    }

    static T[] FitOutput<T>(MimoIdData<T> data, int output, int na, int nb, int nk, ComputingContext? context)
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
            {
                for (int lag = 0; lag < nb; lag++)
                    design[row, na + input * nb + lag] = data.Inputs[Math.Max(t - nk - lag, 0), input];
            }
        }, workPerItem: columns);

        return design.SolveLeastSquares(target, context);
    }

    static T Derivative<T>(T[] values, int index, int order, T dt)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (order <= 0)
            return values[Math.Clamp(index, 0, values.Length - 1)];
        var previous = new T[values.Length];
        for (int i = 1; i < values.Length; i++)
            previous[i] = (values[i] - values[i - 1]) / dt;
        previous[0] = previous[Math.Min(1, values.Length - 1)];
        return Derivative(previous, index, order - 1, dt);
    }
}
