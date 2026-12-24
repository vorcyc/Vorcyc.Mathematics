using System.Numerics;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>
/// Index-based waveforms in <typeparamref name="T"/>. One formula serves <see cref="SignalFp32"/> and <see cref="Signal{T}"/>.
/// </summary>
/// <remarks>
/// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from computing those steps in <c>double</c> and then casting. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public static class Waveform
{
    /// <summary>Writes one waveform into <paramref name="samples"/>. Independent samples follow <paramref name="context"/>; noise recurrences stay in order.</summary>
    public static void Fill<T>(
        T[] samples,
        double samplingRate,
        WaveShape shape,
        double frequency,
        Behaviour behaviour = Behaviour.Replace,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Length == 0)
            return;

        T rate = T.CreateTruncating(samplingRate);
        T freq = T.CreateTruncating(frequency);
        switch (shape)
        {
            case WaveShape.Sine:
                FillTone(samples, rate, freq, sine: true, behaviour, context);
                break;
            case WaveShape.Cosine:
                FillTone(samples, rate, freq, sine: false, behaviour, context);
                break;
            case WaveShape.Square:
                FillSquare(samples, rate, freq, behaviour, context);
                break;
            case WaveShape.Sawtooth:
                FillSaw(samples, rate, freq, behaviour, context);
                break;
            case WaveShape.Triangle:
                FillTriangle(samples, rate, freq, behaviour, context);
                break;
            case WaveShape.Chirp:
                FillChirp(samples, rate, freq, behaviour, context);
                break;
            case WaveShape.Pulse:
                FillPulse(samples, rate, freq, behaviour, context);
                break;
            case WaveShape.Ramp:
                FillRamp(samples, behaviour, context);
                break;
            case WaveShape.Sinc:
                FillSinc(samples, rate, freq, behaviour, context);
                break;
            case WaveShape.WhiteNoise:
                FillWhite(samples, behaviour);
                break;
            case WaveShape.PinkNoise:
                FillPink(samples, behaviour);
                break;
            case WaveShape.RedNoise:
                FillRed(samples, behaviour);
                break;
            case WaveShape.Awgn:
                FillAwgn(samples, behaviour);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(shape), shape, null);
        }
    }

    static void FillTone<T>(T[] samples, T rate, T freq, bool sine, Behaviour behaviour, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T omega = T.CreateChecked(2) * T.Pi * freq / rate;
        Each(samples, context, i =>
        {
            T angle = omega * T.CreateTruncating(i);
            return sine ? T.Sin(angle) : T.Cos(angle);
        }, behaviour);
    }

    static void FillSquare<T>(T[] samples, T rate, T freq, Behaviour behaviour, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T period = rate / freq;
        if (period < T.One)
            period = T.One;
        T half = period / T.CreateChecked(2);
        Each(samples, context, i =>
        {
            T x = T.CreateTruncating(i) % period;
            return x < half ? T.One : -T.One;
        }, behaviour);
    }

    static void FillSaw<T>(T[] samples, T rate, T freq, Behaviour behaviour, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T increment = freq / rate;
        T half = T.CreateChecked(0.5);
        T two = T.CreateChecked(2);
        Each(samples, context, i =>
        {
            T phase = T.CreateTruncating(i) * increment;
            return two * (phase - T.Floor(phase + half));
        }, behaviour);
    }

    static void FillTriangle<T>(T[] samples, T rate, T freq, Behaviour behaviour, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T increment = freq / rate;
        T half = T.CreateChecked(0.5);
        T two = T.CreateChecked(2);
        Each(samples, context, i =>
        {
            T phase = T.CreateTruncating(i) * increment;
            return two * T.Abs(two * (phase - T.Floor(phase + half))) - T.One;
        }, behaviour);
    }

    static void FillChirp<T>(T[] samples, T rate, T freq, Behaviour behaviour, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T start = T.Max(freq, T.Zero);
        T nyquist = rate * T.CreateChecked(0.5);
        T end = T.Min(T.Max(start * T.CreateChecked(10), start + T.One), nyquist * T.CreateChecked(0.45));
        T length = T.CreateTruncating(Math.Max(samples.Length, 1));
        T k = (end - start) / length;
        T twoPi = T.CreateChecked(2) * T.Pi;
        Each(samples, context, i =>
        {
            T n = T.CreateTruncating(i);
            return T.Cos(twoPi * (start / rate + k * n) * n / rate);
        }, behaviour);
    }

    static void FillPulse<T>(T[] samples, T rate, T freq, Behaviour behaviour, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T safe = freq > T.Zero ? freq : T.CreateTruncating(1e-6);
        T period = T.One / safe;
        int periodSamples = Math.Max(1, int.CreateTruncating(period * rate));
        int pulseSamples = int.CreateTruncating(period * T.CreateChecked(0.5) * rate);
        Each(samples, context, i => (i % periodSamples) <= pulseSamples ? T.One : -T.One, behaviour);
    }

    static void FillRamp<T>(T[] samples, Behaviour behaviour, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T slope = T.CreateChecked(2) / T.CreateTruncating(Math.Max(samples.Length - 1, 1));
        Each(samples, context, i => slope * T.CreateTruncating(i) - T.One, behaviour);
    }

    static void FillSinc<T>(T[] samples, T rate, T freq, Behaviour behaviour, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T f = T.Max(freq, T.Zero);
        Each(samples, context, i =>
        {
            T sinc = Sinc(T.CreateTruncating(i) * f / rate);
            return -T.One + T.CreateChecked(2) * sinc;
        }, behaviour);
    }

    static void FillWhite<T>(T[] samples, Behaviour behaviour)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        for (int i = 0; i < samples.Length; i++)
        {
            T value = T.CreateTruncating(2d * System.Random.Shared.NextSingle()) - T.One;
            Blend(samples, i, value, behaviour);
        }
    }

    static void FillPink<T>(T[] samples, Behaviour behaviour)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T b0 = T.Zero, b1 = T.Zero, b2 = T.Zero, b3 = T.Zero, b4 = T.Zero, b5 = T.Zero, b6 = T.Zero;
        T c0 = C<T>(0.99886f), c1 = C<T>(0.99332f), c2 = C<T>(0.96900f), c3 = C<T>(0.86650f);
        T c4 = C<T>(0.55000f), c5 = C<T>(-0.7616f);
        T k0 = C<T>(0.0555179f), k1 = C<T>(0.0750759f), k2 = C<T>(0.1538520f), k3 = C<T>(0.3104856f);
        T k4 = C<T>(0.5329522f), k5 = C<T>(0.0168980f), k6 = C<T>(0.5362f), k7 = C<T>(0.115926f), gain = C<T>(0.11f);
        for (int i = 0; i < samples.Length; i++)
        {
            T white = T.CreateTruncating(2d * System.Random.Shared.NextSingle()) - T.One;
            b0 = c0 * b0 + white * k0;
            b1 = c1 * b1 + white * k1;
            b2 = c2 * b2 + white * k2;
            b3 = c3 * b3 + white * k3;
            b4 = c4 * b4 + white * k4;
            b5 = c5 * b5 - white * k5;
            T pink = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * k6) * gain;
            b6 = white * k7;
            Blend(samples, i, pink, behaviour);
        }
    }

    static void FillRed<T>(T[] samples, Behaviour behaviour)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T prev = T.Zero;
        T leak = C<T>(0.02f);
        T norm = C<T>(1.02f);
        T gain = C<T>(3.5f);
        for (int i = 0; i < samples.Length; i++)
        {
            T white = T.CreateTruncating(2d * System.Random.Shared.NextSingle()) - T.One;
            prev = (prev + leak * white) / norm;
            Blend(samples, i, prev * gain, behaviour);
        }
    }

    static void FillAwgn<T>(T[] samples, Behaviour behaviour)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T sigma = T.CreateChecked(0.25);
        var random = new System.Random();
        for (int i = 0; i < samples.Length; i++)
        {
            double draw = random.NextDouble();
            double u1 = draw < 1e-12 ? 1e-12 : draw;
            double u2 = random.NextDouble();
            T radius = T.Sqrt(T.CreateTruncating(-2d * double.Log(u1)));
            T theta = T.CreateTruncating(2d * double.Pi * u2);
            Blend(samples, i, radius * T.Cos(theta) * sigma, behaviour);
        }
    }

    static void Each<T>(T[] samples, ComputingContext? context, Func<int, T> value, Behaviour behaviour)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ComputingContextExecution.ForEach(context, 0, samples.Length, i => Blend(samples, i, value(i), behaviour), workPerItem: 8);
    }

    static void Blend<T>(T[] samples, int index, T sample, Behaviour behaviour)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        switch (behaviour)
        {
            case Behaviour.ElementWiseAdd:
                samples[index] += sample;
                break;
            case Behaviour.ElementWiseSubtract:
                samples[index] -= sample;
                break;
            case Behaviour.ElementWiseMultiply:
                samples[index] *= sample;
                break;
            case Behaviour.ElementWiseDivide:
                samples[index] /= sample;
                break;
            default:
                samples[index] = sample;
                break;
        }
    }

    static T Sinc<T>(T x)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => T.Abs(x) > T.CreateTruncating(1e-20) ? T.Sin(T.Pi * x) / (T.Pi * x) : T.One;

    static T C<T>(float value)
        where T : INumberBase<T>
        => T.CreateTruncating((double)value);
}
