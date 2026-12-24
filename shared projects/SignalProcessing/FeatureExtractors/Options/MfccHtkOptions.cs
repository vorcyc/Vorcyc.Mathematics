using System.Runtime.Serialization;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;

/// <summary>
/// MFCC options that build an HTK-style triangular mel filter bank and use natural-log compression.
/// </summary>
[DataContract]
public class MfccHtkOptions : MfccOptions
{
    /// <summary>
    /// Builds an HTK triangular mel bank with HerzToMel, sets natural-log compression, and sets LogFloor to 1. fftSize of 0 is raised to at least the frame length.
    /// </summary>
    /// <param name="samplingRate">Sampling rate in hertz.</param>
    /// <param name="featureCount">Number of cepstral coefficients.</param>
    /// <param name="frameDuration">Frame length in seconds. The frame size is this value times samplingRate.</param>
    /// <param name="lowFrequency">Lowest mel-band frequency in hertz. The default is 0.</param>
    /// <param name="highFrequency">Highest mel-band frequency in hertz. The default 0 means Nyquist.</param>
    /// <param name="filterbankSize">Number of mel bands. The default is 24.</param>
    /// <param name="fftSize">FFT length. The default 0 is raised to at least the frame length.</param>
    public MfccHtkOptions(int samplingRate,
                          int featureCount,
                          float frameDuration,
                          float lowFrequency = 0f,
                          float highFrequency = 0f,
                          int filterbankSize = 24,
                          int fftSize = 0)
    {
        
        var frameSize = (int)(frameDuration * samplingRate);
        fftSize = Vorcyc.Mathematics.SignalProcessing.Fourier.FftSize.ExplicitIfLarger(fftSize, frameSize);

        var melBands = FilterBanks.MelBands(filterbankSize, samplingRate, lowFrequency, highFrequency);
        FilterBank = FilterBanks.Triangular(fftSize, samplingRate, melBands, null, Scale.HerzToMel);
        FilterBankSize = filterbankSize;
        FeatureCount = featureCount;
        FftSize = fftSize;
        SamplingRate = samplingRate;
        LowFrequency = lowFrequency;
        HighFrequency = highFrequency;
        NonLinearity = NonLinearityType.LogE;
        LogFloor = 1.0f;
    }
}
