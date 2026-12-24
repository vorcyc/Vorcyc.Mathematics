namespace Vorcyc.Mathematics.DeepLearning.Modules;

using System.Numerics;
using Vorcyc.Mathematics.DeepLearning;
using Vorcyc.Mathematics.LinearAlgebra;

/// <summary>
/// Valid convolution along the width axis. Each height row is an independent sequence and channels are the features.
/// </summary>
public sealed class BatchConvolution1DLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    readonly Parameter<T> _weight;
    readonly Parameter<T> _bias;

    /// <summary>
    /// Creates a valid convolution along the width axis. Weights are drawn uniformly from -0.1 to 0.1 and biases start at zero.
    /// </summary>
    /// <param name="inputChannels">The number of input features.</param>
    /// <param name="outputChannels">The number of output features.</param>
    /// <param name="kernelSize">The number of taps along the width axis.</param>
    /// <param name="stride">The step between neighboring kernel placements. The default is 1.</param>
    /// <param name="dilation">The spacing between kernel taps. The default is 1.</param>
    /// <param name="name">The optional layer name.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when any size, stride, or dilation is not positive.</exception>
    public BatchConvolution1DLayer(int inputChannels, int outputChannels, int kernelSize, int stride = 1, int dilation = 1, string? name = null)
        : base(name)
    {
        if (inputChannels <= 0 || outputChannels <= 0 || kernelSize <= 0 || stride <= 0 || dilation <= 0)
            throw new ArgumentOutOfRangeException(nameof(inputChannels));
        InputChannels = inputChannels;
        OutputChannels = outputChannels;
        KernelSize = kernelSize;
        Stride = stride;
        Dilation = dilation;
        _weight = new Parameter<T>(new Tensor<T>(kernelSize, outputChannels, inputChannels), $"{Name}.weight");
        _bias = new Parameter<T>(new Tensor<T>(1, 1, outputChannels), $"{Name}.bias");
        TensorUtilities.FillUniformRandom(_weight.Value, T.CreateTruncating(0.1));
        _bias.Value.Fill(T.Zero);
    }

    /// <summary>Gets the number of input features.</summary>
    public int InputChannels { get; }
    /// <summary>Gets the number of output features.</summary>
    public int OutputChannels { get; }
    /// <summary>Gets the number of taps along the width axis.</summary>
    public int KernelSize { get; }
    /// <summary>Gets the step between neighboring kernel placements.</summary>
    public int Stride { get; }
    /// <summary>Gets the spacing between kernel taps.</summary>
    public int Dilation { get; }

    /// <summary>Gets the kernel weights and the bias.</summary>
    public override IReadOnlyList<Parameter<T>> Parameters => [_weight, _bias];

    /// <summary>
    /// Returns the valid-convolution shape. Height and batch size are unchanged, and the width shrinks by the dilated kernel.
    /// </summary>
    /// <param name="inputShape">The input shape.</param>
    /// <returns>The output shape.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count does not match this layer, or when the width is shorter than the valid kernel.</exception>
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != InputChannels)
            throw new ArgumentException($"Expected {InputChannels} input channels, got {inputShape.Channels}.");
        int width = OutputWidth(inputShape.Width);
        if (width < 1)
            throw new ArgumentException("The input width is shorter than the valid convolution kernel.");
        return new BatchShape(inputShape.Batch, inputShape.Height, width, OutputChannels);
    }

    /// <summary>
    /// Applies the valid width convolution independently to every batch item and height row, then caches the input and output.
    /// </summary>
    /// <param name="input">The input tensor, with features in the channel axis.</param>
    /// <param name="training">Accepted for the layer contract. This convolution does not change its result when the flag is false.</param>
    /// <returns>The convolved tensor.</returns>
    /// <exception cref="ArgumentException">Thrown when the input shape is not valid for this kernel.</exception>
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        var shape = GetOutputShape(input.Shape);
        var output = new BatchTensor<T>(shape.Batch, shape.Height, shape.Width, shape.Channels);
        int kernel = KernelSize;
        int stride = Stride;
        int dilation = Dilation;
        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            for (int y = 0; y < input.Height; y++)
            {
                for (int x = 0; x < shape.Width; x++)
                {
                    int origin = x * stride;
                    for (int channel = 0; channel < OutputChannels; channel++)
                    {
                        T sum = _bias.Value[0, 0, channel];
                        for (int tap = 0; tap < kernel; tap++)
                        {
                            int source = origin + tap * dilation;
                            for (int feature = 0; feature < InputChannels; feature++)
                                sum += input[n, y, source, feature] * _weight.Value[tap, channel, feature];
                        }

                        output[n, y, x, channel] = sum;
                    }
                }
            }
        }, workPerItem: (long)input.Height * shape.Width * OutputChannels * KernelSize * InputChannels);
        CacheForward(input, output);
        return output;
    }

    /// <summary>
    /// Accumulates weight and bias gradients for the cached forward pass and returns the input gradient.
    /// </summary>
    /// <param name="gradOutput">The gradient with respect to the convolution output.</param>
    /// <returns>The gradient with respect to the convolution input.</returns>
    /// <exception cref="InvalidOperationException">Thrown when forward has not been called.</exception>
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int kernel = KernelSize;
        int stride = Stride;
        int dilation = Dilation;
        for (int n = 0; n < input.Batch; n++)
        {
            for (int y = 0; y < input.Height; y++)
            {
                for (int x = 0; x < gradOutput.Width; x++)
                {
                    int origin = x * stride;
                    for (int channel = 0; channel < OutputChannels; channel++)
                    {
                        T grad = gradOutput[n, y, x, channel];
                        _bias.Gradient[0, 0, channel] += grad;
                        for (int tap = 0; tap < kernel; tap++)
                        {
                            int source = origin + tap * dilation;
                            for (int feature = 0; feature < InputChannels; feature++)
                            {
                                _weight.Gradient[tap, channel, feature] += grad * input[n, y, source, feature];
                                gradInput[n, y, source, feature] += grad * _weight.Value[tap, channel, feature];
                            }
                        }
                    }
                }
            }
        }

        return gradInput;
    }

    int OutputWidth(int width) => (width - Dilation * (KernelSize - 1) - 1) / Stride + 1;
}
