using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Transforms.Base;

using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms;

/// <summary>
/// Represents Fast Mellin Transform.
/// </summary>
public class MellinTransformFp32 : IComplexTransformFp32
{
    /// <summary>
    /// Gets the size of input data for Mellin transform.
    /// </summary>
    public int InputSize { get; private set; }

    /// <summary>
    /// Gets the size of Mellin transform.
    /// </summary>
    public int Size { get; private set; }

    /// <summary>
    /// Beta coefficient (0.5 by default, which corresponds to Scale transform).
    /// </summary>
    private readonly float _beta;

    /// <summary>
    /// Time points on linear scale.
    /// </summary>
    private readonly float[] _linScale;

    /// <summary>
    /// Time points on exponential scale.
    /// </summary>
    private readonly float[] _expScale;

    /// <summary>
    /// FFT transformer.
    /// </summary>
    private readonly RealFftFp32 _fft;

    /// <summary>
    /// Constructs Mellin transformer. 
    /// Parameter <paramref name="size"/> must be a power of 2.
    /// </summary>
    /// <param name="inputSize">Expected size of input data</param>
    /// <param name="size">Size of output data</param>
    /// <param name="beta">Beta coefficient (0.5 by default, which corresponds to Scale transform)</param>
    public MellinTransformFp32(int inputSize, int size, float beta = 0.5f)
    {
        Guard.AgainstNotPowerOfTwo(size, "Output size of Mellin Transform");

        InputSize = inputSize;
        Size = size;

        _beta = beta;
        _fft = new RealFftFp32(size);

        _linScale = Enumerable.Range(0, inputSize)
                              .Select(i => (float)i / inputSize)
                              .ToArray();

        _expScale = new float[size];

        var cur = -MathF.Log(size);
        var step = -cur / size;

        for (var i = 0; i < _expScale.Length; i++, cur += step)
        {
            _expScale[i] = MathF.Exp(cur);
        }
    }

    /// <summary>
    /// Does Fast Mellin Transform.
    /// </summary>
    /// <param name="input">Input array of samples</param>
    /// <param name="outRe">Output array of real parts</param>
    /// <param name="outIm">Output array of imaginary parts</param>
    public void Direct(float[] input, float[] outRe, float[] outIm)
        => Direct(input, outRe, outIm, (ComputingContext?)null);

    /// <summary>
    /// Interpolates input from a linear scale to an exponential scale, multiplies by the exponential scale to the power beta, clears the imaginary part, and computes the FFT.
    /// </summary>
    /// <param name="input">Linear-scale samples.</param>
    /// <param name="outRe">Real part of the Mellin transform.</param>
    /// <param name="outIm">Imaginary part of the Mellin transform.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void Direct(float[] input, float[] outRe, float[] outIm, ComputingContext? context = null)
    {
        VMath.InterpolateLinear(_linScale, input, _expScale, outRe);

        ComputingContextExecution.ForEach(context, 0, outRe.Length, i =>
        {
            outRe[i] *= MathF.Pow(_expScale[i], _beta);
            outIm[i] = 0;
        }, 8);

        _fft.Direct(outRe, outRe, outIm, context);
    }

    /// <summary>
    /// Does normalized Fast Mellin Transform.
    /// </summary>
    /// <param name="input">Input array of samples</param>
    /// <param name="outRe">Output array of real parts</param>
    /// <param name="outIm">Output array of imaginary parts</param>
    public void DirectNorm(float[] input, float[] outRe, float[] outIm)
        => DirectNorm(input, outRe, outIm, (ComputingContext?)null);

    /// <summary>
    /// Computes the Mellin transform and then divides both parts by the square root of the output length.
    /// </summary>
    /// <param name="input">Linear-scale samples.</param>
    /// <param name="outRe">Real part of the normalized transform.</param>
    /// <param name="outIm">Imaginary part of the normalized transform.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void DirectNorm(float[] input, float[] outRe, float[] outIm, ComputingContext? context = null)
    {
        Direct(input, outRe, outIm, context);

        var norm = (1 / MathF.Sqrt(outRe.Length));

        ComputingContextExecution.ForEach(context, 0, outRe.Length, i =>
        {
            outRe[i] *= norm;
            outIm[i] *= norm;
        }, 2);
    }

