using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Base;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Multi;

/// <summary>
/// Represents extractor of time-domain features (energy, rms, ZCR, entropy).
/// </summary>
public class TimeDomainFeaturesExtractorFp32 : FeatureExtractorFp32
{
    /// <summary>
    /// Full set of features.
    /// </summary>
    public const string FeatureSet = "energy, rms, zcr, entropy";

    /// <summary>
    /// Gets string annotations (or simply names) of features.
    /// </summary>
    public override List<string> FeatureDescriptions { get; }

    /// <summary>
    /// Per-frame extractors operating on <see cref="SignalSegmentFp32"/> views.
    /// </summary>
    protected List<Func<SignalSegmentFp32, float>> _segmentExtractors;

    /// <summary>
    /// Parameters.
    /// </summary>
    protected readonly Dictionary<string, object> _parameters;

    /// <summary>
    /// Constructs extractor from configuration <paramref name="options"/>.
    /// </summary>
    public TimeDomainFeaturesExtractorFp32(MultiFeatureOptions options) : base(options)
    {
        var featureList = options.FeatureList;

        if (featureList == "all" || featureList == "full")
        {
            featureList = FeatureSet;
        }

        var features = featureList.Split(',', '+', '-', ';', ':')
                                  .Select(f => f.Trim().ToLower())
                                  .ToList();

        _parameters = options.Parameters;
        _segmentExtractors = features.Select<string, Func<SignalSegmentFp32, float>>(feature =>
        {
            return feature switch
            {
                "e" or "en" or "energy" => frame => frame.AverageEnergy,
                "rms" => frame => frame.Rms,
                "zcr" or "zero-crossing-rate" => frame => frame.ZeroCrossingRate,
                "entropy" => frame => frame.Entropy,
                _ => _ => 0
            };
        }).ToList();

        FeatureCount = features.Count;
        FeatureDescriptions = features;
    }

    /// <summary>
    /// Adds a user-defined feature based on a <see cref="SignalSegmentFp32"/> frame view.
    /// </summary>
    public void AddFeature(string name, Func<SignalSegmentFp32, float> algorithm)
    {
        FeatureCount++;
        FeatureDescriptions.Add(name);
        _segmentExtractors.Add(algorithm);
    }

    /// <summary>
    /// Adds a user-defined feature based on a sample span (applied to each frame segment).
    /// </summary>
    public void AddFeature(string name, Func<ReadOnlySpan<float>, int, int, float> algorithm)
    {
        AddFeature(name, frame => algorithm(frame.Samples, 0, frame.Length));
    }

    /// <inheritdoc />
    public override int ComputeFrom(SignalFp32 signal, int startSample, int endSample, IList<float[]> vectors)
        => ComputeFrom(signal, startSample, endSample, vectors, null);

    /// <summary>
    /// Computes feature vectors from <paramref name="signal"/>. A null <paramref name="context"/> follows the ambient scope.
    /// </summary>
    public int ComputeFrom(SignalFp32 signal, int startSample, int endSample, IList<float[]> vectors, ComputingContext? context = null)
    {
        int frames = 0;
        for (int sample = startSample; sample + FrameSize < endSample; sample += HopSize)
            frames++;

        ComputingContextExecution.ForEach(context, 0, frames, fv =>
        {
            int sample = startSample + fv * HopSize;
            var frame = signal[sample, FrameSize, throwException: true]!.Value;
            var featureVector = vectors[fv];
            for (int j = 0; j < featureVector.Length; j++)
                featureVector[j] = _segmentExtractors[j](frame);
        }, workPerItem: FrameSize);
        return frames;
    }

    /// <inheritdoc />
    public override int ComputeFrom(float[] samples, int startSample, int endSample, IList<float[]> vectors)
        => ComputeFrom(samples, startSample, endSample, vectors, null);

    /// <summary>
    /// Copies samples into a signal and writes one vector per frame that fits in the range. Each component is the matching segment extractor.
    /// </summary>
    /// <param name="samples">Time samples.</param>
    /// <param name="startSample">Index of the first sample to read.</param>
    /// <param name="endSample">Exclusive end index.</param>
    /// <param name="vectors">Destination list. One slot is written per frame, in order.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The number of frames that fit in the range.</returns>
    public override int ComputeFrom(float[] samples, int startSample, int endSample, IList<float[]> vectors, ComputingContext? context = null)
    {
        var signal = SignalFp32.FromCopy(samples, SamplingRate);
        int frames = 0;
        for (int sample = startSample; sample + FrameSize < endSample; sample += HopSize)
            frames++;
        ComputingContextExecution.ForEach(context, 0, frames, fv =>
        {
            int sample = startSample + fv * HopSize;
            var frame = signal[sample, FrameSize, throwException: true]!.Value;
            var featureVector = vectors[fv];
            for (int j = 0; j < featureVector.Length; j++)
                featureVector[j] = _segmentExtractors[j](frame);
        }, workPerItem: FrameSize);
        return frames;
    }

    /// <summary>
    /// <para>Processes one frame in block of data at each step.</para>
    /// <para><see cref="TimeDomainFeaturesExtractorFp32"/> does not provide this function.</para>
    /// </summary>
    public override void ProcessFrame(float[] block, float[] features)
    {
        throw new NotImplementedException("TimeDomainFeaturesExtractorFp32 does not provide this function. Please call ComputeFrom() method");
    }

    /// <summary>
    /// Returns true, since <see cref="TimeDomainFeaturesExtractorFp32"/> always supports parallelization.
    /// </summary>
    public override bool IsParallelizable() => true;

    /// <summary>
    /// Creates thread-safe copy of the extractor for parallel computations.
    /// </summary>
    public override FeatureExtractorFp32 ParallelCopy()
    {
        var options = new MultiFeatureOptions
        {
            SamplingRate = SamplingRate,
            FrameDuration = FrameDuration,
            HopDuration = HopDuration,
            FeatureList = string.Join(",", FeatureDescriptions),
            Parameters = _parameters
        };

        return new TimeDomainFeaturesExtractorFp32(options)
        {
            _segmentExtractors = _segmentExtractors
        };
    }
}
