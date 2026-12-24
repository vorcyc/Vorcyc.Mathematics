namespace Vorcyc.Mathematics.DeepLearning.Serialization;

using System.Numerics;
using Vorcyc.Mathematics.DeepLearning;
using Vorcyc.Mathematics.DeepLearning.Modules;

/// <summary>
/// Describes layer hyper-parameters for architecture-aware serialization.
/// </summary>
/// <param name="TypeId">Stable layer type identifier.</param>
/// <param name="Name">Layer name.</param>
/// <param name="IntParameters">Integer hyper-parameters.</param>
/// <param name="DoubleParameters">Floating hyper-parameters.</param>
public readonly record struct LayerDescriptor(
    string TypeId,
    string Name,
    int[] IntParameters,
    double[] DoubleParameters);

/// <summary>
/// Maps trainable layers to architecture descriptors.
/// </summary>
public static class ModelArchitectureCatalog
{
    /// <summary>
    /// Describes each layer of a legacy sequential model.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="model">The model to describe.</param>
    /// <returns>One descriptor per layer, in execution order.</returns>
    public static IReadOnlyList<LayerDescriptor> Describe<T>(Sequential<T> model)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
        => DescribeSequentialLayers(model.Layers);

    /// <summary>
    /// Describes each layer of a batch sequential model.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="model">The model to describe.</param>
    /// <returns>One descriptor per layer, in execution order.</returns>
    public static IReadOnlyList<LayerDescriptor> Describe<T>(BatchSequential<T> model)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
        => DescribeBatchLayers(model.Layers);

    /// <summary>
    /// Describes the backbone layers with a backbone name prefix, then the head layers with a head name prefix.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="model">The model to describe.</param>
    /// <returns>The combined descriptor list.</returns>
    public static IReadOnlyList<LayerDescriptor> Describe<T>(CnnMlpModel<T> model)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
    {
        var list = new List<LayerDescriptor>();
        foreach (var layer in DescribeBatchLayers(model.Backbone.Layers))
        {
            list.Add(layer with { Name = $"backbone.{layer.Name}" });
        }

        foreach (var layer in DescribeSequentialLayers(model.Head.Layers))
        {
            list.Add(layer with { Name = $"head.{layer.Name}" });
        }

        return list;
    }

    /// <summary>
    /// Throws when the sequential model does not reproduce the expected layer count, type, name, and parameters.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="expected">The architecture that the model must match.</param>
    /// <param name="model">The model to check.</param>
    /// <exception cref="InvalidDataException">Thrown when the layer count, identity, or parameters differ.</exception>
    public static void VerifyMatches<T>(IReadOnlyList<LayerDescriptor> expected, Sequential<T> model)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
        => Verify(expected, DescribeSequentialLayers(model.Layers));

    /// <summary>
    /// Throws when the batch sequential model does not reproduce the expected layer count, type, name, and parameters.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="expected">The architecture that the model must match.</param>
    /// <param name="model">The model to check.</param>
    /// <exception cref="InvalidDataException">Thrown when the layer count, identity, or parameters differ.</exception>
    public static void VerifyMatches<T>(IReadOnlyList<LayerDescriptor> expected, BatchSequential<T> model)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
        => Verify(expected, DescribeBatchLayers(model.Layers));

    /// <summary>
    /// Throws when the described backbone and head do not reproduce the expected layer count, type, name, and parameters.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="expected">The architecture that the model must match, including backbone and head prefixes.</param>
    /// <param name="model">The model to check.</param>
    /// <exception cref="InvalidDataException">Thrown when the layer count, identity, or parameters differ.</exception>
    public static void VerifyMatches<T>(IReadOnlyList<LayerDescriptor> expected, CnnMlpModel<T> model)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
        => Verify(expected, Describe(model));

