namespace Vorcyc.Mathematics.Dispatch;

/// <summary>
/// Test and benchmark switch that bypasses cut points.
/// Not part of the public preference surface.
/// </summary>
internal static class KernelForce
{
    internal enum Kind
    {
        None,
        Scalar,
        Simd,
        Parallel
    }

    private static readonly AsyncLocal<Kind> Current = new();

    internal static Kind Active => Current.Value;

    internal static IDisposable Enter(Kind kind)
    {
        var previous = Current.Value;
        Current.Value = kind;
        return new Scope(previous);
    }

    private sealed class Scope : IDisposable
    {
        private readonly Kind _previous;
        private bool _disposed;

        public Scope(Kind previous) => _previous = previous;

        public void Dispose()
        {
            if (_disposed)
                return;
            Current.Value = _previous;
            _disposed = true;
        }
    }
}
