using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals.Generators;

/// <summary>
/// Reads samples from a wave table with optional interpolation.
/// </summary>
public class WaveTableGeneratorFp32 : ISampleGeneratorFp32
{
    protected float[] _samples = Array.Empty<float>();
    protected float _stride = 1f;
    protected bool _interpolate;
    protected float _n;

    /// <summary>
    /// Stride through the wave table.
    /// </summary>
    public float Stride
    {
        get => _stride;
        set
        {
            _stride = value;
            _interpolate = MathF.Abs(MathF.Round(value) - value) > 1e-5f;
        }
    }

    /// <summary>
    /// Constructs generator from wave table samples.
    /// </summary>
    public WaveTableGeneratorFp32(float[] samples)
    {
        _samples = samples;
    }

    /// <summary>
    /// Parameterless constructor for subclasses that build their own table.
    /// </summary>
    protected WaveTableGeneratorFp32() { }

    /// <inheritdoc />
    public virtual float NextSample()
    {
        var idx = ((int)_n) % _samples.Length;

        if (_interpolate)
        {
            var frac = _n - (int)_n;
            _n += _stride;
            return _samples[idx] + frac * (_samples[(idx + 1) % _samples.Length] - _samples[idx]);
        }

        _n += _stride;
        return _samples[idx];
    }

    /// <inheritdoc />
    public virtual void Reset() => _n = 0;

    /// <summary>
    /// Fills <paramref name="dst"/> from a reset phase. Parallel playback uses the index formula; Karplus-Strong stays serial.
    /// </summary>
    internal bool TryWriteBlock(float[] dst, ComputingContext? context)
    {
        if (this is KarplusStrongGeneratorFp32 || _samples.Length == 0)
            return false;
        if (!ComputingContextExecution.UseParallelIndexed(context, dst.Length, 4))
            return false;

        float stride = _stride;
        bool interpolate = _interpolate;
        float[] samples = _samples;
        int n = samples.Length;
        ComputingContextExecution.ForEach(context, 0, dst.Length, i =>
        {
            float pos = i * stride;
            int idx = (int)pos % n;
            if (interpolate)
            {
                float frac = pos - (int)pos;
                int next = (idx + 1) % n;
                dst[i] = samples[idx] + frac * (samples[next] - samples[idx]);
            }
            else
            {
                dst[i] = samples[idx];
            }
        }, 4);
        _n = dst.Length * stride;
        return true;
    }
}
