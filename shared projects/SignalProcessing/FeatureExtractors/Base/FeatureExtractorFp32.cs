using System.Threading;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Base;

// NOTE.
// All fields of FeatureExtractorFp32 class and its subclasses are made protected.
// Conceptually they should be private, especially internal buffers,
// but making them protected allows developers to extend extractors
// more efficiently by reusing memory already allocated in base classes.

/// <summary>
/// Abstract class for all NWaves-style feature extractors.
/// </summary>
public abstract class FeatureExtractorFp32 : IFeatureExtractorFp32, IParallelFeatureExtractorFp32
{
    /// <summary>
    /// Gets number of features to extract (feature vector size).
    /// </summary>
    public int FeatureCount { get; protected set; }

    /// <summary>
    /// Gets string annotations (or simply names) of features.
    /// </summary>
    public abstract List<string> FeatureDescriptions { get; }

    /// <summary>
    /// Gets string annotations (or simply names) of delta features (1st order derivatives).
    /// </summary>
    public virtual List<string> DeltaFeatureDescriptions
    {
        get { return FeatureDescriptions.Select(d => "delta_" + d).ToList(); }
    }

    /// <summary>
    /// Gets string annotations (or simply names) of delta-delta features (2nd order derivatives).
    /// </summary>
    public virtual List<string> DeltaDeltaFeatureDescriptions
    {
        get { return FeatureDescriptions.Select(d => "delta_delta_" + d).ToList(); }
    }

    /// <summary>
    /// Gets length of analysis frame (duration in seconds).
    /// </summary>
    public float FrameDuration { get; protected set; }

    /// <summary>
    /// Gets hop length (duration in seconds).
    /// </summary>
    public float HopDuration { get; protected set; }

    /// <summary>
    /// Gets size of analysis frame (number of samples).
    /// </summary>
    public int FrameSize { get; protected set; }

    /// <summary>
    /// Gets hop size (number of samples).
    /// </summary>
    public int HopSize { get; protected set; }

    /// <summary>
    /// Gets expected sampling rate of signals for analysis.
    /// </summary>
    public int SamplingRate { get; protected set; }

    /// <summary>
    /// Size of the block for processing at each step. 
    /// This field is usually set in subclass methods.
    /// </summary>
    protected int _blockSize;

    /// <summary>
    /// Pre-emphasis coefficient.
    /// </summary>
    protected float _preEmphasis;

    /// <summary>
    /// Type of the window function.
    /// </summary>
    protected readonly WindowType _window;

    /// <summary>
    /// Window samples.
    /// </summary>
    protected readonly float[] _windowSamples;

    /// <summary>
    /// Constructs extractor from configuration <paramref name="options"/>.
    /// </summary>
    protected FeatureExtractorFp32(FeatureExtractorOptions options)
    {
        if (options.Errors.Count > 0)
        {
            throw new ArgumentException("Invalid configuration:\r\n" + string.Join("\r\n", options.Errors));
        }

        SamplingRate = options.SamplingRate;

        if (options.FrameSize > 0)  // frame size has priority over frame duration 
        {
            FrameSize = options.FrameSize;
            FrameDuration = (float)FrameSize / SamplingRate;
        }
        else
        {
            FrameDuration = options.FrameDuration;
            FrameSize = (int)MathF.Round(SamplingRate * FrameDuration, MidpointRounding.AwayFromZero);
        }

        if (options.HopSize > 0)  // hop size has priority over hop duration 
        {
            HopSize = options.HopSize;
            HopDuration = (float)HopSize / SamplingRate;
        }
        else
        {
            HopDuration = options.HopDuration;
            HopSize = (int)MathF.Round(SamplingRate * HopDuration, MidpointRounding.AwayFromZero);
        }

        _blockSize = FrameSize;
        _preEmphasis = options.PreEmphasis;
        _window = options.Window;

        if (_window != WindowType.Rectangular)
        {
            _windowSamples = WindowBuilder.OfType(_window, FrameSize);
        }
    }

