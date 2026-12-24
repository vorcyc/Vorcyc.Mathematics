namespace Vorcyc.Mathematics.DeepLearning.Modules;

using System.Numerics;
using Vorcyc.Mathematics.DeepLearning;

/// <summary>
/// Pre-norm Transformer encoder block: layer norm, multi-head self-attention, residual, then a position-wise feed-forward residual.
/// </summary>
public sealed class BatchTransformerEncoderLayer<T> : BatchLayerBase<T>, IBatchCompositeLayer<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    readonly BatchLayerNormLayer<T> _attentionNorm;
    readonly BatchMultiHeadAttentionLayer<T> _attention;
    readonly BatchLayerNormLayer<T> _feedForwardNorm;
    readonly BatchFullyConnectedLayer<T> _expand;
    readonly BatchReLUActivation<T> _activation;
    readonly BatchFullyConnectedLayer<T> _project;
    BatchTensor<T>? _firstResidual;

    /// <summary>
    /// Creates a pre-norm encoder block with multi-head self-attention and a position-wise feed-forward network.
    /// </summary>
    /// <param name="modelSize">The channel count. It must be divisible by the head count.</param>
    /// <param name="headCount">The number of attention heads.</param>
    /// <param name="feedForwardSize">The hidden width of the feed-forward network.</param>
    /// <param name="causalMask">Whether attention hides future width positions. The default is false.</param>
    /// <param name="name">The optional layer name.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a size is not positive or the model size is not divisible by the head count.</exception>
    public BatchTransformerEncoderLayer(int modelSize, int headCount, int feedForwardSize, bool causalMask = false, string? name = null)
        : base(name)
    {
        if (modelSize <= 0 || headCount <= 0 || feedForwardSize <= 0 || modelSize % headCount != 0)
            throw new ArgumentOutOfRangeException(nameof(modelSize));
        ModelSize = modelSize;
        HeadCount = headCount;
        FeedForwardSize = feedForwardSize;
        CausalMask = causalMask;
        _attentionNorm = new BatchLayerNormLayer<T>(modelSize, $"{Name}.norm1");
        _attention = new BatchMultiHeadAttentionLayer<T>(modelSize, headCount, causalMask, $"{Name}.attention");
        _feedForwardNorm = new BatchLayerNormLayer<T>(modelSize, $"{Name}.norm2");
        _expand = new BatchFullyConnectedLayer<T>(modelSize, feedForwardSize, $"{Name}.fc1");
        _activation = new BatchReLUActivation<T>($"{Name}.relu");
        _project = new BatchFullyConnectedLayer<T>(feedForwardSize, modelSize, $"{Name}.fc2");
    }

    /// <summary>Gets the channel count.</summary>
    public int ModelSize { get; }
    /// <summary>Gets the number of attention heads.</summary>
    public int HeadCount { get; }
    /// <summary>Gets the hidden width of the feed-forward network.</summary>
    public int FeedForwardSize { get; }
    /// <summary>Gets whether attention hides future width positions.</summary>
    public bool CausalMask { get; }

    /// <summary>Gets the nested normalization, attention, activation, and fully connected layers in forward order.</summary>
    public IReadOnlyList<IBatchLayer<T>> Children
        => [_attentionNorm, _attention, _feedForwardNorm, _expand, _activation, _project];

    /// <summary>Gets the trainable parameters of the nested normalization, attention, and fully connected layers.</summary>
    public override IReadOnlyList<Parameter<T>> Parameters
    {
        get
        {
            var list = new List<Parameter<T>>();
            list.AddRange(_attentionNorm.Parameters);
            list.AddRange(_attention.Parameters);
            list.AddRange(_feedForwardNorm.Parameters);
            list.AddRange(_expand.Parameters);
            list.AddRange(_project.Parameters);
            return list;
        }
    }

    /// <summary>
    /// Returns the input shape when it has this layer's channel count.
    /// </summary>
    /// <param name="inputShape">The input shape.</param>
    /// <returns>The same shape.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count is not the model size.</exception>
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != ModelSize)
            throw new ArgumentException($"Expected {ModelSize} input channels, got {inputShape.Channels}.");
        return inputShape;
    }

    /// <summary>
    /// Runs self-attention and the feed-forward block, each preceded by layer normalization and followed by a residual connection.
    /// </summary>
    /// <param name="input">The input sequences. Width is the position axis.</param>
    /// <param name="training">Whether the nested layers should use their training behavior.</param>
    /// <returns>The encoder output.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count is not the model size.</exception>
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        GetOutputShape(input.Shape);
        _firstResidual = input;
        var normalized = _attentionNorm.Forward(input, training);
        var attention = _attention.Forward(normalized, training);
        var middle = Add(input, attention);
        var hidden = _activation.Forward(_expand.Forward(_feedForwardNorm.Forward(middle, training), training), training);
        var output = Add(middle, _project.Forward(hidden, training));
        CacheForward(input, output);
        return output;
    }

    /// <summary>
    /// Backpropagates through the feed-forward block and self-attention, including the residual paths.
    /// </summary>
    /// <param name="gradOutput">The gradient with respect to the encoder output.</param>
    /// <returns>The gradient with respect to the encoder input.</returns>
    /// <exception cref="InvalidOperationException">Thrown when forward has not been called.</exception>
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var gradHidden = _project.Backward(gradOutput);
        var gradExpanded = _expand.Backward(_activation.Backward(gradHidden));
        var gradMiddle = _feedForwardNorm.Backward(gradExpanded);
        AddInto(gradMiddle, gradOutput);
        var gradAttention = _attention.Backward(gradMiddle);
        var gradNormalized = _attentionNorm.Backward(gradAttention);
        var gradInput = new BatchTensor<T>(_firstResidual!.Batch, _firstResidual.Height, _firstResidual.Width, _firstResidual.Channels);
        CopyInto(gradInput, gradNormalized);
        AddInto(gradInput, gradMiddle);
        return gradInput;
    }

    static BatchTensor<T> Add(BatchTensor<T> left, BatchTensor<T> right)
    {
        var output = new BatchTensor<T>(left.Batch, left.Height, left.Width, left.Channels);
        for (int i = 0; i < output.Values.Length; i++)
            output.Values[i] = left.Values[i] + right.Values[i];
        return output;
    }

    static void CopyInto(BatchTensor<T> target, BatchTensor<T> source)
    {
        source.Values.CopyTo(target.Values);
    }

    static void AddInto(BatchTensor<T> target, BatchTensor<T> source)
    {
        for (int i = 0; i < target.Values.Length; i++)
            target.Values[i] += source.Values[i];
    }
}