    private static List<LayerDescriptor> DescribeBatchLayers<T>(IReadOnlyList<IBatchLayer<T>> layers)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
    {
        var list = new List<LayerDescriptor>(layers.Count);
        foreach (var layer in layers)
        {
            list.Add(DescribeBatchLayer(layer));
        }

        return list;
    }

    private static List<LayerDescriptor> DescribeSequentialLayers<T>(IReadOnlyList<ILayer<T>> layers)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
    {
        var list = new List<LayerDescriptor>(layers.Count);
        foreach (var layer in layers)
        {
            list.Add(DescribeSequentialLayer(layer));
        }

        return list;
    }

    private static LayerDescriptor DescribeBatchLayer<T>(IBatchLayer<T> layer)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
    {
        return layer switch
        {
            BatchConvolution1DLayer<T> conv1 => new(
                "BatchConv1D",
                layer.Name,
                [conv1.InputChannels, conv1.OutputChannels, conv1.KernelSize, conv1.Stride, conv1.Dilation],
                []),
            BatchConvolution2DLayer<T> c => new(
                "BatchConv2D",
                layer.Name,
                [c.InnerLayer.InputChannels, c.InnerLayer.OutputChannels, c.InnerLayer.KernelSize, c.InnerLayer.Stride, c.InnerLayer.Dilation],
                []),
            BatchDepthwiseConvolution2DLayer<T> d => new(
                "BatchDepthwiseConv2D",
                layer.Name,
                [d.Channels, d.KernelSize, d.Stride, d.Dilation],
                []),
            BatchBatchNormLayer<T> b => new("BatchBatchNorm", layer.Name, [b.Channels], []),
            BatchLayerNormLayer<T> l => new("BatchLayerNorm", layer.Name, [l.Channels], []),
            BatchGroupNormLayer<T> group => new("BatchGroupNorm", layer.Name, [group.Channels, group.Groups], []),
            BatchInstanceNormLayer<T> instance => new("BatchInstanceNorm", layer.Name, [instance.Channels], []),
            BatchFullyConnectedLayer<T> f => new("BatchFC", layer.Name, [f.InputSize, f.OutputSize], []),
            BatchLstmLayer<T> lstm => new("BatchLSTM", layer.Name, [lstm.InputSize, lstm.HiddenSize], []),
            BatchRnnLayer<T> rnn => new("BatchRNN", layer.Name, [rnn.InputSize, rnn.HiddenSize], []),
            BatchTransformerEncoderLayer<T> encoder => new(
                "BatchTransformerEncoder",
                layer.Name,
                [encoder.ModelSize, encoder.HeadCount, encoder.FeedForwardSize, encoder.CausalMask ? 1 : 0],
                []),
            BatchTransformerDecoderLayer<T> decoder => new(
                "BatchTransformerDecoder",
                layer.Name,
                [decoder.ModelSize, decoder.HeadCount, decoder.FeedForwardSize, decoder.CausalMask ? 1 : 0],
                []),
            BatchPositionalEncodingLayer<T> => new("BatchPositionalEncoding", layer.Name, [], []),
            BatchGruLayer<T> gru => new("BatchGRU", layer.Name, [gru.InputSize, gru.HiddenSize], []),
            BatchEmbeddingLayer<T> embedding => new("BatchEmbedding", layer.Name, [embedding.VocabularySize, embedding.EmbeddingSize], []),
            BatchAttentionLayer<T> attention => new("BatchAttention", layer.Name, [attention.ModelSize], []),
            BatchBidirectionalLstmLayer<T> biLstm => new("BatchBidirectionalLSTM", layer.Name, [biLstm.InputSize, biLstm.HiddenSize], []),
            BatchBidirectionalGruLayer<T> biGru => new("BatchBidirectionalGRU", layer.Name, [biGru.InputSize, biGru.HiddenSize], []),
            BatchMultiHeadAttentionLayer<T> multiHead => new("BatchMultiHeadAttention", layer.Name, [multiHead.ModelSize, multiHead.HeadCount, multiHead.CausalMask ? 1 : 0], []),
            BatchDropoutLayer<T> drop => new("BatchDropout", layer.Name, [], [drop.DropRate]),
            BatchLeakyReLUActivation<T> leaky => new(
                "BatchLeakyReLU",
                layer.Name,
                [],
                [double.CreateTruncating(leaky.NegativeSlope)]),
            BatchFlattenLayer<T> => new("BatchFlatten", layer.Name, [], []),
            BatchGlobalAveragePool2DLayer<T> => new("BatchGlobalAvgPool2D", layer.Name, [], []),
            BatchAvgPool2DLayer<T> => new("BatchAvgPool2D", layer.Name, [], []),
            BatchUpsample2DLayer<T> => new("BatchUpsample2D", layer.Name, [], []),
            BatchReLUActivation<T> => new("BatchReLU", layer.Name, [], []),
            BatchSigmoidActivation<T> => new("BatchSigmoid", layer.Name, [], []),
            BatchTanhActivation<T> => new("BatchTanh", layer.Name, [], []),
            BatchSoftmaxLayer<T> => new("BatchSoftmax", layer.Name, [], []),
            BatchConcatenateLayer<T> => new("BatchConcatenate", layer.Name, [], []),
            BatchResidualBlockLayer<T> r => new("BatchResidualBlock", layer.Name, [r.InputChannels, r.OutputChannels, r.Stride, r.KernelSize], []),
            BatchSqueezeExciteLayer<T> s => new("BatchSE", layer.Name, [s.Channels, s.Reduction], []),
            BatchTransposedConvolution2DLayer<T> t => new(
                "BatchConv2DTranspose",
                layer.Name,
                [t.InputChannels, t.OutputChannels, t.KernelSize, t.Stride, t.Dilation],
                []),
            _ when layer.GetType().Name.StartsWith("BatchMaxPool2DLayer", StringComparison.Ordinal) => new("BatchMaxPool2D", layer.Name, [], []),
            _ => new(layer.GetType().Name, layer.Name, [], [])
        };
    }