    /// <summary>
    /// Does Fast Mellin Transform.
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void Direct(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
    {
        Direct(inRe, outRe, outIm);
    }

    /// <summary>
    /// Does normalized Fast Mellin Transform.
    /// </summary>
    /// <param name="inRe">Input data (real parts)</param>
    /// <param name="inIm">Input data (imaginary parts)</param>
    /// <param name="outRe">Output data (real parts)</param>
    /// <param name="outIm">Output data (imaginary parts)</param>
    public void DirectNorm(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
    {
        DirectNorm(inRe, outRe, outIm);
    }

    /// <summary>
    /// Inverts a fast Mellin transform back onto the linear grid of length <see cref="InputSize"/>.
    /// </summary>
    /// <param name="inRe">Spectrum real parts.</param>
    /// <param name="inIm">Spectrum imaginary parts.</param>
    /// <param name="outRe">Reconstructed real samples. The length must be <see cref="InputSize"/>.</param>
    /// <param name="outIm">Unused imaginary output. Cleared when the length matches.</param>
    public void Inverse(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
        => Inverse(inRe, inIm, outRe, outIm, normalized: false, context: null);

    /// <summary>
    /// Inverts a normalized fast Mellin transform.
    /// </summary>
    public void InverseNorm(float[] inRe, float[] inIm, float[] outRe, float[] outIm)
        => Inverse(inRe, inIm, outRe, outIm, normalized: true, context: null);

    /// <summary>
    /// Inverts a Mellin transform: inverse FFT, division by the exponential-scale weight, then interpolation back to a linear scale when outRe has InputSize samples.
    /// </summary>
    /// <param name="inRe">Real part of the spectrum. It is not modified.</param>
    /// <param name="inIm">Imaginary part of the spectrum. It is not modified.</param>
    /// <param name="outRe">Linear-scale reconstruction. Its length should be InputSize.</param>
    /// <param name="outIm">Unused imaginary destination. It is cleared when its length matches.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void Inverse(float[] inRe, float[] inIm, float[] outRe, float[] outIm, ComputingContext? context)
        => Inverse(inRe, inIm, outRe, outIm, normalized: false, context);

    /// <summary>
    /// Inverts a normalized Mellin transform. The spectrum is multiplied by the square root of Size before the inverse FFT.
    /// </summary>
    /// <param name="inRe">Real part of the normalized spectrum. It is not modified.</param>
    /// <param name="inIm">Imaginary part of the normalized spectrum. It is not modified.</param>
    /// <param name="outRe">Linear-scale reconstruction. Its length should be InputSize.</param>
    /// <param name="outIm">Unused imaginary destination. It is cleared when its length matches.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void InverseNorm(float[] inRe, float[] inIm, float[] outRe, float[] outIm, ComputingContext? context)
        => Inverse(inRe, inIm, outRe, outIm, normalized: true, context);

    void Inverse(float[] inRe, float[] inIm, float[] outRe, float[] outIm, bool normalized, ComputingContext? context)
    {
        var spectrumRe = (float[])inRe.Clone();
        var spectrumIm = (float[])inIm.Clone();
        if (normalized)
        {
            float gain = MathF.Sqrt(Size);
            for (int i = 0; i < spectrumRe.Length; i++)
            {
                spectrumRe[i] *= gain;
                spectrumIm[i] *= gain;
            }
        }

        var exponential = new float[Size];
        _fft.InverseNorm(spectrumRe, spectrumIm, exponential, context);
        for (int i = 0; i < Size; i++)
        {
            float weight = MathF.Pow(_expScale[i], _beta);
            exponential[i] = weight == 0f ? 0f : exponential[i] / weight;
        }

        if (outRe.Length == InputSize)
            VMath.InterpolateLinear(_expScale, exponential, _linScale, outRe);
        else
        {
            var linear = new float[InputSize];
            VMath.InterpolateLinear(_expScale, exponential, _linScale, linear);
            Array.Copy(linear, outRe, Math.Min(outRe.Length, linear.Length));
        }

        for (int i = 0; i < outIm.Length; i++)
            outIm[i] = 0f;
    }
}
