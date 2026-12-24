using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;
/// <summary>
/// How a generated waveform is combined with the samples already in the signal.
/// </summary>
public enum Behaviour
{
    /// <summary>
    /// Replaces each existing sample with the generated value.
    /// </summary>
    Replace,
    /// <summary>
    /// Adds the generated value to each sample.
    /// </summary>
    ElementWiseAdd,
    /// <summary>
    /// Subtracts the generated value from each sample.
    /// </summary>
    ElementWiseSubtract,
    /// <summary>
    /// Multiplies each sample by the generated value.
    /// </summary>
    ElementWiseMultiply,
    /// <summary>
    /// Divides each sample by the generated value.
    /// </summary>
    ElementWiseDivide,
}
/// <summary>
/// Waveform produced by the signal generators.
/// </summary>
public enum WaveShape
{
    /// <summary>
    /// Sine wave.
    /// </summary>
    Sine,
    /// <summary>
    /// Cosine wave.
    /// </summary>
    Cosine,
    /// <summary>
    /// Square wave.
    /// </summary>
    Square,
    /// <summary>
    /// Sawtooth wave.
    /// </summary>
    Sawtooth,
    /// <summary>
    /// Triangle wave.
    /// </summary>
    Triangle,
    /// <summary>
    /// White noise.
    /// </summary>
    WhiteNoise,
    /// <summary>
    /// Pink noise.
    /// </summary>
    PinkNoise,
    /// <summary>
    /// Linear frequency chirp (sweep). <c>frequency</c> is the start frequency;
    /// end frequency defaults to <c>min(frequency×10, 0.45×Nyquist)</c>.
    /// </summary>
    Chirp,
    /// <summary>
    /// Periodic pulse train. <c>frequency</c> is the pulse rate (period = 1/f);
    /// duty cycle defaults to 50%.
    /// </summary>
    Pulse,
    /// <summary>
    /// Linear ramp from -1 to +1 over the signal length. <c>frequency</c> is ignored.
    /// </summary>
    Ramp,
    /// <summary>
    /// Scaled sinc. <c>frequency</c> controls the sinc width (same as <see cref="Generators.SincGeneratorFp32.Frequency"/>).
    /// </summary>
    Sinc,
    /// <summary>
    /// Red (Brownian) noise. <c>frequency</c> is ignored.
    /// </summary>
    RedNoise,
    /// <summary>
    /// Additive white Gaussian noise (AWGN). <c>frequency</c> is ignored.
    /// </summary>
    Awgn,
}
/// <summary>
/// Provides extension methods for generating and applying various waveforms and noise types to time-domain signals.
/// </summary>
/// <remarks>This static class contains methods that extend the functionality of time-domain signal objects,
/// enabling the generation of standard waveforms such as sine, cosine, square, sawtooth, triangle, as well as white and
/// pink noise. The generated signals can be applied to the target signal using different element-wise operations, such
/// as replacement, addition, subtraction, multiplication, or division. These methods are intended for use in digital
/// signal processing scenarios where programmatic waveform synthesis or signal manipulation is required.</remarks>
public static class SignalGeneratingExtension
{
    /// <summary>
    /// Generates a waveform of the specified shape and frequency, and applies it to the signal using the specified
    /// behavior.
    /// </summary>
    /// <remarks>The method modifies the samples of the provided signal in place according to the specified behavior.
    /// <remarks>
    /// When using noise shapes, the frequency parameter may be ignored.
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    /// <param name="signal">The signal to which the generated waveform will be applied.</param>
    /// <param name="shape">The shape of the waveform to generate (sine, cosine, square, sawtooth, triangle,
    /// white/pink/red noise, AWGN, chirp, pulse, ramp, sinc).</param>
    /// <param name="frequency">The frequency of the waveform to generate, in hertz. The interpretation of this value depends on the waveform shape.</param>
    /// <param name="behaviour">The behavior that determines how the generated waveform is combined with the existing signal. Defaults to <see
    /// cref="Behaviour.Replace"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="shape"/> is not a valid <see cref="WaveShape"/> value.</exception>
    /// <remarks>
    /// <para>Calls <see cref="Waveform.Fill{T}"/> with <c>T = float</c>.</para>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from a double phase cast back to <c>float</c>. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// </remarks>
    public static void GenerateWave(this ISingleThreadTimeDomainSignalFp32 signal, WaveShape shape, float frequency, Behaviour behaviour = Behaviour.Replace, ComputingContext? context = null)
    {
        if (signal is SignalFp32 signal32)
        {
            float[] live = signal32.UnderlyingBuffer;
            if (live.Length == signal32.Length)
            {
                Waveform.Fill(live, signal.SamplingRate, shape, frequency, behaviour, context);
                signal.NotifySamplesModified();
                return;
            }
        }

        float[] data = signal.Samples.ToArray();
        Waveform.Fill(data, signal.SamplingRate, shape, frequency, behaviour, context);
        data.AsSpan().CopyTo(signal.Samples);
        signal.NotifySamplesModified();
    }
    //public static void GenerateWave(this IModifiableTimeDomainSignalFp32 signal, WaveShape shape, float frequency, Behaviour behaviour = Behaviour.Replace)
    //{
    //    Action<int, float> action = null;
    //    switch (behaviour)
    //    {
    //        case Behaviour.Replace:
    //            using (var view = signal.Samples)
    //            {
    //                action = (index, sample) => view.Span[index] = sample;
    //            }
    //            break;
    //        case Behaviour.ElementWiseAdd:
    //            action = (index, sample) => signal.Samples[index] += sample;
    //            break;
    //        case Behaviour.ElementWiseSubtract:
    //            action = (index, sample) => signal.Samples[index] -= sample;
    //            break;
    //        case Behaviour.ElementWiseMultiply:
    //            action = (index, sample) => signal.Samples[index] *= sample;
    //            break;
    //        case Behaviour.ElementWiseDivide:
    //            action = (index, sample) => signal.Samples[index] /= sample;
    //            break;
    //        default:
    //            break;
    //    }
    //    switch (shape)
    //    {
    //        case WaveShape.Sine:
    //            GenerateSineWave(signal, frequency, action);
    //            break;
    //        case WaveShape.Cosine:
    //            GenerateCosineWave(signal, frequency, action);
    //            break;
    //        case WaveShape.Square:
    //            GenerateSquareWave(signal, frequency, action);
    //            break;
    //        case WaveShape.Sawtooth:
    //            GenerateSawtoothWave(signal, frequency, action);
    //            break;
    //        case WaveShape.Triangle:
    //            GenerateTriangleWave(signal, frequency, action);
    //            break;
    //        case WaveShape.WhiteNoise:
    //            GenerateWhiteNoise(signal, action);
    //            break;
    //        case WaveShape.PinkNoise:
    //            GeneratePinkNoise(signal, action);
    //            break;
    //        default:
    //            throw new ArgumentOutOfRangeException(nameof(shape), shape, null);
    //    }
    //}
    ///// <summary>
    ///// 鐢熸垚鎸囧畾娉㈠舰锛屽苟鏍规嵁琛屼负瀵逛俊鍙疯繘琛屽鐞嗐€?
    ///// </summary>
    ///// <param name="signal">琛ㄧず淇″彿鐨勫璞°€?/param>
    ///// <param name="shape">娉㈠舰绫诲瀷銆?/param>
    ///// <param name="frequency">娉㈠舰鐨勯鐜囥€?/param>
    ///// <param name="behaviour">澶勭悊琛屼负銆?/param>
    //public static void GenerateWave(this ITimeDomainSignalFp32 signal, WaveShape shape, float frequency, Behaviour behaviour = Behaviour.Replace)
    //{
    //    switch (shape)
    //    {
    //        case WaveShape.SineWave:
    //            switch (behaviour)
    //            {
    //                case Behaviour.Replace:
    //                    GenerateSineWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] = sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseAdd:
    //                    GenerateSineWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] += sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseSubtract:
    //                    GenerateSineWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] -= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseMultiply:
    //                    GenerateSineWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] *= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseDivide:
    //                    GenerateSineWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] /= sample;
    //                    });
    //                    break;
    //                default:
    //                    break;
    //            }
    //            break;
    //        case WaveShape.CosineWave:
    //            switch (behaviour)
    //            {
    //                case Behaviour.Replace:
    //                    GenerateCosineWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] = sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseAdd:
    //                    GenerateCosineWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] += sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseSubtract:
    //                    GenerateCosineWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] -= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseMultiply:
    //                    GenerateCosineWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] *= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseDivide:
    //                    GenerateCosineWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] /= sample;
    //                    });
    //                    break;
    //                default:
    //                    break;
    //            }
    //            break;
    //        case WaveShape.SquareWave:
    //            switch (behaviour)
    //            {
    //                case Behaviour.Replace:
    //                    GenerateSquareWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] = sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseAdd:
    //                    GenerateSquareWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] += sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseSubtract:
    //                    GenerateSquareWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] -= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseMultiply:
    //                    GenerateSquareWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] *= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseDivide:
    //                    GenerateSquareWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] /= sample;
    //                    });
    //                    break;
    //                default:
    //                    break;
    //            }
    //            break;
    //        case WaveShape.SawtoothWave:
    //            switch (behaviour)
    //            {
    //                case Behaviour.Replace:
    //                    GenerateSawtoothWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] = sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseAdd:
    //                    GenerateSawtoothWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] += sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseSubtract:
    //                    GenerateSawtoothWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] -= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseMultiply:
    //                    GenerateSawtoothWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] *= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseDivide:
    //                    GenerateSawtoothWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] /= sample;
    //                    });
    //                    break;
    //                default:
    //                    break;
    //            }
    //            break;
    //        case WaveShape.TriangleWave:
    //            switch (behaviour)
    //            {
    //                case Behaviour.Replace:
    //                    GenerateTriangleWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] = sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseAdd:
    //                    GenerateTriangleWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] += sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseSubtract:
    //                    GenerateTriangleWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] -= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseMultiply:
    //                    GenerateTriangleWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] *= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseDivide:
    //                    GenerateTriangleWave(signal, frequency, (index, sample) =>
    //                    {
    //                        signal.Samples[index] /= sample;
    //                    });
    //                    break;
    //                default:
    //                    break;
    //            }
    //            break;
    //        case WaveShape.WhiteNoise:
    //            switch (behaviour)
    //            {
    //                case Behaviour.Replace:
    //                    GenerateWhiteNoise(signal, (index, sample) =>
    //                    {
    //                        signal.Samples[index] = sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseAdd:
    //                    GenerateWhiteNoise(signal, (index, sample) =>
    //                    {
    //                        signal.Samples[index] += sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseSubtract:
    //                    GenerateWhiteNoise(signal, (index, sample) =>
    //                    {
    //                        signal.Samples[index] -= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseMultiply:
    //                    GenerateWhiteNoise(signal, (index, sample) =>
    //                    {
    //                        signal.Samples[index] *= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseDivide:
    //                    GenerateWhiteNoise(signal, (index, sample) =>
    //                    {
    //                        signal.Samples[index] /= sample;
    //                    });
    //                    break;
    //                default:
    //                    break;
    //            }
    //            break;
    //        case WaveShape.PinkNoise:
    //            switch (behaviour)
    //            {
    //                case Behaviour.Replace:
    //                    GeneratePinkNoise(signal, (index, sample) =>
    //                    {
    //                        signal.Samples[index] = sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseAdd:
    //                    GeneratePinkNoise(signal, (index, sample) =>
    //                    {
    //                        signal.Samples[index] += sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseSubtract:
    //                    GeneratePinkNoise(signal, (index, sample) =>
    //                    {
    //                        signal.Samples[index] -= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseMultiply:
    //                    GeneratePinkNoise(signal, (index, sample) =>
    //                    {
    //                        signal.Samples[index] *= sample;
    //                    });
    //                    break;
    //                case Behaviour.ElementWiseDivide:
    //                    GeneratePinkNoise(signal, (index, sample) =>
    //                    {
    //                        signal.Samples[index] /= sample;
    //                    });
    //                    break;
    //                default:
    //                    break;
    //            }
    //            break;
    //        default:
    //            break;
    //    }
    //}

