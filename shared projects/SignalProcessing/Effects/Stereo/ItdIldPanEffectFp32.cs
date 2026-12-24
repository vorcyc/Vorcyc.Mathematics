using Vorcyc.Mathematics.SignalProcessing.Filters.BiQuad;

namespace Vorcyc.Mathematics.SignalProcessing.Effects.Stereo;

/// <summary>
/// Represents stereo pan audio effect based on ITD-ILD
/// (Interaural Time Difference - Interaural Level Difference).
/// </summary>
public class ItdIldPanEffectFp32 : StereoEffectFp32
{
    /// <summary>
    /// Speed of sound.
    /// </summary>
    const float SpeedOfSound = 340;

    /// <summary>
    /// Constant pi/2.
    /// </summary>
    const float Pi2 = ConstantsFp32.Pi_2;

    // Stored parameters for deferred initialization
    private int _samplingRate;
    private float _headRadius;
    private float _panValue;
    private InterpolationMode _interpolationMode;
    private double _reserveDelaySeconds;

    /// <summary>
    /// Gets head radius.
    /// </summary>
    public float HeadRadius => _headRadius;

    /// <summary>
    /// Head factor.
    /// </summary>
    private float _headFactor;

    /// <summary>
    /// ITD delay lines.
    /// </summary>
    private FractionalDelayLine? _itdDelayLeft, _itdDelayRight;

    /// <summary>
    /// ILD filters.
    /// </summary>
    private BiQuadFilterFp32? _ildFilterLeft, _ildFilterRight;

    /// <summary>
    /// Time delays (in seconds).
    /// </summary>
    private double _delayLeft, _delayRight;

    /// <summary>
    /// Gets or sets pan.
    /// </summary>
    public float Pan
    {
        get => _panValue;
        set
        {
            _panValue = value;

            if (_itdDelayLeft == null || _ildFilterLeft == null)
                return;  // Not initialized yet

            // update ITD parameters

            var phi = _panValue * Pi2;

            _delayLeft = Itd(phi + Pi2);
            _delayRight = Itd(phi - Pi2);

            // update ILD parameters

            var alphaL = 1 + MathF.Cos(phi + Pi2);
            var alphaR = 1 + MathF.Cos(phi - Pi2);

            _ildFilterLeft.Change(_headFactor + alphaL, _headFactor - alphaL, 0, _headFactor + 1, _headFactor - 1, 0);
            _ildFilterRight!.Change(_headFactor + alphaR, _headFactor - alphaR, 0, _headFactor + 1, _headFactor - 1, 0);
        }
    }

    /// <summary>
    /// Interaural Time Difference.
    /// </summary>
    /// <param name="angle">Angle</param>
    private float Itd(float angle)
    {
        if (Math.Abs(angle) < Pi2)
        {
            return _headFactor * (1 - MathF.Cos(angle));
        }
        else
        {
            return _headFactor * (Math.Abs(angle) + 1 - Pi2);
        }
    }

    /// <summary>
    /// Constructs <see cref="ItdIldPanEffectFp32"/> with deferred sampling rate initialization.
    /// Call <see cref="SetSamplingRate"/> before using.
    /// </summary>
    /// <param name="pan">Pan</param>
    /// <param name="interpolationMode">Interpolation mode for fractional delay line</param>
    /// <param name="reserveDelay">Max delay (in seconds) for reserving the size of delay line</param>
    /// <param name="headRadius">Head radius</param>
    public ItdIldPanEffectFp32(float pan,
                           InterpolationMode interpolationMode = InterpolationMode.Linear,
                           double reserveDelay = 0.005/*seconds*/,
                           float headRadius = 8.5e-2f)
    {
        _headRadius = headRadius;
        _headFactor = _headRadius / SpeedOfSound;
        _panValue = pan;
        _interpolationMode = interpolationMode;
        _reserveDelaySeconds = reserveDelay;
        _samplingRate = 0;
    }

    /// <summary>
    /// Constructs <see cref="ItdIldPanEffectFp32"/> with immediate sampling rate.
    /// </summary>
    /// <param name="samplingRate">Sampling rate</param>
    /// <param name="pan">Pan</param>
    /// <param name="interpolationMode">Interpolation mode for fractional delay line</param>
    /// <param name="reserveDelay">Max delay (in seconds) for reserving the size of delay line</param>
    /// <param name="headRadius">Head radius</param>
    public ItdIldPanEffectFp32(int samplingRate,
                           float pan,
                           InterpolationMode interpolationMode = InterpolationMode.Linear,
                           double reserveDelay = 0.005/*seconds*/,
                           float headRadius = 8.5e-2f)
        : this(pan, interpolationMode, reserveDelay, headRadius)
    {
        SetSamplingRate(samplingRate);
    }

    /// <summary>
    /// Sets sampling rate and initializes delay lines and filters.
    /// </summary>
    public override void SetSamplingRate(int samplingRate)
    {
        _samplingRate = samplingRate;

        _itdDelayLeft = new FractionalDelayLine(samplingRate, _reserveDelaySeconds, _interpolationMode);
        _itdDelayRight = new FractionalDelayLine(samplingRate, _reserveDelaySeconds, _interpolationMode);

        _ildFilterLeft = new BiQuadFilterFp32(1, 0, 0, 0, 0, 0);
        _ildFilterRight = new BiQuadFilterFp32(1, 0, 0, 0, 0, 0);

        Pan = _panValue;  // Update filters with pan value
    }

    /// <summary>
    /// Processes one sample in each of two channels : [ input left , input right ] -> [ output left , output right ].
    /// </summary>
    /// <param name="left">Input sample in left channel</param>
    /// <param name="right">Input sample in right channel</param>
    public override void Process(ref float left, ref float right)
    {
        if (_itdDelayLeft == null || _itdDelayRight == null || _ildFilterLeft == null || _ildFilterRight == null)
            throw new InvalidOperationException("Sampling rate not set. Call SetSamplingRate first.");

        var leftIn = left;
        var rightIn = right;

        // ITD (Interaural Time Difference)

        _itdDelayLeft.Write(left);
        _itdDelayRight.Write(right);

        left = _itdDelayLeft.Read(_delayLeft * _samplingRate);
        right = _itdDelayRight.Read(_delayRight * _samplingRate);

        // ILD (Interaural Level Difference)

        left = _ildFilterLeft.Process(left);
        right = _ildFilterRight.Process(right);

        // Wet/dry mixing (if necessary)

        left = leftIn * Dry + left * Wet;
        right = rightIn * Dry + right * Wet;
    }

    /// <summary>
    /// Resets effect.
    /// </summary>
    public override void Reset()
    {
        _itdDelayLeft?.Reset();
        _itdDelayRight?.Reset();
        _ildFilterLeft?.Reset();
        _ildFilterRight?.Reset();
    }
}
