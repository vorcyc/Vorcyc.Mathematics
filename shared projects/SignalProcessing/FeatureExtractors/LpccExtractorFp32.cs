using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Base;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors
{
    /// <summary>
    /// Represents Linear Prediction Cepstral Coefficients (LPCC) extractor.
    /// </summary>
    public class LpccExtractorFp32 : FeatureExtractorFp32
    {
        /// <summary>
        /// Gets feature names (simply "lpcc0", "lpcc1", etc.)
        /// </summary>
        public override List<string> FeatureDescriptions =>
            Enumerable.Range(0, FeatureCount).Select(i => "lpcc" + i).ToList();

        /// <summary>
        /// Order of an LPC-filter.
        /// </summary>
        protected readonly int _order;

        /// <summary>
        /// Size of liftering window.
        /// </summary>
        protected readonly int _lifterSize;

        /// <summary>
        /// Liftering window coefficients.
        /// </summary>
        protected readonly float[] _lifterCoeffs;

        /// <summary>
        /// Internal convolver.
        /// </summary>
        protected readonly ConvolverFp32 _convolver;

        /// <summary>
        /// Internal buffer for cross-correlation signal.
        /// </summary>
        protected readonly float[] _cc;

        /// <summary>
        /// Internal buffer for LPC-coefficients.
        /// </summary>
        protected readonly float[] _lpc;

        /// <summary>
        /// Internal buffer for reversed real parts of the currently processed block.
        /// </summary>
        protected readonly float[] _reversed;

        /// <summary>
        /// Constructs extractor from configuration <paramref name="options"/>.
        /// </summary>
        public LpccExtractorFp32(LpccOptions options) : base(options)
        {
            FeatureCount = options.FeatureCount;

            _order = options.LpcOrder > 0 ? options.LpcOrder : FeatureCount - 1;

            _blockSize = (2 * FrameSize - 1).NextPowerOf2;
            _convolver = new ConvolverFp32(_blockSize);

            _lifterSize = options.LifterSize;
            _lifterCoeffs = _lifterSize > 0 ? WindowBuilder.Liftering(FeatureCount, _lifterSize) : null;

            _reversed = new float[FrameSize];
            _cc = new float[_blockSize];
            _lpc = new float[_order + 1];
        }

        /// <summary>
        /// Computes LPCC vector in one frame.
        /// </summary>
        /// <param name="block">Block of data</param>
        /// <param name="features">Features (one LPCC feature vector) computed in the block</param>
        public override void ProcessFrame(float[] block, float[] features)
        {
            // The code here essentially duplicates LPC extractor code 
            // (for efficient memory usage it doesn't just delegate its work to LpcExtractorFp32)
            // and then post-processes LPC vectors to obtain LPCC coefficients.

            block.FastCopyTo(_reversed, FrameSize);

            // 1) autocorrelation

            _convolver.CrossCorrelate(block, _reversed, _cc, FrameContext);

            // 2) Levinson-Durbin

            for (int k = 0; k < _lpc.Length; _lpc[k] = 0, k++) ;

            var err = Lpc.LevinsonDurbin(_cc, _lpc, _order, FrameSize - 1);

            // 3) compute LPCC coefficients from LPC

            Lpc.ToCepstrum(_lpc, err, features);

            // 4) (optional) liftering

            if (_lifterCoeffs != null)
            {
                features.ApplyWindow(_lifterCoeffs);
            }
        }

        /// <summary>
        /// Returns true, since <see cref="LpccExtractorFp32"/> always supports parallelization.
        /// </summary>
        public override bool IsParallelizable() => true;

        /// <summary>
        /// Creates thread-safe copy of the extractor for parallel computations.
        /// </summary>
        public override FeatureExtractorFp32 ParallelCopy() =>
            new LpccExtractorFp32(new LpccOptions
            {
                SamplingRate = SamplingRate,
                FeatureCount = FeatureCount,
                FrameDuration = FrameDuration,
                HopDuration = HopDuration,
                LpcOrder = _order,
                LifterSize = _lifterSize,
                PreEmphasis = _preEmphasis,
                Window = _window
            });
    }
}
