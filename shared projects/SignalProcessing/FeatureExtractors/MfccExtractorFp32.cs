using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Base;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors
{
    /// <summary>
    /// <para>Represents Mel Frequency Cepstral Coefficients (MFCC) extractor.</para>
    /// <para>
    /// Since so many variations of MFCC have been developed since 1980, 
    /// this class is very general and allows customizing a lot of parameters:
    /// <list type="bullet">
    ///    <item>filterbank (by default it's MFCC-FB24 HTK/Kaldi-style)</item>
    ///    <item>non-linearity type (logE, log10, decibel (librosa power_to_db analog), cubic root)</item>
    ///    <item>spectrum calculation type (power/magnitude normalized/not normalized)</item>
    ///    <item>DCT type (1,2,3,4 normalized or not): "1", "1N", "2", "2N", etc.</item>
    ///    <item>floor value for LOG-calculations (usually it's float.Epsilon; HTK default seems to be 1.0 and in librosa 1e-10 is used)</item>
    /// </list>
    /// </para>
    /// </summary>
    public class MfccExtractorFp32 : FeatureExtractorFp32
    {
        /// <summary>
        /// Gets feature names (simply "mfcc0", "mfcc1", "mfcc2", etc.)
        /// </summary>
        public override List<string> FeatureDescriptions
        {
            get
            {
                var names = Enumerable.Range(0, FeatureCount).Select(i => "mfcc" + i).ToList();
                if (_includeEnergy) names[0] = "log_En";
                return names;
            }
        }

        /// <summary>
        /// Gets filterbank matrix of dimension [filterbankSize * (fftSize/2 + 1)]. 
        /// By default it's mel filterbank.
        /// </summary>
        public float[][] FilterBank { get; }

        /// <summary>
        /// Size of liftering window.
        /// </summary>
        protected readonly int _lifterSize;

        /// <summary>
        /// Liftering window coefficients.
        /// </summary>
        protected readonly float[] _lifterCoeffs;

        /// <summary>
        /// FFT transformer.
        /// </summary>
        protected readonly RealFftFp32 _fft;

        /// <summary>
        /// DCT transformer.
        /// </summary>
        protected readonly IDctFp32 _dct;

        /// <summary>
        /// DCT type ("1", "1N", "2", "2N", "3", "3N", "4", "4N").
        /// </summary>
        protected readonly string _dctType;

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
        /// Should the first MFCC coefficient be replaced with LOG(energy).
        /// </summary>
        protected readonly bool _includeEnergy;

        /// <summary>
        /// Floor value for LOG-energy calculation.
        /// </summary>
        protected readonly float _logEnergyFloor;

        /// <summary>
        /// Delegate for calculating spectrum.
        /// </summary>
        protected readonly Action<float[]> _getSpectrum;

        /// <summary>
        /// Delegate for post-processing spectrum.
        /// </summary>
        protected readonly Action _postProcessSpectrum;

        /// <summary>
        /// Delegate for applying DCT.
        /// </summary>
        protected readonly Action<float[]> _applyDct;
        
        /// <summary>
        /// Internal buffer for a signal spectrum at each step.
        /// </summary>
        protected readonly float[] _spectrum;

        /// <summary>
        /// Internal buffer for a post-processed mel-spectrum at each step
        /// </summary>
        protected readonly float[] _melSpectrum;

        /// <summary>
        /// Constructs extractor from configuration <paramref name="options"/>.
        /// </summary>
        public MfccExtractorFp32(MfccOptions options) : base(options)
        {
            FeatureCount = options.FeatureCount;

            var filterbankSize = options.FilterBankSize;

            if (options.FilterBank is null)
            {
                _blockSize = FftSize.ExplicitIfLarger(options.FftSize, FrameSize);

                var melBands = FilterBanks.MelBands(filterbankSize, SamplingRate, options.LowFrequency, options.HighFrequency);
                FilterBank = FilterBanks.Triangular(_blockSize, SamplingRate, melBands, mapper: Scale.HerzToMel);   // HTK/Kaldi-style
            }
            else
            {
                FilterBank = options.FilterBank;
                filterbankSize = FilterBank.Length;
                _blockSize = 2 * (FilterBank[0].Length - 1);

                Guard.AgainstExceedance(FrameSize, _blockSize, "frame size", "FFT size");
            }

            _fft = new RealFftFp32(_blockSize);

            _lifterSize = options.LifterSize;
            _lifterCoeffs = _lifterSize > 0 ? WindowBuilder.Liftering(FeatureCount, _lifterSize) : null;

            _includeEnergy = options.IncludeEnergy;
            _logEnergyFloor = options.LogEnergyFloor;

            // setup DCT: ============================================================================

            _dctType = options.DctType;
            switch (_dctType[0])
            {
                case '1': _dct = new Dct1Fp32(filterbankSize); break;
                case '3': _dct = new Dct3Fp32(filterbankSize); break;
                case '4': _dct = new Dct4Fp32(filterbankSize); break;
                default:  _dct = new Dct2Fp32(filterbankSize); break;
            }

            if (_dctType.EndsWith("N", StringComparison.OrdinalIgnoreCase))
            {
                _applyDct = mfccs => DctContext.DirectNorm(_dct, _melSpectrum, mfccs, FrameContext);
            }
            else
            {
                _applyDct = mfccs => DctContext.Direct(_dct, _melSpectrum, mfccs, FrameContext);
            }

            // setup spectrum post-processing: =======================================================

            _logFloor = options.LogFloor;
            _nonLinearityType = options.NonLinearity;
            switch (_nonLinearityType)
            {
                case NonLinearityType.Log10:
                    _postProcessSpectrum = () => FilterBanks.ApplyAndLog10(FilterBank, _spectrum, _melSpectrum, _logFloor); break;
                case NonLinearityType.LogE:
                    _postProcessSpectrum = () => FilterBanks.ApplyAndLog(FilterBank, _spectrum, _melSpectrum, _logFloor); break;
                case NonLinearityType.ToDecibel:
                    _postProcessSpectrum = () => FilterBanks.ApplyAndToDecibel(FilterBank, _spectrum, _melSpectrum, _logFloor); break;
                case NonLinearityType.CubicRoot:
                    _postProcessSpectrum = () => FilterBanks.ApplyAndPow(FilterBank, _spectrum, _melSpectrum, 0.33f); break;
                default:
                    _postProcessSpectrum = () => FilterBanks.Apply(FilterBank, _spectrum, _melSpectrum); break;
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
            _melSpectrum = new float[filterbankSize];
        }

        /// <summary>
        /// <para>Computes MFCC feature vector in one frame.</para>
        /// <para>
        /// General algorithm:
        /// <list type="number">
        ///     <item>Apply window</item>
        ///     <item>Obtain power spectrum</item>
        ///     <item>Apply mel filterbank (or any other filterbank)</item>
        ///     <item>Apply nonlinearity (log, by default)</item>
        ///     <item>Do DCT</item>
        ///     <item>[Optional] lifter MFCC-cepstrum</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="block">Block of data</param>
        /// <param name="features">Features (one MFCC feature vector) computed in the block</param>
        public override void ProcessFrame(float[] block, float[] features)
        {
            // 0) base extractor applies window

            // 1) calculate magnitude/power spectrum (with/without normalization)

            _getSpectrum(block);        //  block -> _spectrum

            // 2) apply mel filterbank and take log10/ln/cubic_root of the result

            _postProcessSpectrum();     // _spectrum -> _melSpectrum

            // 3) dct

            _applyDct(features);        // _melSpectrum -> mfccs

            // 4) (optional) liftering

            if (_lifterCoeffs != null)
            {
                features.ApplyWindow(_lifterCoeffs);
            }

            // 5) (optional) replace first coeff with log(energy) 

            if (_includeEnergy)
            {
                features[0] = (float)Math.Log(Math.Max(block.Sum(x => x * x), _logEnergyFloor));
            }
        }

        /// <summary>
        /// Returns true, since <see cref="MfccExtractorFp32"/> always supports parallelization.
        /// </summary>
        public override bool IsParallelizable() => true;

        /// <summary>
        /// Creates thread-safe copy of the extractor for parallel computations.
        /// </summary>
        public override FeatureExtractorFp32 ParallelCopy() =>
            new MfccExtractorFp32(
                new MfccOptions
                {
                    SamplingRate = SamplingRate,
                    FeatureCount = FeatureCount,
                    FrameDuration = FrameDuration,
                    HopDuration = HopDuration,
                    FilterBankSize = FilterBank.Length,
                    FftSize = _blockSize,
                    FilterBank = FilterBank,
                    LifterSize = _lifterSize,
                    PreEmphasis = _preEmphasis,
                    DctType = _dctType,
                    NonLinearity = _nonLinearityType,
                    SpectrumType = _spectrumType,
                    Window = _window,
                    LogFloor = _logFloor,
                    IncludeEnergy = _includeEnergy,
                    LogEnergyFloor = _logEnergyFloor
                });
    }
}