    /// <summary>
    /// <para>Computes feature vectors from <paramref name="samples"/> and stores them in <paramref name="vectors"/>.</para>
    /// <para>Returns the number of actually computed feature vectors</para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="startSample">Index of the first sample in array for processing</param>
    /// <param name="endSample">Index of the last sample (exclusive) in array for processing</param>
    /// <param name="vectors">Pre-allocated sequence for storing the resulting feature vectors</param>
    public virtual int ComputeFrom(float[] samples, int startSample, int endSample, IList<float[]> vectors)
        => ComputeFrom(samples, startSample, endSample, vectors, null);

    /// <summary>
    /// Fills vectors with one feature vector per frame and returns how many frames were written. A range shorter than one frame writes nothing.
    /// </summary>
    /// <param name="samples">Time samples.</param>
    /// <param name="startSample">Index of the first sample to read.</param>
    /// <param name="endSample">Exclusive end index.</param>
    /// <param name="vectors">Destination list. One slot is written per frame, in order.</param>
    /// <param name="context">Execution context for independent frames. Null follows the ambient scope.</param>
    /// <returns>The number of feature vectors written.</returns>
    /// <exception cref="ArgumentException">endSample is not greater than startSample.</exception>
    public virtual int ComputeFrom(float[] samples, int startSample, int endSample, IList<float[]> vectors, ComputingContext? context = null)
        => ComputeFrom(samples.AsSpan(), startSample, endSample, vectors, context);

    /// <summary>
    /// Computes feature vectors from <paramref name="signal"/> without copying the full sample buffer.
    /// </summary>
    public virtual int ComputeFrom(SignalFp32 signal, int startSample, int endSample, IList<float[]> vectors)
        => ComputeFrom(signal.Samples, startSample, endSample, vectors);

    /// <summary>Context seen by <see cref="ProcessFrame"/> for the frame currently being computed.</summary>
    protected ComputingContext? FrameContext { get; set; }

    /// <summary>
    /// Computes feature vectors from a sample span (shared core for array and <see cref="SignalFp32"/> inputs).
    /// Independent frames follow <paramref name="context"/> when this extractor can be copied per thread.
    /// Each frame is written to its own slot, so parallel completion order does not change the vector order.
    /// </summary>
    protected virtual int ComputeFrom(ReadOnlySpan<float> samples, int startSample, int endSample, IList<float[]> vectors, ComputingContext? context = null)
    {
        Guard.AgainstInvalidRange(startSample, endSample, "starting pos", "ending pos");

        var frameSize = FrameSize;
        var hopSize = HopSize;
        var lastSample = endSample - frameSize;
        if (lastSample < startSample)
            return 0;

        int frameCount = (lastSample - startSample) / hopSize + 1;
        bool frameParallel = IsParallelizable()
            && ComputingContextExecution.UseParallelIndexed(context, frameCount, frameSize);

        if (!frameParallel)
        {
            FrameContext = context;
            return ComputeFrames(samples, startSample, frameCount, hopSize, frameSize, vectors, this);
        }

        float[] data = samples.ToArray();
        var fftContext = SampleKernels.Nested(context, true);
        using var locals = new ThreadLocal<FeatureExtractorFp32>(() => ParallelCopy());
        ComputingContextExecution.ForEach(context, 0, frameCount, frame =>
        {
            FeatureExtractorFp32 extractor = locals.Value!;
            extractor.FrameContext = fftContext;
            int sample = startSample + frame * hopSize;
            var block = new float[extractor._blockSize];
            data.AsSpan(sample, frameSize).CopyTo(block);
            PrepareFrame(data, sample, frameSize, hopSize, block, extractor);
            extractor.ProcessFrame(block, vectors[frame]);
        }, workPerItem: frameSize);
        return frameCount;
    }

    int ComputeFrames(ReadOnlySpan<float> samples, int startSample, int frameCount, int hopSize, int frameSize, IList<float[]> vectors, FeatureExtractorFp32 extractor)
    {
        var block = new float[_blockSize];
        var prevSample = startSample > 0 ? samples[startSample - 1] : 0f;
        for (int frame = 0; frame < frameCount; frame++)
        {
            int sample = startSample + frame * hopSize;
            samples.Slice(sample, frameSize).CopyTo(block);
            for (var k = frameSize; k < block.Length; block[k++] = 0) { }

            if (_preEmphasis > 1e-10f)
            {
                for (var k = 0; k < frameSize; k++)
                {
                    var y = block[k] - prevSample * _preEmphasis;
                    prevSample = block[k];
                    block[k] = y;
                }
                prevSample = samples[sample + hopSize - 1];
            }

            if (_windowSamples != null)
                block.ApplyWindow(_windowSamples);

            extractor.ProcessFrame(block, vectors[frame]);
        }

        return frameCount;
    }

