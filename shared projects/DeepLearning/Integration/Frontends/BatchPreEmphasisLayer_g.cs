using System.Numerics;

namespace Vorcyc.Mathematics.DeepLearning.Integration.Frontends;

/// <summary>Differentiable pre-emphasis on waveform batches in <typeparamref name="T"/>.</summary>
public sealed class BatchPreEmphasisLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    readonly T _b0;
    readonly T _b1;

    /// <summary>Creates a pre-emphasis layer with coefficients [1, -coefficient].</summary>
    public BatchPreEmphasisLayer(double coefficient = 0.97, string? name = null) : base(name)
    {
        _b0 = T.One;
        _b1 = -T.CreateTruncating(coefficient);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<Parameter<T>> Parameters => [];

    /// <inheritdoc/>
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Height != 1 || inputShape.Width != 1)
            throw new ArgumentException("Expected waveform layout N×1×1×L.");
        return inputShape;
    }

    /// <inheritdoc/>
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        FrontendTensorOps.RequireWaveformLayout(input);
        var output = new BatchTensor<T>(input.Batch, 1, 1, input.Channels);
        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            int length = input.Channels;
            output[n, 0, 0, 0] = _b0 * input[n, 0, 0, 0];
            for (int i = 1; i < length; i++)
                output[n, 0, 0, i] = _b0 * input[n, 0, 0, i] + _b1 * input[n, 0, 0, i - 1];
        }, input.Channels);
        CacheForward(input, output);
        return output;
    }

    /// <inheritdoc/>
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var gradInput = new BatchTensor<T>(input.Batch, 1, 1, input.Channels);
        for (int n = 0; n < input.Batch; n++)
        {
            int length = input.Channels;
            gradInput[n, 0, 0, 0] = _b0 * gradOutput[n, 0, 0, 0];
            for (int i = 1; i < length; i++)
            {
                gradInput[n, 0, 0, i] += _b0 * gradOutput[n, 0, 0, i];
                gradInput[n, 0, 0, i - 1] += _b1 * gradOutput[n, 0, 0, i];
            }
        }

        return gradInput;
    }
}
