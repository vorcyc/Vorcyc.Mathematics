using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Base;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors;

/// <summary>
/// <para>
/// <see cref="FilterbankExtractorFp32"/> computes in each frame 
/// spectral energies in frequency bands defined by a given filterbank (channel outputs).
/// </para>
/// 
/// <para>So it's like MFCC but without DCT-compressing of the filterbank-mapped spectrum.</para>
/// 
/// </summary>
public class FilterbankExtractorFp32 : FeatureExtractorFp32
{
    /// <summary>
    /// Gets feature names (simply "fb0", "fb1", "fb2", etc.)
    /// </summary>
    public override List<string> FeatureDescriptions =>
        Enumerable.Range(0, FeatureCount).Select(i => "fb" + i).ToList();

    /// <summary>
    /// Gets filterbank matrix of dimension [filterbankSize * (blockSize/2 + 1)].
    /// </summary>
    public float[][] FilterBank { get; }

    /// <summary>
    /// FFT transformer.
    /// </summary>
    protected readonly RealFftFp32 _fft;

    /// <summary>
    /// Non-linearity type (logE, log10, decibel, cubic root).
    /// </summary>
    protected readonly NonLinearityType _nonLinearityType;

    /// <summary>
    /// Spectrum calculation scheme (power/magnitude normalized/not normalized).
    /// </summary>
    protected readonly SpectrumType _spectrumType;

    /// <summary>
    /// Floor value for LOG calculations.
    /// </summary>
    protected readonly float _logFloor;

    /// <summary>
    /// Delegate for calculating spectrum.
    /// </summary>
    protected readonly Action<float[]> _getSpectrum;

    /// <summary>
    /// Delegate for post-processing spectrum.
    /// </summary>
    protected readonly Action _postProcessSpectrum;

    /// <summary>
    /// Internal buffer for a signal spectrum at each step.
    /// </summary>
    protected readonly float[] _spectrum;

    /// <summary>
    /// Internal buffer for a post-processed band spectrum at each step.
    /// </summary>
    protected readonly float[] _bandSpectrum;

    /// <summary>
    /// Constructs extractor from configuration <paramref name="options"/>.
    /// </summary>
    public FilterbankExtractorFp32(FilterbankOptions options) : base(options)
    {
        var filterbankSize = options.FilterBankSize;

        if (options.FilterBank is null)
        {
            _blockSize = FftSize.ExplicitIfLarger(options.FftSize, FrameSize);

            var melBands = FilterBanks.MelBands(filterbankSize, SamplingRate, options.LowFrequency, options.HighFrequency, false);
            FilterBank = FilterBanks.Rectangular(_blockSize, SamplingRate, melBands, mapper: Scale.HerzToMel);
        }
        else
        {
            FilterBank = options.FilterBank;
            filterbankSize = FilterBank.Length;
            _blockSize = 2 * (FilterBank[0].Length - 1);

            Guard.AgainstExceedance(FrameSize, _blockSize, "frame size", "FFT size");
        }

        FeatureCount = filterbankSize;

        _fft = new RealFftFp32(_blockSize);

        // setup spectrum post-processing: =======================================================

        _logFloor = options.LogFloor;
        _nonLinearityType = options.NonLinearity;
        switch (_nonLinearityType)
        {
            case NonLinearityType.Log10:
                _postProcessSpectrum = () => FilterBanks.ApplyAndLog10(FilterBank, _spectrum, _bandSpectrum, _logFloor); break;
            case NonLinearityType.LogE:
                _postProcessSpectrum = () => FilterBanks.ApplyAndLog(FilterBank, _spectrum, _bandSpectrum, _logFloor); break;
            case NonLinearityType.ToDecibel:
                _postProcessSpectrum = () => FilterBanks.ApplyAndToDecibel(FilterBank, _spectrum, _bandSpectrum, _logFloor); break;
            case NonLinearityType.CubicRoot:
                _postProcessSpectrum = () => FilterBanks.ApplyAndPow(FilterBank, _spectrum, _bandSpectrum, 0.33f); break;
            default:
                _postProcessSpectrum = () => FilterBanks.Apply(FilterBank, _spectrum, _bandSpectrum); break;
        }

        _spectrumType = options.SpectrumType;
        switch (_spectrumType)
        {
            case SpectrumType.Magnitude:
                _getSpectrum = block => _fft.MagnitudeSpectrum(block, _spectrum.AsSpan(), false, FrameContext); break;
            case SpectrumType.MagnitudeNormalized:
                _getSpectrum = block => _fft.MagnitudeSpectrum(block, _spectrum.AsSpan(), true, FrameContext); break;
            case SpectrumType.PowerNormalized:
                _getSpectrum = block => _fft.PowerSpectrum(block, _spectrum, true, FrameContext); break;
            default:
                _getSpectrum = block => _fft.PowerSpectrum(block, _spectrum, false, FrameContext); break;
        }

        // reserve memory for reusable blocks

        _spectrum = new float[_blockSize / 2 + 1];
        _bandSpectrum = new float[filterbankSize];
    }

    /// <summary>
    /// Computes vector of filter bank channel outputs in one frame.
    /// </summary>
    /// <param name="block">Block of data</param>
    /// <param name="features">Features (one feature vector) computed in the block</param>
    public override void ProcessFrame(float[] block, float[] features)
    {
        // 1) calculate magnitude/power spectrum (with/without normalization)

        _getSpectrum(block);        // _block -> _spectrum

        // 2) apply filterbank and take log10/ln/cubic_root of the result

        _postProcessSpectrum();     // _spectrum -> _bandSpectrum

        // fill output feature vector

        _bandSpectrum.FastCopyTo(features, FeatureCount);
    }

    /// <summary>
    /// Returns true, since <see cref="FilterbankExtractorFp32"/> always supports parallelization.
    /// </summary>
    public override bool IsParallelizable() => true;

    /// <summary>
    /// Creates thread-safe copy of the extractor for parallel computations.
    /// </summary>
    public override FeatureExtractorFp32 ParallelCopy() =>
        new FilterbankExtractorFp32(
            new FilterbankOptions
            {
                SamplingRate = SamplingRate,
                FilterBank = FilterBank,
                FrameDuration = FrameDuration,
                HopDuration = HopDuration,
                PreEmphasis = _preEmphasis,
                NonLinearity = _nonLinearityType,
                SpectrumType = _spectrumType,
                Window = _window,
                LogFloor = _logFloor
            });
}
