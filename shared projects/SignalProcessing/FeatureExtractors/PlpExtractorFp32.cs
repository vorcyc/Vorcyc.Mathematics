using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Base;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Filters;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors
{
    /// <summary>
    /// Represents Perceptual Linear Predictive Coefficients extractor (PLP-RASTA).
    /// </summary>
    public class PlpExtractorFp32 : FeatureExtractorFp32
    {
        /// <summary>
        /// Gets feature names (simply "plp0", "plp1", "plp2", etc.)
        /// </summary>
        public override List<string> FeatureDescriptions
        {
            get
            {
                var names = Enumerable.Range(0, FeatureCount).Select(i => "plp" + i).ToList();
                if (_includeEnergy) names[0] = "log_En";
                return names;
            }
        }

        /// <summary>
        /// <para>Gets filterbank matrix of dimension [filterbankSize * (fftSize/2 + 1)].</para>
        /// <para>
        /// By default it's bark filterbank like in original H.Hermansky's work 
        /// (although many specialists prefer mel bands).
        /// </para>
        /// </summary>
        public float[][] FilterBank { get; }

        /// <summary>
        /// Filterbank center frequencies.
        /// </summary>
        protected readonly float[] _centerFrequencies;

        /// <summary>
        /// RASTA coefficient (if zero, then no RASTA filtering).
        /// </summary>
        protected readonly float _rasta;

        /// <summary>
        /// RASTA filters for each critical band.
        /// </summary>
        protected readonly RastaFilterFp32[] _rastaFilters;

        /// <summary>
        /// Size of liftering window.
        /// </summary>
        protected readonly int _lifterSize;

        /// <summary>
        /// Liftering window coefficients.
        /// </summary>
        protected readonly float[] _lifterCoeffs;

        /// <summary>
        /// Should the first PLP coefficient be replaced with LOG(energy).
        /// </summary>
        protected readonly bool _includeEnergy;

        /// <summary>
        /// Floor value for LOG-energy calculation.
        /// </summary>
        protected readonly float _logEnergyFloor;

        /// <summary>
        /// FFT transformer.
        /// </summary>
        protected readonly RealFftFp32 _fft;

        /// <summary>
        /// Internal buffer for a signal spectrum at each step.
        /// </summary>
        protected readonly float[] _spectrum;

        /// <summary>
        /// Internal buffer for a signal spectrum grouped to frequency bands.
        /// </summary>
        protected readonly float[] _bandSpectrum;

        /// <summary>
        /// Equal loudness weighting coefficients.
        /// </summary>
        protected readonly float[] _equalLoudnessCurve;

        /// <summary>
        /// LPC order.
        /// </summary>
        protected readonly int _lpcOrder;

        /// <summary>
        /// Internal buffer for LPC-coefficients.
        /// </summary>
        protected readonly float[] _lpc;

        /// <summary>
        /// Precomputed IDFT table.
        /// </summary>
        protected readonly float[][] _idftTable;

        /// <summary>
        /// Autocorrelation samples (computed as IDFT of power spectrum).
        /// </summary>
        protected readonly float[] _cc;

        /// <summary>
        /// Constructs extractor from configuration <paramref name="options"/>.
        /// </summary>
        public PlpExtractorFp32(PlpOptions options) : base(options)
        {
            FeatureCount = options.FeatureCount;

            // ================================ Prepare filter bank and center frequencies: ===========================================

            var filterbankSize = options.FilterBankSize;

            if (options.FilterBank is null)
            {
                _blockSize = FftSize.ExplicitIfLarger(options.FftSize, FrameSize);

                var low = options.LowFrequency;
                var high = options.HighFrequency;

                FilterBank = FilterBanks.BarkBankSlaney(filterbankSize, _blockSize, SamplingRate, low, high);

                var barkBands = FilterBanks.BarkBandsSlaney(filterbankSize, SamplingRate, low, high);
                _centerFrequencies = barkBands.Select(b => b.Item2).ToArray();
            }
            else
            {
                FilterBank = options.FilterBank;
                filterbankSize = FilterBank.Length;
                _blockSize = 2 * (FilterBank[0].Length - 1);

                Guard.AgainstExceedance(FrameSize, _blockSize, "frame size", "FFT size");

                if (options.CenterFrequencies != null)
                {
                    _centerFrequencies = options.CenterFrequencies;
                }
                else
                {
                    var herzResolution = (float)SamplingRate / _blockSize;

                    // try to determine center frequencies automatically from filterbank weights:

                    _centerFrequencies = new float[filterbankSize];

                    for (var i = 0; i < FilterBank.Length; i++)
                    {
                        var minPos = 0;
                        var maxPos = _blockSize / 2;

                        for (var j = 0; j < FilterBank[i].Length; j++)
                        {
                            if (FilterBank[i][j] > 0)
                            {
                                minPos = j;
                                break;
                            }
                        }
                        for (var j = minPos; j < FilterBank[i].Length; j++)
                        {
                            if (FilterBank[i][j] == 0)
                            {
                                maxPos = j;
                                break;
                            }
                        }

                        _centerFrequencies[i] = herzResolution * (maxPos + minPos) / 2;
                    }
                }
            }

            // ==================================== Compute equal loudness curve: =========================================

            _equalLoudnessCurve = new float[filterbankSize];

            for (var i = 0; i < _centerFrequencies.Length; i++)
            {
                var level2 = _centerFrequencies[i] * _centerFrequencies[i];

                _equalLoudnessCurve[i] = MathF.Pow(level2 / (level2 + 1.6e5f), 2) * ((level2 + 1.44e6f) / (level2 + 9.61e6f));
            }

            // ============================== Prepare RASTA filters (if necessary): =======================================

            _rasta = options.Rasta;

            if (_rasta > 0)
            {
                _rastaFilters = Enumerable.Range(0, filterbankSize)
                                          .Select(f => new RastaFilterFp32(_rasta))
                                          .ToArray();
            }

            // ============== Precompute IDFT table for obtaining autocorrelation coeffs from power spectrum: =============

            _lpcOrder = options.LpcOrder > 0 ? options.LpcOrder : FeatureCount - 1;

            _idftTable = new float[_lpcOrder + 1][];

            var bandCount = filterbankSize + 2;     // +2 duplicated edges
            var freq = ConstantsFp32.Pi / (bandCount - 1);

            for (var i = 0; i < _idftTable.Length; i++)
            {
                _idftTable[i] = new float[bandCount];

                _idftTable[i][0] = 1.0f;

                for (var j = 1; j < bandCount - 1; j++)
                {
                    _idftTable[i][j] = 2 * MathF.Cos(freq * i * j);
                }

                _idftTable[i][bandCount - 1] = MathF.Cos(freq * i * (bandCount - 1));
            }

            _lpc = new float[_lpcOrder + 1];
            _cc = new float[bandCount];

            // =================================== Prepare everything else: ==============================

            _fft = new RealFftFp32(_blockSize);

            _lifterSize = options.LifterSize;
            _lifterCoeffs = _lifterSize > 0 ? WindowBuilder.Liftering(FeatureCount, _lifterSize) : null;

            _includeEnergy = options.IncludeEnergy;
            _logEnergyFloor = options.LogEnergyFloor;

            _spectrum = new float[_blockSize / 2 + 1];
            _bandSpectrum = new float[filterbankSize];
        }

        /// <summary>
        /// <para>Computes PLP-RASTA feature vector in one frame.</para>
        /// <para>
        /// General algorithm:
        /// <list type="number">
        ///     <item>Apply window</item>
        ///     <item>Obtain power spectrum</item>
        ///     <item>Apply filterbank of bark bands (or mel bands)</item>
        ///     <item>[Optional] filter each component of the processed spectrum with a RASTA filter</item>
        ///     <item>Apply equal loudness curve</item>
        ///     <item>Apply nonlinearity (take cubic root)</item>
        ///     <item>Do LPC</item>
        ///     <item>Convert LPC to cepstrum</item>
        ///     <item>[Optional] lifter cepstrum</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="block">Block of data</param>
        /// <param name="features">Features (one PLP feature vector) computed in the block</param>
        public override void ProcessFrame(float[] block, float[] features)
        {
            // 0) base extractor applies window

            // 1) calculate power spectrum (without normalization)

            _fft.PowerSpectrum(block, _spectrum, false, FrameContext);

            // 2) apply filterbank on the result (bark frequencies by default)

            FilterBanks.Apply(FilterBank, _spectrum, _bandSpectrum);

            // 3) RASTA filtering in log-domain [optional]

            if (_rasta > 0)
            {
                for (var k = 0; k < _bandSpectrum.Length; k++)
                {
                    var log = MathF.Log(_bandSpectrum[k] + float.Epsilon);

                    log = _rastaFilters[k].Process(log);

                    _bandSpectrum[k] = MathF.Exp(log);
                }
            }

            // 4) and 5) apply equal loudness curve and take cubic root

            for (var k = 0; k < _bandSpectrum.Length; k++)
            {
                _bandSpectrum[k] = MathF.Pow(MathF.Max(_bandSpectrum[k], 1.0f) * _equalLoudnessCurve[k], 0.33f);
            }

            // 6) LPC from power spectrum:

            var n = _idftTable[0].Length;

            // get autocorrelation samples from post-processed power spectrum (via IDFT):

            for (var k = 0; k < _idftTable.Length; k++)
            {
                var acc = _idftTable[k][0] * _bandSpectrum[0] +
                          _idftTable[k][n - 1] * _bandSpectrum[n - 3];  // add values at two duplicated edges right away

                for (var j = 1; j < n - 1; j++)
                {
                    acc += _idftTable[k][j] * _bandSpectrum[j - 1];
                }

                _cc[k] = acc / (2 * (n - 1));
            }

            // LPC:

            for (var k = 0; k < _lpc.Length; _lpc[k] = 0, k++) ;

            var err = Lpc.LevinsonDurbin(_cc, _lpc, _lpcOrder);

            // 7) compute LPCC coefficients from LPC

            Lpc.ToCepstrum(_lpc, err, features);


            // 8) (optional) liftering

            if (_lifterCoeffs != null)
            {
                features.ApplyWindow(_lifterCoeffs);
            }

            // 9) (optional) replace first coeff with log(energy) 

            if (_includeEnergy)
            {
                features[0] = MathF.Log(MathF.Max(block.Sum(x => x * x), _logEnergyFloor));
            }
        }

        /// <summary>
        /// Resets extractor.
        /// </summary>
        public override void Reset()
        {
            if (_rastaFilters is null) return;

            foreach (var filter in _rastaFilters)
            {
                filter.Reset();
            }
        }

        /// <summary>
        /// Returns false in RASTA-filtering mode (i.e. if RASTA-coefficient is not 0), 
        /// since in this case <see cref="PlpExtractorFp32"/> does not support parallelization. 
        /// Returns true in all other cases.
        /// </summary>
        public override bool IsParallelizable() => _rasta == 0;

        /// <summary>
        /// <para>Creates thread-safe copy of the extractor for parallel computations.</para>
        /// <para>Returns null if the extractor does not support parallelization.</para>
        /// </summary>
        public override FeatureExtractorFp32 ParallelCopy()
        {
            if (!IsParallelizable())
            {
                return null;
            }

            return new PlpExtractorFp32(
                new PlpOptions
                {
                    SamplingRate = SamplingRate,
                    FeatureCount = FeatureCount,
                    FrameDuration = FrameDuration,
                    HopDuration = HopDuration,
                    LpcOrder = _lpcOrder,
                    Rasta = _rasta,
                    FilterBank = FilterBank,
                    FilterBankSize = FilterBank.Length,
                    FftSize = _blockSize,
                    LifterSize = _lifterSize,
                    PreEmphasis = _preEmphasis,
                    Window = _window,
                    CenterFrequencies = _centerFrequencies,
                    IncludeEnergy = _includeEnergy,
                    LogEnergyFloor = _logEnergyFloor
                });
        }
    }
}
