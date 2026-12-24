namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>
/// Single-input, single-output identification session: output, optional input, and sample time.
/// </summary>
public sealed class IdDataFp32
{
    /// <summary>
    /// Clones output and, when input is not null, clones input.
    /// </summary>
    /// <param name="output">Measured output. It must be non-empty.</param>
    /// <param name="input">Optional input of the same length, or null for a time series.</param>
    /// <param name="sampleTime">Sample interval. It must be greater than zero.</param>
    /// <exception cref="ArgumentNullException">output is null.</exception>
    /// <exception cref="ArgumentException">output is empty, or input is not null and its length differs from output.</exception>
    /// <exception cref="ArgumentOutOfRangeException">sampleTime is not greater than zero.</exception>
    public IdDataFp32(float[] output, float[]? input, float sampleTime)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (output.Length == 0)
            throw new ArgumentException("The output record is empty.", nameof(output));
        if (sampleTime <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleTime));
        if (input != null && input.Length != output.Length)
            throw new ArgumentException("Input and output must have the same length.");

        Output = (float[])output.Clone();
        Input = input == null ? null : (float[])input.Clone();
        SampleTime = sampleTime;
    }

    /// <summary>
    /// Gets the cloned output record.
    /// </summary>
    public float[] Output { get; }

    /// <summary>
    /// Gets the cloned input record, or null when this session is a time series.
    /// </summary>
    public float[]? Input { get; }

    /// <summary>
    /// Gets the sample interval stored for this record.
    /// </summary>
    public float SampleTime { get; }

    /// <summary>
    /// Gets the number of output samples.
    /// </summary>
    public int Samples => Output.Length;

    /// <summary>
    /// Creates a session with a null input.
    /// </summary>
    /// <param name="output">Measured output. It must be non-empty.</param>
    /// <param name="sampleTime">Sample interval. The default is 1.</param>
    /// <returns>The identification record.</returns>
    /// <exception cref="ArgumentNullException">output is null.</exception>
    /// <exception cref="ArgumentException">output is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">sampleTime is not greater than zero.</exception>
    public static IdDataFp32 TimeSeries(float[] output, float sampleTime = 1f)
        => new(output, input: null, sampleTime);

    /// <summary>
    /// Creates a session from an input and an output of the same length.
    /// </summary>
    /// <param name="input">Input samples.</param>
    /// <param name="output">Measured output. It must be non-empty and the same length as input.</param>
    /// <param name="sampleTime">Sample interval. The default is 1.</param>
    /// <returns>The identification record.</returns>
    /// <exception cref="ArgumentNullException">output is null.</exception>
    /// <exception cref="ArgumentException">output is empty, or input is not null and its length differs from output.</exception>
    /// <exception cref="ArgumentOutOfRangeException">sampleTime is not greater than zero.</exception>
    public static IdDataFp32 FromInputOutput(float[] input, float[] output, float sampleTime = 1f)
        => new(output, input, sampleTime);

    /// <summary>
    /// Copies this session into <see cref="IdData{T}"/> of <see cref="float"/>.
    /// <see cref="SampleTime"/> is cast to <see cref="double"/>.
    /// </summary>
    public IdData<float> ToGeneric()
        => new(Output, Input, (double)SampleTime);
}
