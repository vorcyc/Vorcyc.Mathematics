using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Transforms.Base;

using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms;

/// <summary>
/// Represents Fast Hartley Transform.
/// </summary>
public class HartleyTransformFp64 : ITransformFp64
{
    /// <summary>
    /// Gets size of Hartley transform.
    /// </summary>
    public int Size { get; private set; }

    /// <summary>
    /// Internal FFT transformer.
    /// </summary>
    private readonly FftFp64 _fft;

    /// <summary>
    /// Internal array for imaginary parts.
    /// </summary>
    private readonly double[] _im;

    /// <summary>
    /// Constructs Hartley transformer. Transform <paramref name="size"/> must be a power of 2.
    /// </summary>
    /// <param name="size">Size of Hartley transform</param>
    public HartleyTransformFp64(int size)
    {
        Size = size;
        _fft = new FftFp64(size);
        _im = new double[size];
    }

    /// <summary>
    /// Does Fast Hartley Transform in-place.
    /// </summary>
    /// <param name="re">Input/output data</param>
    public void Direct(double[] re) => Direct(re, (ComputingContext?)null);

    /// <summary>In-place Fast Hartley Transform. A null context resolves to the ambient scope, then the default.</summary>
    public void Direct(double[] re, ComputingContext? context = null)
    {
        Array.Clear(_im, 0, _im.Length);

        _fft.Direct(re, _im, context);

        int n = re.Length;
        if (ComputingContextExecution.UseParallelIndexed(context, n, 1))
        {
            ComputingContextExecution.ForEach(context, 0, n, i => re[i] -= _im[i]);
            return;
        }

        var mode = ComputingContextExecution.ResolveKernelMode(context, n, true);
        if (mode != CpuExecutionMode.Normal)
        {
            int width = System.Numerics.Vector<double>.Count;
            int i = 0;
            for (; i + width <= n; i += width)
                (new System.Numerics.Vector<double>(re, i) - new System.Numerics.Vector<double>(_im, i)).CopyTo(re, i);
            for (; i < n; i++)
                re[i] -= _im[i];
            return;
        }

        for (var i = 0; i < n; i++)
            re[i] -= _im[i];
    }

    /// <summary>
    /// Does inverse Hartley transform in-place.
    /// </summary>
    /// <param name="re">Input/output data</param>
    public void Inverse(double[] re) => Direct(re);

    /// <summary>
    /// Computes the forward Hartley transform in place. The unnormalized transform is its own inverse.
    /// </summary>
    /// <param name="re">Samples that are replaced by the transform.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void Inverse(double[] re, ComputingContext? context = null) => Direct(re, context);

    /// <summary>
    /// Does normalized Inverse Fast Hartley transform in-place.
    /// </summary>
    /// <param name="re">Input/output data</param>
    public void InverseNorm(double[] re) => InverseNorm(re, (ComputingContext?)null);

    /// <summary>
    /// Computes the forward Hartley transform in place and then divides every sample by Size.
    /// </summary>
    /// <param name="re">Samples that are replaced by the scaled inverse.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void InverseNorm(double[] re, ComputingContext? context = null)
    {
        Direct(re, context);

        int n = re.Length;
        if (ComputingContextExecution.UseParallelIndexed(context, n, 1))
        {
            ComputingContextExecution.ForEach(context, 0, n, i => re[i] /= Size);
            return;
        }

        var mode = ComputingContextExecution.ResolveKernelMode(context, n, true);
        if (mode != CpuExecutionMode.Normal)
        {
            int width = System.Numerics.Vector<double>.Count;
            var denom = new System.Numerics.Vector<double>(Size);
            int i = 0;
            for (; i + width <= n; i += width)
                (new System.Numerics.Vector<double>(re, i) / denom).CopyTo(re, i);
            for (; i < n; i++)
                re[i] /= Size;
            return;
        }

        for (var i = 0; i < n; i++)
            re[i] /= Size;
    }

    /// <summary>
    /// Does Fast Hartley Transform.
    /// </summary>
    /// <param name="input">Input data</param>
    /// <param name="output">Output data</param>
    public void Direct(double[] input, double[] output)
        => Direct(input, output, null);

    /// <summary>
    /// Copies input into output and computes the forward Hartley transform in place.
    /// </summary>
    /// <param name="input">Input samples.</param>
    /// <param name="output">Destination, replaced by the transform.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void Direct(double[] input, double[] output, ComputingContext? context = null)
    {
        input.FastCopyTo(output, input.Length);
        Direct(output, context);
    }

    /// <summary>
    /// Does normalized Fast Hartley Transform. 
    /// Identical to <see cref="Direct(double[], double[])"/>.
    /// </summary>
    /// <param name="input">Input data</param>
    /// <param name="output">Output data</param>
    public void DirectNorm(double[] input, double[] output)
        => DirectNorm(input, output, null);

    /// <summary>
    /// Copies input into output and computes the forward Hartley transform. This normalized direct transform is not divided by Size.
    /// </summary>
    /// <param name="input">Input samples.</param>
    /// <param name="output">Destination, replaced by the unscaled transform.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void DirectNorm(double[] input, double[] output, ComputingContext? context = null)
    {
        input.FastCopyTo(output, input.Length);
        Direct(output, context);
    }

    /// <summary>
    /// Does Inverse Fast Hartley Transform.
    /// </summary>
    /// <param name="input">Input data</param>
    /// <param name="output">Output data</param>
    public void Inverse(double[] input, double[] output)
        => Inverse(input, output, null);

    /// <summary>
    /// Copies input into output and computes the inverse Hartley transform, which is the forward transform.
    /// </summary>
    /// <param name="input">Input samples.</param>
    /// <param name="output">Destination, replaced by the transform.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void Inverse(double[] input, double[] output, ComputingContext? context = null)
    {
        input.FastCopyTo(output, input.Length);
        Inverse(output, context);
    }

    /// <summary>
    /// Does normalized Inverse Fast Hartley Transform.
    /// </summary>
    /// <param name="input">Input data</param>
    /// <param name="output">Output data</param>
    public void InverseNorm(double[] input, double[] output)
        => InverseNorm(input, output, null);

    /// <summary>
    /// Copies input into output, computes the Hartley transform, and divides every sample by Size.
    /// </summary>
    /// <param name="input">Input samples.</param>
    /// <param name="output">Destination, replaced by the scaled inverse.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void InverseNorm(double[] input, double[] output, ComputingContext? context = null)
    {
        input.FastCopyTo(output, input.Length);
        InverseNorm(output, context);
    }
}
