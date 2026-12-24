namespace Vorcyc.Mathematics.MachineLearning;

/// <summary>
/// Call-scoped execution policy installed by <see cref="ModelBatchExtensions"/> for one batch prediction.
/// A null value means that call did not override the model context.
/// </summary>
internal static class ModelBatchContextOverride
{
    private static readonly AsyncLocal<ComputingContext?> Ambient = new();

    /// <summary>The override for the current async flow, or null when this call did not set one.</summary>
    internal static ComputingContext? Current => Ambient.Value;

    /// <summary>The call override when one is installed; otherwise <paramref name="modelContext"/>.</summary>
    internal static ComputingContext? Effective(ComputingContext? modelContext) => Current ?? modelContext;

    /// <summary>
    /// Installs <paramref name="context"/> until the returned scope is disposed.
    /// A null context clears the override so the model context, then the ambient scope, is used.
    /// </summary>
    internal static IDisposable Enter(ComputingContext? context)
    {
        var previous = Ambient.Value;
        Ambient.Value = context;
        return new Scope(previous);
    }

    /// <summary>
    /// Runs one prediction per row. When a call override is installed and the parallel gate allows it,
    /// the rows run under that override. Otherwise the loop stays sequential.
    /// </summary>
    internal static void Map<T>(int rows, long workPerItem, Span<T> destination, Func<int, T> map)
    {
        var context = Current;
        if (context is not null && ComputingContextExecution.UseParallelIndexed(context, rows, workPerItem))
        {
            var buffer = new T[rows];
            ComputingContextExecution.ForEach(
                context,
                0,
                rows,
                i => buffer[i] = map(i),
                workPerItem: workPerItem);
            new ReadOnlySpan<T>(buffer).CopyTo(destination);
            return;
        }

        for (int i = 0; i < rows; i++)
            destination[i] = map(i);
    }

    private sealed class Scope : IDisposable
    {
        private readonly ComputingContext? _previous;
        private bool _disposed;

        public Scope(ComputingContext? previous = null) => _previous = previous;

        public void Dispose()
        {
            if (_disposed)
                return;

            Ambient.Value = _previous;
            _disposed = true;
        }
    }
}