    /// <summary>
    /// 鐢熸垚姝ｅ鸡娉紝骞跺姣忎釜鐢熸垚鐨勫€兼墽琛屾寚瀹氭搷浣溿€?
    /// </summary>
    /// <param name="signal">琛ㄧず淇″彿鐨勫璞°€?/param>
    /// <param name="frequency">姝ｅ鸡娉㈢殑棰戠巼銆?/param>
    /// <param name="action">瀵规瘡涓敓鎴愮殑鍊兼墽琛岀殑鎿嶄綔銆?/param>
    internal static void GenerateSineWave(ITimeDomainSignalFp32 signal, float frequency, Action<int, float> action)
    {
        float increment = ConstantsFp32.Two_Pi * frequency / signal.SamplingRate;
        float phase = 0f;
        for (int i = 0; i < signal.Length; i++)
        {
            var value = MathF.Sin(phase);
            action(i, value);
            phase += increment;
            // 纭繚鐩镐綅鍦?鍒?蟺涔嬮棿
            if (phase >= ConstantsFp32.Two_Pi)
            {
                phase -= ConstantsFp32.Two_Pi;
            }
        }
    }
    /// <summary>
    /// 鐢熸垚浣欏鸡娉紝骞跺姣忎釜鐢熸垚鐨勫€兼墽琛屾寚瀹氭搷浣溿€?
    /// </summary>
    /// <param name="signal">琛ㄧず淇″彿鐨勫璞°€?/param>
    /// <param name="frequency">浣欏鸡娉㈢殑棰戠巼銆?/param>
    /// <param name="action">瀵规瘡涓敓鎴愮殑鍊兼墽琛岀殑鎿嶄綔銆?/param>
    internal static void GenerateCosineWave(ITimeDomainSignalFp32 signal, float frequency, Action<int, float> action)
    {
        // omega * i 用 float 时，下标超过约 2^24 后小数相位被吃掉。
        double omega = 2 * Math.PI * frequency / signal.SamplingRate;
        for (int i = 0; i < signal.Length; i++)
        {
            var value = (float)Math.Cos(omega * i);
            action(i, value);
        }
    }
    /// <summary>
    /// 鐢熸垚鏂规尝锛屽苟瀵规瘡涓敓鎴愮殑鍊兼墽琛屾寚瀹氭搷浣溿€?
    /// </summary>
    /// <param name="signal">琛ㄧず淇″彿鐨勫璞°€?/param>
    /// <param name="frequency">鏂规尝鐨勯鐜囥€?/param>
    /// <param name="action">瀵规瘡涓敓鎴愮殑鍊兼墽琛岀殑鎿嶄綔銆?/param>
    internal static void GenerateSquareWave(ITimeDomainSignalFp32 signal, float frequency, Action<int, float> action)
    {
        //float increment = ConstantsFp32.Two_Pi * frequency / signal.SamplingRate;
        //for (int i = 0; i < signal.Length; i++)
        //{
        //    var value = MathF.Sign(MathF.Sin(increment * i));
        //    action(i, value);
        //}
        //var multiple = 2.0f * frequency / signal.SamplingRate;
        //for (int i = 0; i < signal.Length; i++)
        //{
        //    var sampleSaw = ((i * multiple) % 2) - 1;
        //    var sample = sampleSaw > 0 ? 1 : -1;
        //    action(i, sample);
        //}
        // 周期用 double。i % float 会先把下标收成单精度，长信号后半段只剩几个电平。
        double period = (double)signal.SamplingRate / frequency;
        if (period < 1)
            period = 1;
        for (int i = 0; i < signal.Length; i++)
        {
            double x = i % period;
            var sample = x < period / 2 ? 1.0f : -1.0f;
            action(i, sample);
        }
    }
    /// <summary>
    /// 鐢熸垚閿娇娉紝骞跺姣忎釜鐢熸垚鐨勫€兼墽琛屾寚瀹氭搷浣溿€?
    /// </summary>
    /// <param name="signal">琛ㄧず淇″彿鐨勫璞°€?/param>
    /// <param name="frequency">閿娇娉㈢殑棰戠巼銆?/param>
    /// <param name="action">瀵规瘡涓敓鎴愮殑鍊兼墽琛岀殑鎿嶄綔銆?/param>
    internal static void GenerateSawtoothWave(ITimeDomainSignalFp32 signal, float frequency, Action<int, float> action)
    {
        // 样点下标乘 float 频率比，过了约 2^24 个点相位小数就没了。
        // 一万秒、440 Hz 时每一列的最大和最小塌成同一个数，图上只剩一条台阶。
        double increment = (double)frequency / signal.SamplingRate;
        for (int i = 0; i < signal.Length; i++)
        {
            double phase = i * increment;
            double value = 2.0 * (phase - Math.Floor(phase + 0.5));
            action(i, (float)value);
        }
    }
    /// <summary>
    /// 鐢熸垚涓夎娉紝骞跺姣忎釜鐢熸垚鐨勫€兼墽琛屾寚瀹氭搷浣溿€?
    /// </summary>
    /// <param name="signal">琛ㄧず淇″彿鐨勫璞°€?/param>
    /// <param name="frequency">涓夎娉㈢殑棰戠巼銆?/param>
    /// <param name="action">瀵规瘡涓敓鎴愮殑鍊兼墽琛岀殑鎿嶄綔銆?/param>
    internal static void GenerateTriangleWave(ITimeDomainSignalFp32 signal, float frequency, Action<int, float> action)
    {
        double increment = (double)frequency / signal.SamplingRate;
        for (int i = 0; i < signal.Length; i++)
        {
            double phase = i * increment;
            double value = 2.0 * Math.Abs(2.0 * (phase - Math.Floor(phase + 0.5))) - 1.0;
            action(i, (float)value);
        }
    }
    /// <summary>
    /// 鐢熸垚鐧藉櫔澹帮紝骞跺姣忎釜鐢熸垚鐨勫€兼墽琛屾寚瀹氭搷浣溿€?
    /// </summary>
    /// <param name="signal">琛ㄧず淇″彿鐨勫璞°€?/param>
    /// <param name="action">瀵规瘡涓敓鎴愮殑鍊兼墽琛岀殑鎿嶄綔銆?/param>
    internal static void GenerateWhiteNoise(ITimeDomainSignalFp32 signal, Action<int, float> action)
    {
        for (int i = 0; i < signal.Length; i++)
        {
            var value = 2f * System.Random.Shared.NextSingle() - 1f; // 鐢熸垚鑼冨洿鍦?-1 鍒?1 涔嬮棿鐨勯殢鏈烘暟
            action(i, value);
        }
    }
    /// <summary>
    /// Pink (1/f) noise via Paul Kellet's refined filter, approximately in [-1, 1].
    /// </summary>
    internal static void GeneratePinkNoise(ITimeDomainSignalFp32 signal, Action<int, float> action)
    {
        var gen = new Generators.PinkNoiseGeneratorFp32 { Min = -1f, Max = 1f };
        ApplyGenerator(signal, gen, action);
    }