/// <summary>Adds fixed sinusoidal positional encoding along the width axis. Even channels use sine and odd channels use cosine.</summary>
public sealed class BatchPositionalEncodingLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    /// <summary>
    /// Creates a layer that adds fixed sinusoidal positional encoding along the width axis.
    /// </summary>
    /// <param name="name">The optional layer name.</param>
    public BatchPositionalEncodingLayer(string? name = null)
        : base(name)
    {
    }

    /// <summary>Gets an empty parameter list. Positional encoding has no trainable weights.</summary>
    public override IReadOnlyList<Parameter<T>> Parameters => [];

    /// <summary>
    /// Returns the input shape unchanged.
    /// </summary>
    /// <param name="inputShape">The input shape.</param>
    /// <returns>The same shape.</returns>
    public override BatchShape GetOutputShape(BatchShape inputShape) => inputShape;

    /// <summary>
    /// Adds a fixed sine or cosine offset to every element. Even channels use sine and odd channels use cosine of the width position.
    /// </summary>
    /// <param name="input">The input tensor. Width is the position axis.</param>
    /// <param name="training">Accepted for the layer contract. The encoding does not change when the flag is false.</param>
    /// <returns>The input plus the positional encoding.</returns>
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        var output = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        for (int n = 0; n < input.Batch; n++)
        {
            for (int y = 0; y < input.Height; y++)
            {
                for (int x = 0; x < input.Width; x++)
                {
                    for (int channel = 0; channel < input.Channels; channel++)
                        output[n, y, x, channel] = input[n, y, x, channel] + Encoding(x, channel, input.Channels);
                }
            }
        }

        CacheForward(input, output);
        return output;
    }

    /// <summary>
    /// Returns a copy of the output gradient. The positional encoding has no parameters.
    /// </summary>
    /// <param name="gradOutput">The gradient with respect to the encoded output.</param>
    /// <returns>The same gradient values, stored in a new tensor.</returns>
    /// <exception cref="InvalidOperationException">Thrown when forward has not been called.</exception>
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var gradInput = new BatchTensor<T>(gradOutput.Batch, gradOutput.Height, gradOutput.Width, gradOutput.Channels);
        gradOutput.Values.CopyTo(gradInput.Values);
        return gradInput;
    }

    static T Encoding(int position, int channel, int channels)
    {
        int pair = channel / 2;
        double divisor = Math.Pow(10000, 2.0 * pair / channels);
        double angle = position / divisor;
        double value = channel % 2 == 0 ? Math.Sin(angle) : Math.Cos(angle);
        return T.CreateTruncating(value);
    }
}
