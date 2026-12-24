using System.Runtime.Serialization;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;

/// <summary>
/// MFCC options that build a Slaney mel filter bank and use natural-log compression.
/// </summary>
[DataContract]
public class MfccSlaneyOptions : MfccOptions
{
    /// <summary>
    /// Builds a Slaney mel bank, sets natural-log compression, and does not assign LogFloor. fftSize of 0 is raised to at least the frame length.
    /// </summary>
    /// <param name="samplingRate">Sampling rate in hertz.</param>
    /// <param name="featureCount">Number of cepstral coefficients.</param>
    /// <param name="frameDuration">Frame length in seconds. The frame size is this value times samplingRate.</param>
    /// <param name="lowFrequency">Lowest mel-band frequency in hertz. The default is 0.</param>
    /// <param name="highFrequency">Highest mel-band frequency in hertz. The default 0 means Nyquist.</param>
    /// <param name="filterbankSize">Number of mel bands. The default is 40.</param>
    /// <param name="fftSize">FFT length. The default 0 is raised to at least the frame length.</param>
    /// <param name="normalize">Whether the Slaney bank is normalized. The default is true.</param>
    public MfccSlaneyOptions(int samplingRate,
                             int featureCount,
                             float frameDuration,
                             float lowFrequency = 0,
                             float highFrequency = 0,
                             int filterbankSize = 40,
                             int fftSize = 0,
                             bool normalize = true)
    {
        var frameSize = (int)(frameDuration * samplingRate);
        fftSize = Vorcyc.Mathematics.SignalProcessing.Fourier.FftSize.ExplicitIfLarger(fftSize, frameSize);

        FilterBank = FilterBanks.MelBankSlaney(filterbankSize, fftSize, samplingRate, lowFrequency, highFrequency, normalize);
        FilterBankSize = filterbankSize;
        FeatureCount = featureCount;
        FftSize = fftSize;
        SamplingRate = samplingRate;
        LowFrequency = lowFrequency;
        HighFrequency = highFrequency;
        NonLinearity = NonLinearityType.LogE;
    }
}