    /// <summary>
    /// Applies samples from <paramref name="generator"/> via <paramref name="action"/>.
    /// </summary>
    private static void ApplyGenerator(ITimeDomainSignalFp32 signal, Generators.ISampleGeneratorFp32 generator, Action<int, float> action)
    {
        generator.Reset();
        for (int i = 0; i < signal.Length; i++)
            action(i, generator.NextSample());
    }

    /// <summary>
    /// Linear chirp: start = <paramref name="frequency"/>, end = min(frequency×10, 0.45×Nyquist).
    /// </summary>
    internal static void GenerateChirp(ITimeDomainSignalFp32 signal, float frequency, Action<int, float> action)
    {
        float start = MathF.Max(frequency, 0f);
        float nyquist = signal.SamplingRate * 0.5f;
        float end = MathF.Min(MathF.Max(start * 10f, start + 1f), nyquist * 0.45f);
        var gen = new Generators.ChirpOscillatorFp32
        {
            SamplingRate = signal.SamplingRate,
            Length = signal.Length,
            StartFrequency = start,
            EndFrequency = end,
            Min = -1f,
            Max = 1f,
        };
        ApplyGenerator(signal, gen, action);
    }

    /// <summary>
    /// Pulse train at <paramref name="frequency"/> Hz with 50% duty cycle.
    /// </summary>
    internal static void GeneratePulse(ITimeDomainSignalFp32 signal, float frequency, Action<int, float> action)
    {
        float freq = MathF.Max(frequency, 1e-6f);
        float period = 1f / freq;
        var gen = new Generators.PulseWaveGeneratorFp32
        {
            SamplingRate = signal.SamplingRate,
            Period = period,
            PulseDuration = period * 0.5f,
            Min = -1f,
            Max = 1f,
        };
        ApplyGenerator(signal, gen, action);
    }