    static void PrepareFrame(float[] samples, int sample, int frameSize, int hopSize, float[] block, FeatureExtractorFp32 extractor)
    {
        for (var k = frameSize; k < block.Length; block[k++] = 0) { }
        if (extractor._preEmphasis > 1e-10f)
        {
            float prevSample = sample > 0 ? samples[sample - 1] : 0f;
            for (var k = 0; k < frameSize; k++)
            {
                float y = block[k] - prevSample * extractor._preEmphasis;
                prevSample = block[k];
                block[k] = y;
            }
        }

        if (extractor._windowSamples != null)
            block.ApplyWindow(extractor._windowSamples);
    }

    /// <summary>
    /// <para>Computes feature vectors from <paramref name="samples"/> and stores them in <paramref name="vectors"/>.</para>
    /// <para>Returns the number of actually computed feature vectors</para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="vectors">Pre-allocated sequence for storing the resulting feature vectors</param>
    public virtual int ComputeFrom(float[] samples, IList<float[]> vectors)
    {
        return ComputeFrom(samples, 0, samples.Length, vectors);
    }

    /// <summary>
    /// <para>Computes feature vectors from <paramref name="samples"/>.</para>
    /// <para>Returns the list of computed feature vectors or empty list, if the number of samples is less than the size of analysis frame.</para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="startSample">Index of the first sample in array for processing</param>
    /// <param name="endSample">Index of the last sample (exclusive) in array for processing</param>
    public virtual List<float[]> ComputeFrom(float[] samples, int startSample, int endSample)
        => ComputeFrom(samples, startSample, endSample, (ComputingContext?)null);

    /// <summary>
    /// Allocates one feature vector per frame, fills them, and returns the list. A range shorter than one frame returns an empty list.
    /// </summary>
    /// <param name="samples">Time samples.</param>
    /// <param name="startSample">Index of the first sample to read.</param>
    /// <param name="endSample">Exclusive end index.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The feature vectors, or an empty list when the range is shorter than one frame.</returns>
    /// <exception cref="ArgumentException">endSample is not greater than startSample.</exception>
    public virtual List<float[]> ComputeFrom(float[] samples, int startSample, int endSample, ComputingContext? context = null)
    {
        Guard.AgainstInvalidRange(startSample, endSample, "starting pos", "ending pos");

        if (endSample - startSample < FrameSize)
        {
            return new List<float[]>();
        }

        var totalCount = (endSample - FrameSize - startSample) / HopSize + 1;

        var featureVectors = new List<float[]>(totalCount);
        for (var i = 0; i < totalCount; i++)
        {
            featureVectors.Add(new float[FeatureCount]);
        }

        ComputeFrom(samples, startSample, endSample, featureVectors, context);

        return featureVectors;
    }

    /// <summary>
    /// Returns time markers (in seconds).
    /// </summary>
    /// <param name="vectorCount">Number of feature vectors</param>
    /// <param name="startFrom">Starting time position (in seconds)</param>
    public virtual List<double> TimeMarkers(int vectorCount, double startFrom = 0)
    {
        return Enumerable.Range(0, vectorCount)
                         .Select(x => startFrom + x * HopDuration)
                         .ToList();
    }
     
    
    /// <summary>
    /// Returns time markers (in seconds).
    /// </summary>
    /// <param name="vectorCount">Number of feature vectors</param>
    /// <param name="startFrom">Starting time position (in seconds)</param>
    public virtual List<float> TimeMarkers(int vectorCount, float startFrom = 0f)
    {
        return Enumerable.Range(0, vectorCount)
                         .Select(x => startFrom + x * HopDuration)
                         .ToList();
    }

    /// <summary>
    /// Processes one frame in block of data at each step 
    /// (in general block can be longer than frame, e.g. zero-padded block for FFT).
    /// </summary>
    /// <param name="block">Block of data</param>
    /// <param name="features">Features (one feature vector) computed in the block</param>
    public abstract void ProcessFrame(float[] block, float[] features);

