using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary><see cref="Signal{T}"/> counterparts of <see cref="SignalExtensionsFp32"/>.</summary>
public static class SignalExtensions
{
    /// <summary>Copy of the first <paramref name="count"/> samples.</summary>
    public static Signal<T> First<T>(this Signal<T> signal, int count)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return signal.CloneRange(0, count);
    }

    /// <summary>Copy of the last <paramref name="count"/> samples.</summary>
    public static Signal<T> Last<T>(this Signal<T> signal, int count)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return signal.CloneRange(signal.Length - count, count);
    }

    /// <summary>Scales samples in place.</summary>
    public static void Amplify<T>(this Signal<T> signal, T coefficient)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var samples = signal.Samples;
        for (int i = 0; i < samples.Length; i++)
            samples[i] *= coefficient;
        signal.NotifySamplesModified();
    }

    /// <summary>Reverses samples in place.</summary>
    public static void Reverse<T>(this Signal<T> signal)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var samples = signal.Samples;
        for (int i = 0, j = samples.Length - 1; i < j; i++, j--)
            (samples[i], samples[j]) = (samples[j], samples[i]);
        signal.NotifySamplesModified();
    }

    /// <summary>Full-wave rectify. Samples are independent.</summary>
    public static void FullRectify<T>(this Signal<T> signal, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var data = signal.Samples.ToArray();
        ComputingContextExecution.ForEach(context, 0, data.Length, i => data[i] = T.Abs(data[i]));
        data.CopyTo(signal.Samples);
        signal.NotifySamplesModified();
    }

    /// <summary>Half-wave rectify. Samples are independent.</summary>
    public static void HalfRectify<T>(this Signal<T> signal, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var data = signal.Samples.ToArray();
        ComputingContextExecution.ForEach(context, 0, data.Length, i =>
        {
            if (data[i] < T.Zero)
                data[i] = T.Zero;
        });
        data.CopyTo(signal.Samples);
        signal.NotifySamplesModified();
    }

    /// <summary>Attenuates samples in place.</summary>
    public static void Attenuate<T>(this Signal<T> signal, T coefficient)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (coefficient <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(coefficient));
        signal.Amplify(T.One / coefficient);
    }

    /// <summary>Normalizes by the maximum absolute sample.</summary>
    public static void NormalizeMax<T>(this Signal<T> signal, int bitsPerSample = 0)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T max = T.Zero;
        var samples = signal.Samples;
        for (int i = 0; i < samples.Length; i++)
        {
            T abs = T.Abs(samples[i]);
            if (abs > max)
                max = abs;
        }

        if (max < T.CreateTruncating(1e-10))
            return;
        T norm = T.One / max;
        if (bitsPerSample > 0)
            norm *= T.CreateTruncating(1.0 - 1.0 / Math.Pow(2, bitsPerSample));
        signal.Amplify(norm);
    }

    /// <summary>Delayed copy.</summary>
    public static Signal<T> Delay<T>(this Signal<T> signal, int delay)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int length = signal.Length;
        if (delay <= 0)
        {
            delay = -delay;
            if (delay >= length)
                throw new ArgumentOutOfRangeException(nameof(delay));
            return Signal<T>.FromCopy(signal.Samples.Slice(delay, length - delay), signal.SamplingRate);
        }

        var shifted = new T[length + delay];
        signal.Samples.CopyTo(shifted.AsSpan(delay));
        return Signal<T>.FromCopy(shifted, signal.SamplingRate);
    }

    /// <summary>Concatenates two signals with the same sampling rate.</summary>
    public static Signal<T> Concatenate<T>(this Signal<T> signal1, Signal<T> signal2)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (signal1.SamplingRate != signal2.SamplingRate)
            throw new ArgumentException("Sampling rates must match.");
        var output = new T[signal1.Length + signal2.Length];
        signal1.Samples.CopyTo(output.AsSpan(0, signal1.Length));
        signal2.Samples.CopyTo(output.AsSpan(signal1.Length));
        return Signal<T>.FromCopy(output, signal1.SamplingRate);
    }

    /// <summary>Repeats the signal.</summary>
    public static Signal<T> Repeat<T>(this Signal<T> signal, int n)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(n);
        var output = new T[signal.Length * n];
        for (int i = 0; i < n; i++)
            signal.Samples.CopyTo(output.AsSpan(i * signal.Length, signal.Length));
        return Signal<T>.FromCopy(output, signal.SamplingRate);
    }

    /// <summary>Complex signal with zero imaginary parts.</summary>
    public static ComplexDiscreteSignal<T> ToComplex<T>(this Signal<T> signal)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var real = signal.Samples.ToArray();
        return new ComplexDiscreteSignal<T>((int)signal.SamplingRate, real);
    }

    /// <summary>Adds two signals, broadcasting the shorter one.</summary>
    public static Signal<T> Superimpose<T>(this Signal<T> signal1, Signal<T> signal2)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (signal1.SamplingRate != signal2.SamplingRate)
            throw new ArgumentException("Sampling rates must match.");
        Signal<T> longer = signal1.Length >= signal2.Length ? signal1 : signal2;
        Signal<T> shorter = ReferenceEquals(longer, signal1) ? signal2 : signal1;
        var result = longer.Clone();
        for (int i = 0; i < shorter.Length; i++)
            result.Samples[i] += shorter.Samples[i];
        result.NotifySamplesModified();
        return result;
    }

    /// <summary>Subtracts the second signal from the first, broadcasting the shorter one.</summary>
    public static Signal<T> Subtract<T>(this Signal<T> signal1, Signal<T> signal2)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (signal1.SamplingRate != signal2.SamplingRate)
            throw new ArgumentException("Sampling rates must match.");
        int length = Math.Max(signal1.Length, signal2.Length);
        var output = new T[length];
        for (int i = 0; i < length; i++)
        {
            T a = i < signal1.Length ? signal1.Samples[i] : T.Zero;
            T b = i < signal2.Length ? signal2.Samples[i] : T.Zero;
            output[i] = a - b;
        }

        return Signal<T>.FromCopy(output, signal1.SamplingRate);
    }

    /// <summary>Linear fade-in.</summary>
    public static void FadeIn<T>(this Signal<T> signal, double duration)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int count = Math.Min(signal.Length, (int)(signal.SamplingRate * duration));
        for (int i = 0; i < count; i++)
            signal.Samples[i] *= T.CreateTruncating(i / (double)count);
        signal.NotifySamplesModified();
    }

    /// <summary>Linear fade-in.</summary>
    public static void FadeIn<T>(this Signal<T> signal, TimeSpan duration)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => signal.FadeIn(duration.TotalSeconds);

    /// <summary>Linear fade-out.</summary>
    public static void FadeOut<T>(this Signal<T> signal, double duration)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int count = Math.Min(signal.Length, (int)(signal.SamplingRate * duration));
        int start = signal.Length - count;
        for (int i = 0; i < count; i++)
            signal.Samples[start + i] *= T.CreateTruncating(1.0 - i / (double)count);
        signal.NotifySamplesModified();
    }

    /// <summary>Linear fade-out.</summary>
    public static void FadeOut<T>(this Signal<T> signal, TimeSpan duration)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => signal.FadeOut(duration.TotalSeconds);

    /// <summary>Linear crossfade.</summary>
    public static Signal<T> Crossfade<T>(this Signal<T> signal1, Signal<T> signal2, double duration)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (signal1.SamplingRate != signal2.SamplingRate)
            throw new ArgumentException("Sampling rates must match.");
        int fade = Math.Min(Math.Min(signal1.Length, signal2.Length), (int)(signal1.SamplingRate * duration));
        var output = new T[signal1.Length + signal2.Length - fade];
        signal1.Samples.CopyTo(output);
        int overlap = signal1.Length - fade;
        for (int i = 0; i < fade; i++)
        {
            T t = T.CreateTruncating(i / (double)Math.Max(fade, 1));
            output[overlap + i] = signal1.Samples[overlap + i] * (T.One - t) + signal2.Samples[i] * t;
        }

        signal2.Samples.Slice(fade).CopyTo(output.AsSpan(signal1.Length));
        return Signal<T>.FromCopy(output, signal1.SamplingRate);
    }

    /// <summary>Linear crossfade.</summary>
    public static Signal<T> Crossfade<T>(this Signal<T> signal1, Signal<T> signal2, TimeSpan duration)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => signal1.Crossfade(signal2, duration.TotalSeconds);

    /// <summary>Average energy of a fragment.</summary>
    public static T Energy<T>(this Signal<T> signal, int startPos, int endPos)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => signal[startPos, endPos - startPos, throwException: true]!.Value.AverageEnergy;

    /// <summary>RMS of a fragment.</summary>
    public static T Rms<T>(this Signal<T> signal, int startPos, int endPos)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => signal[startPos, endPos - startPos, throwException: true]!.Value.Rms;

    /// <summary>Zero-crossing rate of a fragment.</summary>
    public static T ZeroCrossingRate<T>(this Signal<T> signal, int startPos, int endPos)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => signal[startPos, endPos - startPos, throwException: true]!.Value.ZeroCrossingRate;

    /// <summary>Entropy of a fragment.</summary>
    public static T Entropy<T>(this Signal<T> signal, int startPos, int endPos, int binCount = 32)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => signal[startPos, endPos - startPos, throwException: true]!.Value.GetEntropy(binCount);
}
