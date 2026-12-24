namespace Vorcyc.Mathematics.Dispatch;

/// <summary>
/// CPU execution policy for one call or an ambient <see cref="ComputingScope"/>.
/// </summary>
/// <remarks>
/// Resolution order when an API accepts <c>ComputingContext?</c>:
/// the explicit argument, then <see cref="ComputingScope"/>, then the context installed by <see cref="Configure"/>.
/// A null argument continues that resolution. It does not force a serial kernel.
/// <see cref="Parallel"/> is read only after a parallel kernel has been selected.
/// Cut points come from built-in constants or <see cref="DispatchBenchmark.UseProfile"/>, not from this object.
/// </remarks>
public sealed class ComputingContext : IEquatable<ComputingContext>
{
    private static ComputingContext _configured = null!;

    /// <summary>Automatic dispatch using the active cut points.</summary>
    public static ComputingContext Auto { get; } = new(DispatchPreference.Auto, ParallelExecution.Unlimited);

    /// <summary>Scalar kernel. Does not start threads and does not use SIMD.</summary>
    public static ComputingContext Scalar { get; } = new(DispatchPreference.Scalar, ParallelExecution.Unlimited);

    /// <summary>Serial SIMD, with a scalar fallback. Does not start threads.</summary>
    public static ComputingContext PreferSimd { get; } = new(DispatchPreference.PreferSimd, ParallelExecution.Unlimited);

    /// <summary>Prefer the parallel kernel when one exists, ignoring the parallel size line.</summary>
    public static ComputingContext PreferParallel { get; } = new(DispatchPreference.PreferParallel, ParallelExecution.Unlimited);

    static ComputingContext()
    {
        _configured = Auto;
    }

    private ComputingContext(DispatchPreference preference, ParallelExecution parallel)
    {
        Preference = preference;
        Parallel = parallel ?? ParallelExecution.Unlimited;
    }

    /// <summary>Gets the dispatch preference.</summary>
    public DispatchPreference Preference { get; }

    /// <summary>Gets settings that apply only after a parallel kernel is selected.</summary>
    public ParallelExecution Parallel { get; }

    /// <summary>
    /// Creates a policy. <paramref name="parallel"/> is ignored while <see cref="DispatchPreference.Scalar"/> or <see cref="DispatchPreference.PreferSimd"/> is in effect.
    /// </summary>
    public static ComputingContext Create(
        DispatchPreference preference,
        ParallelExecution? parallel = null)
    {
        parallel ??= ParallelExecution.Unlimited;
        if (preference == DispatchPreference.Auto && ReferenceEquals(parallel, ParallelExecution.Unlimited))
            return Auto;
        if (preference == DispatchPreference.Scalar && ReferenceEquals(parallel, ParallelExecution.Unlimited))
            return Scalar;
        if (preference == DispatchPreference.PreferSimd && ReferenceEquals(parallel, ParallelExecution.Unlimited))
            return PreferSimd;
        if (preference == DispatchPreference.PreferParallel && ReferenceEquals(parallel, ParallelExecution.Unlimited))
            return PreferParallel;
        return new ComputingContext(preference, parallel);
    }

    /// <summary>
    /// Installs the policy used when a call passes null and no <see cref="ComputingScope"/> is active.
    /// Does not change cut points, and does not change a scope that is already entered.
    /// </summary>
    public static void Configure(ComputingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Volatile.Write(ref _configured, context);
    }

    /// <summary>The policy currently installed by <see cref="Configure"/>.</summary>
    internal static ComputingContext Configured => Volatile.Read(ref _configured);

    /// <summary>
    /// Resolves the context used by an API call.
    /// Explicit argument, then scope, then <see cref="Configure"/>.
    /// </summary>
    public static ComputingContext Resolve(ComputingContext? context)
        => context ?? ComputingScope.Current ?? Configured ?? Auto;

    /// <inheritdoc />
    public bool Equals(ComputingContext? other)
        => other is not null
           && Preference == other.Preference
           && Parallel.Equals(other.Parallel);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as ComputingContext);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Preference, Parallel);
}
