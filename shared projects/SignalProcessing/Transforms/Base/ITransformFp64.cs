namespace Vorcyc.Mathematics.SignalProcessing.Transforms.Base;

/// <summary>
/// Interface for real-valued double-precision transforms.
/// </summary>
public interface ITransformFp64
{
    /// <summary>Gets transform size.</summary>
    int Size { get; }

    /// <summary>Does direct transform.</summary>
    void Direct(double[] input, double[] output);

    /// <summary>Does normalized direct transform.</summary>
    void DirectNorm(double[] input, double[] output);

    /// <summary>Does inverse transform.</summary>
    void Inverse(double[] input, double[] output);

    /// <summary>Does normalized inverse transform.</summary>
    void InverseNorm(double[] input, double[] output);
}
