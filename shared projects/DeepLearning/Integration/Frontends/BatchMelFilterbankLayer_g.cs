using System.Numerics;

namespace Vorcyc.Mathematics.DeepLearning.Integration.Frontends;

/// <summary>Mel filterbank on power spectra in <typeparamref name="T"/>.</summary>
public sealed class BatchMelFilterbankLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    readonly T[][] _filterBank;
    readonly int _inputBins;
    readonly int _melBands;

    /// <summary>Creates a mel projection from an [M×F] filterbank.</summary>
    public BatchMelFilterbankLayer(T[][] filterBank, string? name = null) : base(name)
    {
        ArgumentNullException.ThrowIfNull(filterBank);
        if (filterBank.Length == 0 || filterBank[0].Length == 0)
            throw new ArgumentException("Filterbank must not be empty.", nameof(filterBank));

        _filterBank = filterBank;
        _melBands = filterBank.Length;
        _inputBins = filterBank[0].Length;
        for (int m = 1; m < _melBands; m++)
        {
            if (filterBank[m].Length != _inputBins)
                throw new ArgumentException("All filterbank rows must have the same length.", nameof(filterBank));
        }
    }

    /// <summary>Mel band count.</summary>
    public int MelBands => _melBands;

    /// <summary>Input frequency bin count.</summary>
    public int InputBins => _inputBins;

    /// <inheritdoc/>
    public override IReadOnlyList<Parameter<T>> Parameters => [];

    /// <inheritdoc/>
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Width != _inputBins || inputShape.Channels != 1)
            throw new ArgumentException($"Expected spectral layout N×T×{_inputBins}×1.");
        return BatchShape.Image(inputShape.Batch, inputShape.Height, _melBands, 1);
    }

    /// <inheritdoc/>
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        FrontendTensorOps.RequireSpectralLayout(input, _inputBins);
        var output = new BatchTensor<T>(input.Batch, input.Height, _melBands, 1);
        long workPer = (long)input.Height * _melBands * _inputBins;
        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            for (int t = 0; t < input.Height; t++)
            {
                for (int m = 0; m < _melBands; m++)
                {
                    T sum = T.Zero;
                    T[] weights = _filterBank[m];
                    for (int f = 0; f < _inputBins; f++)
                        sum += weights[f] * input[n, t, f, 0];
                    output[n, t, m, 0] = sum;
                }
            }
        }, workPer);
        CacheForward(input, output);
        return output;
    }

    /// <inheritdoc/>
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        for (int n = 0; n < input.Batch; n++)
        {
            for (int t = 0; t < input.Height; t++)
            {
                for (int f = 0; f < _inputBins; f++)
                {
                    T sum = T.Zero;
                    for (int m = 0; m < _melBands; m++)
                        sum += _filterBank[m][f] * gradOutput[n, t, m, 0];
                    gradInput[n, t, f, 0] = sum;
                }
            }
        }

        return gradInput;
    }
}
