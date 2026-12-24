using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Base;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Transforms.Wavelets;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors
{
    /// <summary>
    /// Represents wavelet extractor.
    /// </summary>
    public class WaveletExtractorFp32 : FeatureExtractorFp32
    {
        /// <summary>
        /// Gets feature names (simply "w0", "w1", etc.)
        /// </summary>
        public override List<string> FeatureDescriptions =>
            Enumerable.Range(0, FeatureCount).Select(i => "w" + i).ToList();

        /// <summary>
        /// Fast Wavelet Transformer.
        /// </summary>
        protected readonly FwtFp32 _fwt;

        /// <summary>
        /// Wavelet name.
        /// </summary>
        protected readonly string _waveletName;

        /// <summary>
        /// FWT level (0 = auto).
        /// </summary>
        protected readonly int _level;

        /// <summary>
        /// Internal buffer for FWT coefficients.
        /// </summary>
        protected readonly float[] _coeffs;

        /// <summary>
        /// Constructs extractor from configuration <paramref name="options"/>.
        /// </summary>
        public WaveletExtractorFp32(WaveletOptions options) : base(options)
        {
            _blockSize = FftSize.ExplicitIfLarger(options.FwtSize, FrameSize);

            FeatureCount = options.FeatureCount > 0 ? options.FeatureCount : _blockSize;

            _waveletName = options.WaveletName;
            _level = options.FwtLevel;
            _fwt = new FwtFp32(_blockSize, new Transforms.Wavelets.Wavelet(_waveletName));

            _coeffs = new float[_blockSize];
        }

        /// <summary>
        /// Computes vector of FWT coefficients in one frame.
        /// </summary>
        /// <param name="block">Block of data</param>
        /// <param name="features">Features (one FWT feature vector) computed in the block</param>
        public override void ProcessFrame(float[] block, float[] features)
        {
            _fwt.Direct(block, _coeffs, _level, FrameContext);

            _coeffs.FastCopyTo(features, FeatureCount);
        }

        /// <summary>
        /// Returns true, since <see cref="WaveletExtractorFp32"/> always supports parallelization.
        /// </summary>
        public override bool IsParallelizable() => true;

        /// <summary>
        /// Creates thread-safe copy of the extractor for parallel computations.
        /// </summary>
        public override FeatureExtractorFp32 ParallelCopy() =>
            new WaveletExtractorFp32(
                new WaveletOptions
                {
                    SamplingRate = SamplingRate,
                    FrameDuration = FrameDuration,
                    HopDuration = HopDuration,
                    WaveletName = _waveletName,
                    FeatureCount = FeatureCount,
                    FwtSize = _blockSize,
                    FwtLevel = _level,
                    PreEmphasis = _preEmphasis,
                    Window = _window
                });
    }
}
