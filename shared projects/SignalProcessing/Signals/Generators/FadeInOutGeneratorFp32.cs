using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals.Generators;

/// <summary>
/// Applies fade-in / fade-out to an underlying sample generator.
/// </summary>
public sealed class FadeInOutGeneratorFp32 : ISampleGeneratorFp32
{
    private readonly ISampleGeneratorFp32 _inner;
    private int _fadeInSampleCount;
    private int _fadeOutSampleCount;
    private int _fadeInIndex;
    private int _fadeOutIndex;
    private int _index;

    /// <summary>
    /// Total length in samples.
    /// </summary>
    public int Length { get; }

    /// <summary>
    /// Sampling rate in Hz.
    /// </summary>
    public float SamplingRate { get; }

    /// <summary>
    /// Is fade-out in progress.
    /// </summary>
    public bool FadeStarted { get; private set; }

    /// <summary>
    /// Is fade-out finished.
    /// </summary>
    public bool FadeFinished => _fadeOutIndex <= 0;

    /// <summary>
    /// Wraps <paramref name="inner"/> generator.
    /// </summary>
    public FadeInOutGeneratorFp32(ISampleGeneratorFp32 inner, int length, float samplingRate)
    {
        _inner = inner;
        Length = length;
        SamplingRate = samplingRate;
        _fadeOutIndex = _fadeOutSampleCount - 1;
    }

    /// <summary>
    /// Sets fade-in duration in seconds.
    /// </summary>
    public FadeInOutGeneratorFp32 FadeIn(double seconds)
    {
        _fadeInSampleCount = (int)(seconds * SamplingRate);
        return this;
    }

    /// <summary>
    /// Sets fade-out duration in seconds.
    /// </summary>
    public FadeInOutGeneratorFp32 FadeOut(double seconds)
    {
        _fadeOutSampleCount = (int)(seconds * SamplingRate);
        _fadeOutIndex = _fadeOutSampleCount - 1;
        return this;
    }

    /// <summary>
    /// Starts fade-out immediately.
    /// </summary>
    public void BeginFadeOut()
    {
        if (_fadeOutSampleCount > 0)
        {
            _fadeOutIndex = _fadeOutSampleCount - 1;
            FadeStarted = true;
        }
    }

    /// <inheritdoc />
    public float NextSample()
    {
        var sample = _inner.NextSample();

        if (FadeStarted || _index++ > Length - _fadeOutSampleCount)
        {
            sample *= (float)_fadeOutIndex-- / _fadeOutSampleCount;
            FadeStarted = !FadeFinished;
        }

        if (_fadeInIndex < _fadeInSampleCount)
        {
            sample *= (float)_fadeInIndex++ / _fadeInSampleCount;
        }

        return sample;
    }

    /// <inheritdoc />
    public void Reset()
    {
        _inner.Reset();
        _index = 0;
        _fadeInIndex = 0;
        _fadeOutIndex = _fadeOutSampleCount - 1;
        FadeStarted = false;
    }

    /// <summary>
    /// The inner generator stays serial. Fade gains are a function of the sample index after <see cref="Reset"/>.
    /// </summary>
    internal bool TryWriteBlock(float[] dst, ComputingContext? context)
    {
        if (!ComputingContextExecution.UseParallelIndexed(context, dst.Length, 2))
            return false;

        for (int i = 0; i < dst.Length; i++)
            dst[i] = _inner.NextSample();

        int fadeInCount = _fadeInSampleCount;
        int fadeOutCount = _fadeOutSampleCount;
        int threshold = Length - fadeOutCount;
        ComputingContextExecution.ForEach(context, 0, dst.Length, i =>
        {
            float sample = dst[i];
            if (fadeOutCount > 0 && i > threshold)
            {
                int outIndex = fadeOutCount - (i - threshold);
                sample *= (float)outIndex / fadeOutCount;
            }
            if (fadeInCount > 0 && i < fadeInCount)
                sample *= (float)i / fadeInCount;
            dst[i] = sample;
        }, 2);

        _index = dst.Length;
        _fadeInIndex = Math.Min(dst.Length, fadeInCount);
        int countOut = 0;
        if (fadeOutCount > 0 && dst.Length - 1 > threshold)
            countOut = dst.Length - 1 - threshold;
        _fadeOutIndex = fadeOutCount - 1 - countOut;
        FadeStarted = countOut > 0 && _fadeOutIndex > 0;
        return true;
    }
}
