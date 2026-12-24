using System.Numerics;

namespace Vorcyc.Mathematics.DeepLearning.Integration.Frontends;

internal static class FrontendTensorOps
{
    internal static void RequireWaveformLayout<T>(BatchTensor<T> input, string parameterName = "input")
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Height != 1 || input.Width != 1)
        {
            throw new ArgumentException("Expected waveform layout N×1×1×L.", parameterName);
        }
    }

    internal static void RequireSpectralLayout<T>(BatchTensor<T> input, int frequencyBins, string parameterName = "input")
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Width != frequencyBins || input.Channels != 1)
        {
            throw new ArgumentException($"Expected spectral layout N×T×{frequencyBins}×1.", parameterName);
        }
    }

    internal static BatchTensor<T> ZeroGradLike<T>(BatchTensor<T> reference)
        where T : unmanaged, IBinaryFloatingPointIeee754<T>
        => new(reference.Batch, reference.Height, reference.Width, reference.Channels);
}
