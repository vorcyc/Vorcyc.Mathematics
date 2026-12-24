namespace Vorcyc.Mathematics.DeepLearning;

using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

/// <summary>Rank-5 tensor stored as N×D×H×W×C.</summary>
public sealed class VolumeTensor<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    /// <summary>
    /// Creates a zero-filled rank-5 tensor in N, D, H, W, C order.
    /// </summary>
    /// <param name="batch">The batch size.</param>
    /// <param name="depth">The depth.</param>
    /// <param name="height">The height.</param>
    /// <param name="width">The width.</param>
    /// <param name="channels">The channel count.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when any dimension is less than 1.</exception>
    public VolumeTensor(int batch, int depth, int height, int width, int channels)
    {
        if (batch < 1 || depth < 1 || height < 1 || width < 1 || channels < 1)
            throw new ArgumentOutOfRangeException(nameof(batch));
        Batch = batch;
        Depth = depth;
        Height = height;
        Width = width;
        Channels = channels;
        Values = new T[batch * depth * height * width * channels];
    }

    /// <summary>Gets the batch size.</summary>
    public int Batch { get; }
    /// <summary>Gets the depth.</summary>
    public int Depth { get; }
    /// <summary>Gets the height.</summary>
    public int Height { get; }
    /// <summary>Gets the width.</summary>
    public int Width { get; }
    /// <summary>Gets the channel count.</summary>
    public int Channels { get; }
    /// <summary>Gets the contiguous elements in N, D, H, W, C order.</summary>
    public T[] Values { get; }

    /// <summary>
    /// Gets or sets the element at the given batch, depth, height, width, and channel indexes.
    /// </summary>
    /// <param name="n">The batch index.</param>
    /// <param name="d">The depth index.</param>
    /// <param name="h">The height index.</param>
    /// <param name="w">The width index.</param>
    /// <param name="c">The channel index.</param>
    /// <exception cref="IndexOutOfRangeException">Thrown when an index is outside the tensor.</exception>
    public T this[int n, int d, int h, int w, int c]
    {
        get => Values[Index(n, d, h, w, c)];
        set => Values[Index(n, d, h, w, c)] = value;
    }

    int Index(int n, int d, int h, int w, int c)
        => ((((n * Depth + d) * Height + h) * Width + w) * Channels) + c;
}

/// <summary>
/// Valid cubic convolution on <see cref="VolumeTensor{T}"/>. This layer is not an <c>IBatchLayer</c> and does not enter <c>BatchSequential</c>.
/// </summary>
public sealed class VolumeConvolution3DLayer<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    readonly Parameter<T> _weight;
    readonly Parameter<T> _bias;

    /// <summary>
    /// Creates a valid cubic convolution. Weights are drawn uniformly from -0.1 to 0.1 and biases start at zero.
    /// </summary>
    /// <param name="inputChannels">The number of input channels.</param>
    /// <param name="outputChannels">The number of output channels.</param>
    /// <param name="kernelSize">The cube edge length.</param>
    /// <param name="stride">The step along depth, height, and width. The default is 1.</param>
    /// <param name="name">The optional layer name. The default is volume-conv3d.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when any size or the stride is not positive.</exception>
    public VolumeConvolution3DLayer(int inputChannels, int outputChannels, int kernelSize, int stride = 1, string? name = null)
    {
        if (inputChannels <= 0 || outputChannels <= 0 || kernelSize <= 0 || stride <= 0)
            throw new ArgumentOutOfRangeException(nameof(inputChannels));
        InputChannels = inputChannels;
        OutputChannels = outputChannels;
        KernelSize = kernelSize;
        Stride = stride;
        Name = name ?? "volume-conv3d";
        int volume = kernelSize * kernelSize * kernelSize;
        _weight = new Parameter<T>(new Tensor<T>(volume, outputChannels, inputChannels), $"{Name}.weight");
        _bias = new Parameter<T>(new Tensor<T>(1, 1, outputChannels), $"{Name}.bias");
        TensorUtilities.FillUniformRandom(_weight.Value, T.CreateTruncating(0.1));
        _bias.Value.Fill(T.Zero);
    }

    /// <summary>Gets the layer name.</summary>
    public string Name { get; }
    /// <summary>Gets the number of input channels.</summary>
    public int InputChannels { get; }
    /// <summary>Gets the number of output channels.</summary>
    public int OutputChannels { get; }
    /// <summary>Gets the cube edge length.</summary>
    public int KernelSize { get; }
    /// <summary>Gets the step along depth, height, and width.</summary>
    public int Stride { get; }
    /// <summary>Gets the kernel weights and the bias.</summary>
    public IReadOnlyList<Parameter<T>> Parameters => [_weight, _bias];

    /// <summary>
    /// Returns the valid-convolution size along depth, height, and width.
    /// </summary>
    /// <param name="depth">The input depth.</param>
    /// <param name="height">The input height.</param>
    /// <param name="width">The input width.</param>
    /// <returns>The output depth, height, and width.</returns>
    /// <exception cref="ArgumentException">Thrown when any axis is shorter than the valid kernel.</exception>
    public (int Depth, int Height, int Width) GetOutputSize(int depth, int height, int width)
    {
        int outDepth = Valid(depth);
        int outHeight = Valid(height);
        int outWidth = Valid(width);
        if (outDepth < 1 || outHeight < 1 || outWidth < 1)
            throw new ArgumentException("The volume is shorter than the valid convolution kernel.");
        return (outDepth, outHeight, outWidth);
    }

    /// <summary>
    /// Applies the valid cubic convolution to every batch item.
    /// </summary>
    /// <param name="input">The input volume.</param>
    /// <returns>The convolved volume.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count does not match this layer, or when a spatial axis is shorter than the valid kernel.</exception>
    public VolumeTensor<T> Forward(VolumeTensor<T> input)
    {
        if (input.Channels != InputChannels)
            throw new ArgumentException($"Expected {InputChannels} input channels, got {input.Channels}.");
        var size = GetOutputSize(input.Depth, input.Height, input.Width);
        var output = new VolumeTensor<T>(input.Batch, size.Depth, size.Height, size.Width, OutputChannels);
        int kernel = KernelSize;
        int stride = Stride;
        for (int n = 0; n < input.Batch; n++)
        {
            for (int z = 0; z < size.Depth; z++)
            {
                for (int y = 0; y < size.Height; y++)
                {
                    for (int x = 0; x < size.Width; x++)
                    {
                        int originZ = z * stride;
                        int originY = y * stride;
                        int originX = x * stride;
                        for (int channel = 0; channel < OutputChannels; channel++)
                        {
                            T sum = _bias.Value[0, 0, channel];
                            for (int dz = 0; dz < kernel; dz++)
                                for (int dy = 0; dy < kernel; dy++)
                                    for (int dx = 0; dx < kernel; dx++)
                                    {
                                        int tap = (dz * kernel + dy) * kernel + dx;
                                        for (int feature = 0; feature < InputChannels; feature++)
                                            sum += input[n, originZ + dz, originY + dy, originX + dx, feature] * _weight.Value[tap, channel, feature];
                                    }
                            output[n, z, y, x, channel] = sum;
                        }
                    }
                }
            }
        }

        return output;
    }

    int Valid(int length) => (length - KernelSize) / Stride + 1;
}
