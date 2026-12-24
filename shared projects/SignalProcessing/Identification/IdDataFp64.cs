namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>Double-precision identification session that forwards to <see cref="IdData{T}"/> of <see cref="double"/>.</summary>
public sealed class IdDataFp64
{
    readonly IdData<double> _data;

    /// <summary>Copies <paramref name="output"/> and the optional <paramref name="input"/>.</summary>
    /// <param name="output">Measured output.</param>
    /// <param name="input">Measured input, or null for a time series.</param>
    /// <param name="sampleTime">Sample interval.</param>
    public IdDataFp64(double[] output, double[]? input, double sampleTime)
    {
        _data = new IdData<double>(output, input, sampleTime);
    }

    IdDataFp64(IdData<double> data) => _data = data;

    /// <summary>Measured output.</summary>
    public double[] Output => _data.Output;

    /// <summary>Measured input, or null for a time series.</summary>
    public double[]? Input => _data.Input;

    /// <summary>Sample interval.</summary>
    public double SampleTime => _data.SampleTime;

    /// <summary>Number of samples.</summary>
    public int Samples => _data.Samples;

    /// <summary>Output-only session.</summary>
    public static IdDataFp64 TimeSeries(double[] output, double sampleTime = 1d)
        => new(IdData<double>.TimeSeries(output, sampleTime));

    /// <summary>Input and output session.</summary>
    public static IdDataFp64 FromInputOutput(double[] input, double[] output, double sampleTime = 1d)
        => new(IdData<double>.FromInputOutput(input, output, sampleTime));

    /// <summary>Returns the generic session.</summary>
    public IdData<double> ToGeneric() => _data;

    /// <summary>Wraps an existing generic session.</summary>
    public static IdDataFp64 FromGeneric(IdData<double> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new IdDataFp64(data);
    }
}