    /// <summary>
    /// Linear ramp from -1 to +1 over the signal length.
    /// </summary>
    internal static void GenerateRamp(ITimeDomainSignalFp32 signal, Action<int, float> action)
    {
        int n = Math.Max(signal.Length - 1, 1);
        var gen = new Generators.RampGeneratorFp32
        {
            Slope = 2f / n,
            Intercept = -1f,
        };
        ApplyGenerator(signal, gen, action);
    }

    /// <summary>
    /// Scaled sinc with the given frequency parameter.
    /// </summary>
    internal static void GenerateSinc(ITimeDomainSignalFp32 signal, float frequency, Action<int, float> action)
    {
        var gen = new Generators.SincGeneratorFp32
        {
            SamplingRate = signal.SamplingRate,
            Frequency = MathF.Max(frequency, 0f),
            Min = -1f,
            Max = 1f,
        };
        ApplyGenerator(signal, gen, action);
    }

    /// <summary>
    /// Red (Brownian) noise in approximately [-1, 1].
    /// </summary>
    internal static void GenerateRedNoise(ITimeDomainSignalFp32 signal, Action<int, float> action)
    {
        var gen = new Generators.RedNoiseGeneratorFp32 { Min = -1f, Max = 1f };
        ApplyGenerator(signal, gen, action);
    }

    /// <summary>
    /// Additive white Gaussian noise (mean 0, σ ≈ 0.25).
    /// </summary>
    internal static void GenerateAwgn(ITimeDomainSignalFp32 signal, Action<int, float> action)
    {
        var gen = new Generators.AwgnGeneratorFp32 { Mean = 0f, Sigma = 0.25f };
        ApplyGenerator(signal, gen, action);
    }
}