    private static LayerDescriptor DescribeSequentialLayer<T>(ILayer<T> layer)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
    {
        return layer switch
        {
            FullyConnectedLayer<T> f => new("FC", layer.Name, [f.InputSize, f.OutputSize], []),
            BatchNormLayer<T> b => new("BatchNorm", layer.Name, [b.RunningMean.Depth], []),
            SigmoidActivation<T> => new("Sigmoid", layer.Name, [], []),
            ReLUActivation<T> => new("ReLU", layer.Name, [], []),
            SoftmaxLayer<T> => new("Softmax", layer.Name, [], []),
            _ => new(layer.GetType().Name, layer.Name, [], [])
        };
    }

    private static void Verify(IReadOnlyList<LayerDescriptor> expected, IReadOnlyList<LayerDescriptor> actual)
    {
        if (expected.Count != actual.Count)
        {
            throw new InvalidDataException($"Architecture layer count mismatch: expected {expected.Count}, got {actual.Count}.");
        }

        for (int i = 0; i < expected.Count; i++)
        {
            var e = expected[i];
            var a = actual[i];
            if (e.TypeId != a.TypeId || e.Name != a.Name)
            {
                throw new InvalidDataException($"Architecture mismatch at layer {i}: expected {e.TypeId}/{e.Name}, got {a.TypeId}/{a.Name}.");
            }

            if (!e.IntParameters.AsSpan().SequenceEqual(a.IntParameters))
            {
                throw new InvalidDataException($"Architecture int-parameter mismatch at layer {i} ({e.Name}).");
            }

            if (!e.DoubleParameters.AsSpan().SequenceEqual(a.DoubleParameters))
            {
                throw new InvalidDataException($"Architecture double-parameter mismatch at layer {i} ({e.Name}).");
            }
        }
    }
}