    /// <summary>
    /// Frame body that receives the execution policy. The default calls <see cref="ProcessFrame(float[], float[])"/>.
    /// </summary>
    protected virtual void ProcessFrame(float[] block, float[] features, ComputingContext? context)
    {
        FrameContext = context;
        ProcessFrame(block, features);
    }

    /// <summary>
    /// <para>Computes feature vectors from <paramref name="samples"/>.</para>
    /// <para>Returns the list of computed feature vectors or empty list, if the number of samples is less than the size of analysis frame.</para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    public List<float[]> ComputeFrom(float[] samples)
    {
        return ComputeFrom(samples, 0, samples.Length);
    }

    /// <summary>
    /// <para>Computes feature vectors from <paramref name="signal"/>.</para>
    /// <para>Returns the list of computed feature vectors or empty list, if the signal length is less than the size of analysis frame.</para>
    /// </summary>
    /// <param name="signal">Input signal</param>
    /// <param name="startSample">Index of the first sample in signal for processing</param>
    /// <param name="endSample">Index of the last sample (exclusive) in signal for processing</param>
    public virtual List<float[]> ComputeFrom(SignalFp32 signal, int startSample, int endSample)
    {
        Guard.AgainstInvalidRange(startSample, endSample, "starting pos", "ending pos");

        if (endSample - startSample < FrameSize)
        {
            return new List<float[]>();
        }

        var totalCount = (endSample - FrameSize - startSample) / HopSize + 1;
        var featureVectors = new List<float[]>(totalCount);
        for (var i = 0; i < totalCount; i++)
        {
            featureVectors.Add(new float[FeatureCount]);
        }

        ComputeFrom(signal, startSample, endSample, featureVectors);
        return featureVectors;
    }

    /// <summary>
    /// <para>Computes feature vectors from <paramref name="signal"/>.</para>
    /// <para>Returns the list of computed feature vectors or empty list, if the signal length is less than the size of analysis frame.</para>
    /// </summary>
    /// <param name="signal">Input signal</param>
    public virtual List<float[]> ComputeFrom(SignalFp32 signal)
    {
        return ComputeFrom(signal, 0, signal.Length);
    }

    /// <summary>
    /// Resets feature extractor.
    /// </summary>
    public virtual void Reset()
    {
    }

    #region parallelization

    /// <summary>
    /// Returns true if the extractor supports parallelization.
    /// </summary>
    public virtual bool IsParallelizable() => false;

    /// <summary>
    /// <para>Creates thread-safe copy of the extractor for parallel computations.</para>
    /// <para>Returns null if the extractor does not support parallelization.</para>
    /// </summary>
    public virtual FeatureExtractorFp32 ParallelCopy() => null;

    /// <summary>
    /// <para>Computes parallelly feature vectors from <paramref name="samples"/>.</para>
    /// <para>Returns chunks of fecture vector lists computed in each separate thread.</para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="startSample">Index of the first sample in array for processing</param>
    /// <param name="endSample">Index of the last sample in array for processing</param>
    /// <param name="parallelThreads">Number of threads (all available processors, by default)</param>
    /// <param name="context">Optional execution policy. When null, uses <see cref="ComputingContext.Resolve"/>.</param>
    public virtual List<float[]>[] ParallelChunksComputeFrom(float[] samples, int startSample, int endSample, int parallelThreads = 0, ComputingContext? context = null)
    {
        if (!IsParallelizable())
        {
            throw new NotImplementedException("Current configuration of the extractor does not support parallel computation");
        }

        var threadCount = ChunkThreadCount(context, endSample - startSample, parallelThreads);
        var chunkSize = (endSample - startSample) / Math.Max(threadCount, 1);

        if (chunkSize < FrameSize)  // don't parallelize too short signals
        {
            return new List<float[]>[] { ComputeFrom(samples, startSample, endSample, context) };
        }

        var extractors = new FeatureExtractorFp32[threadCount];
        extractors[0] = this;
        for (var i = 1; i < threadCount; i++)
        {
            extractors[i] = ParallelCopy();
        }

        // ============== carefully define the sample positions for merging ===============

        var startPositions = new int[threadCount];
        var endPositions = new int[threadCount];

        var hopCount = (chunkSize - FrameSize) / HopSize;

        var lastPosition = startSample - 1;
        for (var i = 0; i < threadCount; i++)
        {
            startPositions[i] = lastPosition + 1;
            endPositions[i] = lastPosition + hopCount * HopSize + FrameSize;
            lastPosition = endPositions[i] - FrameSize;
        }

        endPositions[threadCount - 1] = endSample;

        // =========================== actual parallel computing ===========================

        var featureVectors = new List<float[]>[threadCount];
        bool outerParallel = ComputingContextExecution.UseParallelIndexed(context, threadCount, Math.Max(chunkSize, FrameSize));
        var inner = SampleKernels.Nested(context, outerParallel);

        ComputingContextExecution.ForEach(context, 0, threadCount, i =>
        {
            featureVectors[i] = extractors[i].ComputeFrom(samples, startPositions[i], endPositions[i], inner);
        }, FrameSize);

        return featureVectors;
    }

