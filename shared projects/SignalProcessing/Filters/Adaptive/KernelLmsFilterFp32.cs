namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the quantized kernel LMS (QKLMS) Adaptive filter (Chen et al. 2012).
/// </summary>
/// <remarks>
/// <para>
/// The error e = d − y is learned by the LMS rule in the feature space of the kernel. The new input vector becomes a new center with the coefficient μ·e,
/// unless an existing center is closer than the quantization size: then the coefficient of the nearest center is updated instead.
/// When <see cref="MaxDictionarySize"/> is reached the dictionary stops growing and only the nearest center is updated.
/// </para>
/// <para>
/// The width σ of the kernel and the quantization size are in the units of the input signal.
/// Every sample costs O(<see cref="DictionarySize"/> · <see cref="Order"/>).
/// </para>
/// <para>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// </para>
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class KernelLmsFilterFp32
{
    private readonly KernelLmsFilter<float> _impl;

    /// <summary>Constructs <see cref="KernelLmsFilterFp32"/>.</summary>
    public KernelLmsFilterFp32(int order, float mu = 0.5f, float kernelWidth = 1f, float quantizationSize = 0.1f, int maxDictionarySize = 2000)
    {
        _impl = new KernelLmsFilter<float>(order, mu, kernelWidth, quantizationSize, maxDictionarySize);
    }

    /// <summary>Gets the embedding dimension.</summary>
    public int Order => _impl.Order;

    /// <summary>Gets the maximum number of the centers.</summary>
    public int MaxDictionarySize => _impl.MaxDictionarySize;

    /// <summary>Gets the current number of the centers.</summary>
    public int DictionarySize => _impl.DictionarySize;

    /// <summary>Restarts the signal history. The learned dictionary is preserved.</summary>
    public void Reset() => _impl.Reset();

    /// <summary>Removes all centers. The signal history is kept.</summary>
    public void ClearDictionary() => _impl.ClearDictionary();

    /// <summary>Processes one sample without adapting the dictionary.</summary>
    public float Process(float input) => _impl.Process(input);

    /// <summary>Processes one sample and adapts the dictionary.</summary>
    public float Process(float input, float desired) => _impl.Process(input, desired);

    /// <summary>Processes one sample and returns the a priori error.</summary>
    public float Process(float input, float desired, out float error)
    {
        var y = Process(input, desired);
        error = desired - y;
        return y;
    }

    /// <summary>Adaptively processes whole buffers. The recursion is serial in time.</summary>
    public void ProcessAll(ReadOnlySpan<float> input, ReadOnlySpan<float> desired, Span<float> output, Span<float> error = default)
        => _impl.ProcessAll(input, desired, output, error);
}
