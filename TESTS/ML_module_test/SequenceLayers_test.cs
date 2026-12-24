using Vorcyc.Mathematics.DeepLearning;
using Vorcyc.Mathematics.DeepLearning.Modules;
using Vorcyc.Mathematics.DeepLearning.Serialization;
using Vorcyc.Mathematics.MachineLearning.Clustering;

namespace ML_module_test;

internal static class SequenceLayers_test
{
    public static void Go()
    {
        var convolution = new BatchConvolution1DLayer<double>(2, 1, 3, 1, 1);
        var shape = convolution.GetOutputShape(new BatchShape(1, 1, 5, 2));
        if (shape.Width != 3)
            throw new InvalidOperationException($"conv1d width {shape.Width}");
        var weight = convolution.Parameters[0].Value;
        var bias = convolution.Parameters[1].Value;
        bias.Fill(0);
        for (int tap = 0; tap < 3; tap++)
            for (int feature = 0; feature < 2; feature++)
                weight[tap, 0, feature] = 1;
        var input = new BatchTensor<double>(1, 1, 5, 2);
        input.Values.Fill(1);
        var convOutput = convolution.Forward(input, training: false);
        if (Math.Abs(convOutput[0, 0, 0, 0] - 6) > 1e-9 || Math.Abs(convOutput[0, 0, 2, 0] - 6) > 1e-9)
            throw new InvalidOperationException($"conv1d value {convOutput[0, 0, 0, 0]}");

        var recurrent = new BatchRnnLayer<double>(1, 1);
        recurrent.Parameters[0].Value.Fill(1);
        recurrent.Parameters[1].Value.Fill(1);
        recurrent.Parameters[2].Value.Fill(0);
        var series = new BatchTensor<double>(1, 1, 2, 1);
        series[0, 0, 0, 0] = 1;
        series[0, 0, 1, 0] = 0;
        var recurrentOutput = recurrent.Forward(series, training: false);
        double expected = Math.Tanh(Math.Tanh(1));
        if (Math.Abs(recurrentOutput[0, 0, 1, 0] - expected) > 1e-9)
            throw new InvalidOperationException($"rnn {recurrentOutput[0, 0, 1, 0]}");

        var encoder = new BatchTransformerEncoderLayer<double>(4, 2, 8, causalMask: true);
        var tokens = new BatchTensor<double>(1, 1, 3, 4);
        for (int time = 0; time < 3; time++)
            for (int channel = 0; channel < 4; channel++)
                tokens[0, 0, time, channel] = 0.1 * (time + 1) + 0.01 * channel;
        var encoded = encoder.Forward(tokens, training: false);
        if (encoded.Width != 3 || encoded.Channels != 4)
            throw new InvalidOperationException("encoder shape");
        double current = encoded[0, 0, 0, 0];
        tokens[0, 0, 2, 0] += 1;
        var changed = encoder.Forward(tokens, training: false);
        if (Math.Abs(changed[0, 0, 0, 0] - current) > 1e-9)
            throw new InvalidOperationException("causal encoder");

        var positions = new BatchPositionalEncodingLayer<double>();
        var zeros = new BatchTensor<double>(1, 1, 2, 4);
        var encodedPositions = positions.Forward(zeros, training: false);
        if (Math.Abs(encodedPositions[0, 0, 0, 0]) > 1e-12 || Math.Abs(encodedPositions[0, 0, 0, 1] - 1) > 1e-12
            || Math.Abs(encodedPositions[0, 0, 0, 2]) > 1e-12 || Math.Abs(encodedPositions[0, 0, 0, 3] - 1) > 1e-12)
            throw new InvalidOperationException("positional encoding");

        var descriptor = ModelArchitectureCatalog.Describe(new BatchSequential<double>([convolution, recurrent, encoder, positions]));
        if (descriptor[0].TypeId != "BatchConv1D" || descriptor[1].TypeId != "BatchRNN"
            || descriptor[2].TypeId != "BatchTransformerEncoder" || descriptor[3].TypeId != "BatchPositionalEncoding")
            throw new InvalidOperationException("layer catalog");

        var group = new BatchGroupNormLayer<double>(4, 2);
        var instance = new BatchInstanceNormLayer<double>(4);
        var constant = new BatchTensor<double>(1, 2, 2, 4);
        constant.Values.Fill(3);
        var grouped = group.Forward(constant, training: false);
        var instanced = instance.Forward(constant, training: false);
        if (!NearZero(grouped.Values) || !NearZero(instanced.Values))
            throw new InvalidOperationException("normalization");

        var decoder = new BatchTransformerDecoderLayer<double>(4, 2, 8, causalMask: true);
        var memory = new BatchTensor<double>(1, 1, 2, 4);
        for (int time = 0; time < 2; time++)
            for (int channel = 0; channel < 4; channel++)
                memory[0, 0, time, channel] = 0.05 * (time + 1) + 0.02 * channel;
        decoder.Memory = memory;
        var decoded = decoder.Forward(tokens, training: false);
        if (decoded.Width != 3 || decoded.Channels != 4)
            throw new InvalidOperationException("decoder shape");
        double decodedNow = decoded[0, 0, 0, 0];
        tokens[0, 0, 2, 1] += 1;
        var futureChanged = decoder.Forward(tokens, training: false);
        if (Math.Abs(futureChanged[0, 0, 0, 0] - decodedNow) > 1e-9)
            throw new InvalidOperationException("causal decoder");
        memory[0, 0, 0, 0] += 1;
        var memoryChanged = decoder.Forward(tokens, training: false);
        if (Math.Abs(memoryChanged[0, 0, 0, 0] - futureChanged[0, 0, 0, 0]) < 1e-8)
            throw new InvalidOperationException("decoder memory");

        var volumeLayer = new VolumeConvolution3DLayer<double>(1, 1, 2);
        var volumeSize = volumeLayer.GetOutputSize(4, 5, 6);
        if (volumeSize.Depth != 3 || volumeSize.Height != 4 || volumeSize.Width != 5)
            throw new InvalidOperationException("conv3d shape");
        volumeLayer.Parameters[0].Value.Fill(1);
        volumeLayer.Parameters[1].Value.Fill(0);
        var volume = new VolumeTensor<double>(1, 4, 5, 6, 1);
        Array.Fill(volume.Values, 1.0);
        var volumeOutput = volumeLayer.Forward(volume);
        if (Math.Abs(volumeOutput[0, 0, 0, 0, 0] - 8) > 1e-9)
            throw new InvalidOperationException($"conv3d {volumeOutput[0, 0, 0, 0, 0]}");

        double[][] samples =
        [
            [0, 0, 0], [0.1, 0, 0], [0, 0.1, 0],
            [5, 5, 5], [5.1, 5, 5], [5, 5.1, 5],
            [2, 2, 8]
        ];
        var labels = new DBSCAN<double>(samples, 0.5, 2).ClusterLabels();
        if (labels[6] != -1 || labels[0] != labels[1] || labels[1] != labels[2] || labels[3] != labels[4] || labels[4] != labels[5]
            || labels[0] == labels[3] || labels[0] < 0)
            throw new InvalidOperationException($"dbscan {string.Join(",", labels)}");

        double[][] blobs =
        [
            [0, 0, 0], [5, 5, 5],
            [0.1, 0, 0], [5.1, 5, 5],
            [0, 0.1, 0], [5, 5.1, 5]
        ];
        var shifted = new MeanShift<double>(blobs, 0.5).ClusterLabels();
        if (shifted[0] != shifted[2] || shifted[2] != shifted[4] || shifted[1] != shifted[3] || shifted[3] != shifted[5] || shifted[0] == shifted[1])
            throw new InvalidOperationException($"mean shift {string.Join(",", shifted)}");
        var optics = new Optics<double>(samples, 0.5, 2).ClusterLabels(0.5);
        if (optics[6] != -1 || optics[0] != optics[1] || optics[1] != optics[2] || optics[3] != optics[4] || optics[4] != optics[5]
            || optics[0] == optics[3] || optics[0] < 0)
            throw new InvalidOperationException($"optics {string.Join(",", optics)}");
        var spectral = new SpectralClustering<double>(blobs, 2, 1).ClusterLabels();
        if (spectral[0] != spectral[2] || spectral[2] != spectral[4] || spectral[1] != spectral[3] || spectral[3] != spectral[5] || spectral[0] == spectral[1])
            throw new InvalidOperationException($"spectral {string.Join(",", spectral)}");

        var described = ModelArchitectureCatalog.Describe(new BatchSequential<double>([group, instance, decoder]));
        if (described[0].TypeId != "BatchGroupNorm" || described[1].TypeId != "BatchInstanceNorm" || described[2].TypeId != "BatchTransformerDecoder")
            throw new InvalidOperationException("normalization catalog");

        Console.WriteLine("SequenceLayers_test: PASS");
    }

    static bool NearZero(Span<double> values)
    {
        foreach (double value in values)
        {
            if (Math.Abs(value) > 1e-8)
                return false;
        }

        return true;
    }
}