    /// <summary>
    /// <para>Computes parallelly feature vectors from <paramref name="samples"/>.</para>
    /// <para>Returns the list of computed feature vectors or empty list, if the number of samples is less than the size of analysis frame.</para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="startSample">Index of the first sample in array for processing</param>
    /// <param name="endSample">Index of the last sample in array for processing</param>
    /// <param name="parallelThreads">Number of threads (all available processors, by default)</param>
    /// <param name="context">Optional execution policy. When null, uses <see cref="ComputingContext.Resolve"/>.</param>
    public virtual List<float[]> ParallelComputeFrom(float[] samples, int startSample, int endSample, int parallelThreads = 0, ComputingContext? context = null)
    {
        var chunks = ParallelChunksComputeFrom(samples, startSample, endSample, parallelThreads, context);

        var featureVectors = new List<float[]>();

        foreach (var vectors in chunks)
        {
            featureVectors.AddRange(vectors);
        }

        return featureVectors;
    }

    /// <summary>
    /// <para>Computes parallelly feature vectors from <paramref name="samples"/>.</para>
    /// <para>Returns the list of computed feature vectors or empty list, if the number of samples is less than the size of analysis frame.</para>
    /// </summary>
    /// <param name="samples">Array of samples</param>
    /// <param name="parallelThreads">Number of threads (all available processors, by default)</param>
    /// <param name="context">Optional execution policy. When null, uses <see cref="ComputingContext.Resolve"/>.</param>
    public virtual List<float[]> ParallelComputeFrom(float[] samples, int parallelThreads = 0, ComputingContext? context = null)
    {
        return ParallelComputeFrom(samples, 0, samples.Length, parallelThreads, context);
    }

    /// <summary>
    /// <para>Computes parallelly feature vectors from <paramref name="signal"/>.</para>
    /// <para>Returns the list of computed feature vectors or empty list, if the number of samples is less than the size of analysis frame.</para>
    /// </summary>
    /// <param name="signal">Input signal</param>
    /// <param name="startSample">Index of the first sample in signal for processing</param>
    /// <param name="endSample">Index of the last sample in signal for processing</param>
    /// <param name="parallelThreads">Number of threads (all available processors, by default)</param>
    /// <param name="context">Optional execution policy. When null, uses <see cref="ComputingContext.Resolve"/>.</param>
    public virtual List<float[]> ParallelComputeFrom(SignalFp32 signal, int startSample, int endSample, int parallelThreads = 0, ComputingContext? context = null)
    {
        var chunks = ParallelChunksComputeFrom(signal, startSample, endSample, parallelThreads, context);

        var featureVectors = new List<float[]>();
        foreach (var vectors in chunks)
        {
            featureVectors.AddRange(vectors);
        }

        return featureVectors;
    }

    /// <summary>
    /// <para>Computes parallelly feature vectors from <paramref name="signal"/>.</para>
    /// <para>Returns the list of computed feature vectors or empty list, if the number of samples is less than the size of analysis frame.</para>
    /// </summary>
    /// <param name="signal">Input signal</param>
    /// <param name="parallelThreads">Number of threads (all available processors, by default)</param>
    /// <param name="context">Optional execution policy. When null, uses <see cref="ComputingContext.Resolve"/>.</param>
    public virtual List<float[]> ParallelComputeFrom(SignalFp32 signal, int parallelThreads = 0, ComputingContext? context = null)
    {
        return ParallelComputeFrom(signal, 0, signal.Length, parallelThreads, context);
    }

