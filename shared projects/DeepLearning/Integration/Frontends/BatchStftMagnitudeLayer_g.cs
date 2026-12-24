using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.DeepLearning.Integration.Frontends;

/// <summary>STFT magnitude frontend in <typeparamref name="T"/>. Backward is stop-gradient.</summary>
public sealed class BatchStftMagnitudeLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    readonly int _windowSize;
    readonly int _hopSize;
    readonly int _frequencyBins;
    readonly bool _normalizeSpectrum;
    readonly WindowType _window;
    readonly int _fftSize;

    /// <summary>Creates an STFT magnitude layer.</summary>
    public BatchStftMagnitudeLayer(
        int windowSize,
        int hopSize,
        WindowType window = WindowType.Hann,
        int fftSize = 0,
        bool normalizeSpectrum = true,
        string? name = null) : base(name)
    {
        if (typeof(T) != typeof(float) && typeof(T) != typeof(double))
            throw new NotSupportedException("BatchStftMagnitudeLayer<T> supports float and double only.");
        if (windowSize <= 0) throw new ArgumentOutOfRangeException(nameof(windowSize));
        if (hopSize <= 0) throw new ArgumentOutOfRangeException(nameof(hopSize));
        _windowSize = windowSize;
        _hopSize = hopSize;
        _window = window;
        _fftSize = fftSize;
        _normalizeSpectrum = normalizeSpectrum;
        int size = fftSize > 0 ? fftSize : windowSize;
        _frequencyBins = StftLayoutHelper.FrequencyBinCount(size);
    }

    /// <summary>Frequency bin count.</summary>
    public int FrequencyBins => _frequencyBins;

    /// <inheritdoc/>
    public override IReadOnlyList<Parameter<T>> Parameters => [];

    /// <inheritdoc/>
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Height != 1 || inputShape.Width != 1)
            throw new ArgumentException("Expected waveform layout N×1×1×L.");
        int frameCount = StftLayoutHelper.FrameCount(inputShape.Channels, _windowSize, _hopSize);
        return BatchShape.Image(inputShape.Batch, frameCount, _frequencyBins, 1);
    }

    /// <inheritdoc/>
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        FrontendTensorOps.RequireWaveformLayout(input);
        var outputShape = GetOutputShape(input.Shape);
        var output = new BatchTensor<T>(outputShape.Batch, outputShape.Height, outputShape.Width, outputShape.Channels);
        long workPer = (long)input.Channels * outputShape.Height * _frequencyBins;
        if (NeuralParallel.ShouldParallelize(input.Batch, workPer))
            NeuralParallel.ForEach(0, input.Batch, n => ProcessBatchItem(input, output, n), workPer);
        else
        {
            for (int n = 0; n < input.Batch; n++)
                ProcessBatchItem(input, output, n);
        }

        CacheForward(input, output);
        return output;
    }

    /// <inheritdoc/>
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        return FrontendTensorOps.ZeroGradLike(CachedInput!);
    }

    void ProcessBatchItem(BatchTensor<T> input, BatchTensor<T> output, int batchIndex)
    {
        if (typeof(T) == typeof(float))
        {
            var waveform = new float[input.Channels];
            for (int i = 0; i < input.Channels; i++)
                waveform[i] = (float)(object)input[batchIndex, 0, 0, i]!;
            var stft = new StftFp32(_windowSize, _hopSize, _window, _fftSize);
            CopyFrames(output, stft.Spectrogram(waveform, _normalizeSpectrum), batchIndex);
            return;
        }

        var wave64 = new double[input.Channels];
        for (int i = 0; i < input.Channels; i++)
            wave64[i] = (double)(object)input[batchIndex, 0, 0, i]!;
        var stft64 = new StftFp64(_windowSize, _hopSize, _window, _fftSize);
        CopyFrames64(output, stft64.Spectrogram(wave64, _normalizeSpectrum), batchIndex);
    }

    static void CopyFrames(BatchTensor<T> batch, IReadOnlyList<float[]> frames, int batchIndex)
    {
        for (int t = 0; t < frames.Count; t++)
        {
            float[] frame = frames[t];
            for (int f = 0; f < frame.Length; f++)
                batch[batchIndex, t, f, 0] = T.CreateTruncating(frame[f]);
        }
    }

    static void CopyFrames64(BatchTensor<T> batch, IReadOnlyList<double[]> frames, int batchIndex)
    {
        for (int t = 0; t < frames.Count; t++)
        {
            double[] frame = frames[t];
            for (int f = 0; f < frame.Length; f++)
                batch[batchIndex, t, f, 0] = T.CreateTruncating(frame[f]);
        }
    }
}
