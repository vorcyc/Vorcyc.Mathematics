using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Filters;

/// <summary>
/// Represents Wiener filter. 
/// Implementation is identical to scipy.signal.wiener().
/// </summary>
public class WienerFilterFp32 : IFilterFp32, IOnlineFilterFp32
{
    /// <summary>
    /// Size of the Wiener filter.
    /// </summary>
    private readonly int _size;

    /// <summary>
    /// Estimated noise power.
    /// </summary>
    private readonly float _noise;

    /// <summary>
    /// Constructs <see cref="WienerFilterFp32"/> of given <paramref name="size"/>.
    /// </summary>
    /// <param name="size">Size of the Wiener filter</param>
    /// <param name="noise">Estimated noise power</param>
    public WienerFilterFp32(int size = 3, float noise = 0.0f)
    {
        Guard.AgainstEvenNumber(size, "The size of the filter");

        _size = size;
        _noise = noise;

        _buf = new float[_size];

        // to mimic scipy.signal.wiener()
        // feed Size / 2 zeros first
        _n = _size / 2;
    }

    /// <summary>
    /// Applies filter to entire <paramref name="signal"/> and returns new filtered signal.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="method">Filtering method</param>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
        => ApplyTo(signal, method, null);

    /// <summary>
    /// Filters every sample from a local mean and variance. Samples outside the signal count as zero, and the sums are still divided by the window size. When the variance is below the noise estimate the output is the mean; otherwise it is the mean plus the previous sample's deviation scaled by 1 minus noise over variance. method is not used.
    /// </summary>
    /// <param name="signal">Signal to filter.</param>
    /// <param name="method">Accepted for the filter interface. This method does not branch on it.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>A new filtered signal at the same sampling rate.</returns>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method, ComputingContext? context = null)
    {
        var output = new float[signal.Length];
        int half = _size / 2;
        int length = signal.Length;
        var samples = signal.Samples.ToArray();
        ComputingContextExecution.ForEach(context, 0, length, j =>
        {
            int current = half + j;
            float SampleAt(int insertion)
            {
                if (insertion < 0)
                    return 0f;
                return insertion < length ? samples[insertion] : 0f;
            }

            int inserted = current + 1;
            float mu = 0f;
            float sigma = 0f;
            int present = Math.Min(inserted, _size);
            for (int offset = 0; offset < present; offset++)
            {
                float value = SampleAt(current - offset);
                mu += value;
                sigma += value * value;
            }

            mu /= _size;
            sigma /= _size;
            sigma -= mu * mu;
            float prevSample = inserted <= 1 ? 0f : SampleAt(current - 1);
            output[j] = sigma < _noise ? mu : (mu + (prevSample - mu) * (1 - _noise / sigma));
        }, workPerItem: _size);

        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }

    /// <summary>
    /// Processes one sample.
    /// </summary>
    /// <param name="sample">Input sample</param>
    public float Process(float sample)
    {
        if (_n == _buf.Length)      // some kind of a circular buffer
        {
            _n = 0;
        }

        _buf[_n] = sample;

        var mu = 0.0f;
        for (var i = 0; i < _size; i++)
        {
            mu += _buf[i];
        }
        mu /= _size;

        var sigma = 0.0f;
        for (var i = 0; i < _size; i++)
        {
            sigma += _buf[i] * _buf[i];
        }
        sigma /= _size;
        sigma -= mu * mu;

        var prevSample = _n > 0 ? _buf[_n - 1] : _buf[_size - 1];
        _n++;

        return sigma < _noise ? mu : (mu + (prevSample - mu) * (1 - _noise / sigma));
    }

    /// <summary>
    /// Resets filter.
    /// </summary>
    public void Reset()
    {
        _n = _size / 2;

        for (var i = 0; i < _buf.Length; i++)
        {
            _buf[i] = 0;
        }
    }

    private int _n;

    private readonly float[] _buf;
}