    /// <summary>
    /// Computes chunks of feature vectors from <paramref name="signal"/> in parallel without copying the full buffer.
    /// </summary>
    /// <param name="context">Optional execution policy. When null, uses <see cref="ComputingContext.Resolve"/>.</param>
    public virtual List<float[]>[] ParallelChunksComputeFrom(SignalFp32 signal, int startSample, int endSample, int parallelThreads = 0, ComputingContext? context = null)
    {
        if (!IsParallelizable())
        {
            throw new NotImplementedException("Current configuration of the extractor does not support parallel computation");
        }

        var threadCount = ChunkThreadCount(context, endSample - startSample, parallelThreads);
        var chunkSize = (endSample - startSample) / Math.Max(threadCount, 1);

        if (chunkSize < FrameSize || threadCount <= 1)
        {
            var single = new float[signal.Length];
            signal.Samples.CopyTo(single);
            return new List<float[]>[] { ComputeFrom(single, startSample, endSample, context) };
        }

        var extractors = new FeatureExtractorFp32[threadCount];
        extractors[0] = this;
        for (var i = 1; i < threadCount; i++)
        {
            extractors[i] = ParallelCopy();
        }

        var startPositions = new int[threadCount];
        var endPositions = new int[threadCount];

        var hopCount = (chunkSize - FrameSize) / HopSize;
        var lastPosition = startSample - 1;
        for (var i = 0; i < threadCount; i++)
        {
            startPositions[i] = lastPosition + 1;
            endPositions[i] = lastPosition + hopCount * HopSize + FrameSize;
            lastPosition = endPositions[i] - FrameSize;
        }

        endPositions[threadCount - 1] = endSample;

        var featureVectors = new List<float[]>[threadCount];
        bool outerParallel = ComputingContextExecution.UseParallelIndexed(context, threadCount, Math.Max(chunkSize, FrameSize));
        var inner = SampleKernels.Nested(context, outerParallel);
        float[] signalSamples = new float[signal.Length];
        signal.Samples.CopyTo(signalSamples);

        ComputingContextExecution.ForEach(context, 0, threadCount, i =>
        {
            featureVectors[i] = extractors[i].ComputeFrom(signalSamples, startPositions[i], endPositions[i], inner);
        }, FrameSize);

        return featureVectors;
    }

    static int ChunkThreadCount(ComputingContext? context, int length, int parallelThreads)
    {
        if (!ComputingContextExecution.UseParallel(context, Math.Max(1, length)))
            return 1;

        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        if (parallelThreads > 0)
            workers = Math.Min(workers, parallelThreads);
        return Math.Max(workers, 1);
    }

    /// <summary>
    /// Forwards to the public parallel overload with a null context, reading every sample.
    /// </summary>
    /// <param name="samples">Time samples.</param>
    /// <param name="parallelThreads">Requested worker count. Zero uses the public overload's default.</param>
    /// <returns>The feature vectors for the whole array.</returns>
    List<float[]> IParallelFeatureExtractorFp32.ParallelComputeFrom(float[] samples, int parallelThreads)
        => ParallelComputeFrom(samples, parallelThreads, context: null);

    /// <summary>
    /// Forwards to the public parallel overload with a null context.
    /// </summary>
    /// <param name="samples">Time samples.</param>
    /// <param name="startSample">Index of the first sample to read.</param>
    /// <param name="endSample">Exclusive end index.</param>
    /// <param name="parallelThreads">Requested worker count. Zero uses the public overload's default.</param>
    /// <returns>The feature vectors for the selected range.</returns>
    /// <exception cref="ArgumentException">endSample is not greater than startSample.</exception>
    List<float[]> IParallelFeatureExtractorFp32.ParallelComputeFrom(float[] samples, int startSample, int endSample, int parallelThreads)
        => ParallelComputeFrom(samples, startSample, endSample, parallelThreads, context: null);

    #endregion
}
