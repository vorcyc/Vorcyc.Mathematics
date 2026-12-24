using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>
/// Single-input, single-output identification session with samples in <typeparamref name="T"/>.
/// <see cref="SampleTime"/> stays <see cref="double"/>, matching a clock interval rather than a signal sample.
/// </summary>
/// <typeparam name="T">Sample type.</typeparam>
public sealed class IdData<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Copies <paramref name="output"/> and the optional <paramref name="input"/>.</summary>
    public IdData(T[] output, T[]? input, double sampleTime)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (output.Length == 0)
            throw new ArgumentException("The output record is empty.", nameof(output));
        if (sampleTime <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleTime));
        if (input != null && input.Length != output.Length)
            throw new ArgumentException("Input and output must have the same length.");

        Output = (T[])output.Clone();
        Input = input == null ? null : (T[])input.Clone();
        SampleTime = sampleTime;
    }

    /// <summary>Measured output. The array is a copy owned by this session.</summary>
    public T[] Output { get; }

    /// <summary>Measured input, or <see langword="null"/> for a time series.</summary>
    public T[]? Input { get; }

    /// <summary>Sample interval. This is a clock value, not a sample of <typeparamref name="T"/>.</summary>
    public double SampleTime { get; }

    /// <summary>Number of samples in <see cref="Output"/>.</summary>
    public int Samples => Output.Length;

    /// <summary>Output-only session.</summary>
    public static IdData<T> TimeSeries(T[] output, double sampleTime = 1d)
        => new(output, input: null, sampleTime);

    /// <summary>Input and output session.</summary>
    public static IdData<T> FromInputOutput(T[] input, T[] output, double sampleTime = 1d)
        => new(output, input, sampleTime);
}
