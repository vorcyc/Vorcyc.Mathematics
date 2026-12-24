namespace Vorcyc.Mathematics.Dispatch;

/// <summary>
/// Settings read only after a call has already selected a parallel kernel.
/// </summary>
public sealed class ParallelExecution
{
    /// <summary>No worker cap. Parallel kernels use <see cref="Environment.ProcessorCount"/>.</summary>
    public static ParallelExecution Unlimited { get; } = new(null);

    /// <summary>
    /// Creates parallel settings.
    /// </summary>
    /// <param name="maxDegreeOfParallelism">
    /// Positive worker cap. Null uses <see cref="Environment.ProcessorCount"/>.
    /// A cap of 1 does not start <see cref="Parallel.For"/>.
    /// </param>
    public ParallelExecution(int? maxDegreeOfParallelism = null)
    {
        if (maxDegreeOfParallelism is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxDegreeOfParallelism),
                "Must be positive when specified.");
        }

        MaxDegreeOfParallelism = maxDegreeOfParallelism;
    }

    /// <summary>Gets the worker cap. Null uses the machine processor count.</summary>
    public int? MaxDegreeOfParallelism { get; }

    /// <inheritdoc />
    public override bool Equals(object? obj)
        => obj is ParallelExecution other
           && MaxDegreeOfParallelism == other.MaxDegreeOfParallelism;

    /// <inheritdoc />
    public override int GetHashCode() => MaxDegreeOfParallelism.GetValueOrDefault();
}
