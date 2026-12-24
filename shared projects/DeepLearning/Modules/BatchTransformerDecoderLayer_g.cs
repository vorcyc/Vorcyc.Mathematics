namespace Vorcyc.Mathematics.DeepLearning.Modules;

using System.Numerics;
using Vorcyc.Mathematics.DeepLearning;

/// <summary>
/// Pre-norm Transformer decoder block: masked self-attention, cross-attention against <see cref="Memory"/>, then a position-wise feed-forward residual.
/// </summary>
public sealed class BatchTransformerDecoderLayer<T> : BatchLayerBase<T>, IBatchCompositeLayer<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    readonly BatchLayerNormLayer<T> _selfNorm;
    readonly BatchMultiHeadAttentionLayer<T> _selfAttention;
    readonly BatchLayerNormLayer<T> _crossNorm;
    readonly BatchMultiHeadAttentionLayer<T> _crossAttention;
    readonly BatchLayerNormLayer<T> _feedForwardNorm;
    readonly BatchFullyConnectedLayer<T> _expand;
    readonly BatchReLUActivation<T> _activation;
    readonly BatchFullyConnectedLayer<T> _project;

    /// <summary>
    /// Creates a pre-norm decoder block with masked self-attention, cross-attention, and a position-wise feed-forward network.
    /// </summary>
    /// <param name="modelSize">The channel count. It must be divisible by the head count.</param>
    /// <param name="headCount">The number of attention heads.</param>
    /// <param name="feedForwardSize">The hidden width of the feed-forward network.</param>
    /// <param name="causalMask">Whether self-attention hides future width positions. The default is false. Cross-attention is not causally masked.</param>
    /// <param name="name">The optional layer name.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a size is not positive or the model size is not divisible by the head count.</exception>
    public BatchTransformerDecoderLayer(int modelSize, int headCount, int feedForwardSize, bool causalMask = false, string? name = null)
        : base(name)
    {
        if (modelSize <= 0 || headCount <= 0 || feedForwardSize <= 0 || modelSize % headCount != 0)
            throw new ArgumentOutOfRangeException(nameof(modelSize));
        ModelSize = modelSize;
        HeadCount = headCount;
        FeedForwardSize = feedForwardSize;
        CausalMask = causalMask;
        _selfNorm = new BatchLayerNormLayer<T>(modelSize, $"{Name}.norm1");
        _selfAttention = new BatchMultiHeadAttentionLayer<T>(modelSize, headCount, causalMask, $"{Name}.self");
        _crossNorm = new BatchLayerNormLayer<T>(modelSize, $"{Name}.norm2");
        _crossAttention = new BatchMultiHeadAttentionLayer<T>(modelSize, headCount, causalMask: false, $"{Name}.cross");
        _feedForwardNorm = new BatchLayerNormLayer<T>(modelSize, $"{Name}.norm3");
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
    /// <summary>Gets whether self-attention hides future width positions.</summary>
    public bool CausalMask { get; }

    /// <summary>Encoder memory. Queries come from the decoder state and keys and values come from this tensor.</summary>
    public BatchTensor<T>? Memory { get; set; }

    /// <summary>Gets the nested normalization, attention, activation, and fully connected layers in forward order.</summary>
    public IReadOnlyList<IBatchLayer<T>> Children
        => [_selfNorm, _selfAttention, _crossNorm, _crossAttention, _feedForwardNorm, _expand, _activation, _project];

    /// <summary>Gets the trainable parameters of the nested normalization, attention, and fully connected layers.</summary>
    public override IReadOnlyList<Parameter<T>> Parameters
    {
        get
        {
            var list = new List<Parameter<T>>();
            list.AddRange(_selfNorm.Parameters);
            list.AddRange(_selfAttention.Parameters);
            list.AddRange(_crossNorm.Parameters);
            list.AddRange(_crossAttention.Parameters);
            list.AddRange(_feedForwardNorm.Parameters);
            list.AddRange(_expand.Parameters);
            list.AddRange(_project.Parameters);
            return list;
        }
    }

    /// <summary>
    /// Returns the input shape when it has this layer's channel count.
    /// </summary>
    /// <param name="inputShape">The decoder input shape.</param>
    /// <returns>The same shape.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count is not the model size.</exception>
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != ModelSize)
            throw new ArgumentException($"Expected {ModelSize} input channels, got {inputShape.Channels}.");
        return inputShape;
    }

    /// <summary>
    /// Runs masked self-attention, cross-attention against <see cref="Memory"/>, and the feed-forward block, each with a residual connection.
    /// </summary>
    /// <param name="input">The decoder state. Width is the query length.</param>
    /// <param name="training">Whether the nested layers should use their training behavior.</param>
    /// <returns>The decoder output.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count is not the model size.</exception>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="Memory"/> has not been assigned.</exception>
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        GetOutputShape(input.Shape);
        if (Memory == null)
            throw new InvalidOperationException("The decoder requires encoder memory.");
        _selfAttention.Memory = null;
        var selfNormalized = _selfNorm.Forward(input, training);
        var selfOutput = _selfAttention.Forward(selfNormalized, training);
        var afterSelf = Add(input, selfOutput);
        _crossAttention.Memory = Memory;
        var crossNormalized = _crossNorm.Forward(afterSelf, training);
        var crossOutput = _crossAttention.Forward(crossNormalized, training);
        var afterCross = Add(afterSelf, crossOutput);
        var hidden = _activation.Forward(_expand.Forward(_feedForwardNorm.Forward(afterCross, training), training), training);
        var output = Add(afterCross, _project.Forward(hidden, training));
        CacheForward(input, output);
        return output;
    }

    /// <summary>
    /// Backpropagates through the feed-forward block, cross-attention, and self-attention, including the residual paths.
    /// </summary>
    /// <param name="gradOutput">The gradient with respect to the decoder output.</param>
    /// <returns>The gradient with respect to the decoder input.</returns>
    /// <exception cref="InvalidOperationException">Thrown when forward has not been called.</exception>
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var gradHidden = _project.Backward(gradOutput);
        var gradExpanded = _expand.Backward(_activation.Backward(gradHidden));
        var gradAfterCross = _feedForwardNorm.Backward(gradExpanded);
        AddInto(gradAfterCross, gradOutput);
        var gradCross = _crossAttention.Backward(gradAfterCross);
        var gradMiddle = _crossNorm.Backward(gradCross);
        AddInto(gradMiddle, gradAfterCross);
        var gradSelf = _selfAttention.Backward(gradMiddle);
        var gradInput = _selfNorm.Backward(gradSelf);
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

    static void AddInto(BatchTensor<T> target, BatchTensor<T> source)
    {
        for (int i = 0; i < target.Values.Length; i++)
            target.Values[i] += source.Values[i];
    }
}
