using System.Globalization;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base;

/// <summary>
/// Represents the transfer function of an LTI filter.
/// </summary>
public class TransferFunctionFp32
{
    /// <summary>
    /// Gets numerator of transfer function.
    /// </summary>
    public float[] Numerator { get; protected set; }

    /// <summary>
    /// Gets denominator of transfer function.
    /// </summary>
    public float[] Denominator { get; protected set; }

    /// <summary>
    /// Gets or sets max number of iterations for calculating zeros/poles (roots of polynomials). By default, 25000.
    /// </summary>
    public int CalculateZpIterations { get; set; } = VMath.PolyRootsIterations;

    /// <summary>
    /// Zeros.
    /// </summary>
    protected ComplexFp32[] _zeros;

    /// <summary>
    /// Poles.
    /// </summary>
    protected ComplexFp32[] _poles;

    /// <summary>
    /// Gets zeros ('z' in 'zpk' notation).
    /// </summary>
    public ComplexFp32[] Zeros => _zeros ?? TfToZp(Numerator, CalculateZpIterations);

    /// <summary>
    /// Gets poles ('p' in 'zpk' notation).
    /// </summary>
    public ComplexFp32[] Poles => _poles ?? TfToZp(Denominator, CalculateZpIterations);

    /// <summary>
    /// Gets gain ('k' in 'zpk' notation).
    /// </summary>
    public float Gain => Numerator[0];

    /// <summary>
    /// Constructs <see cref="TransferFunctionFp32"/> from <paramref name="numerator"/> and <paramref name="denominator"/>.
    /// </summary>
    /// <param name="numerator">Numerator of transfer function</param>
    /// <param name="denominator">Denominator of transfer function</param>
    public TransferFunctionFp32(float[] numerator, float[] denominator = null)
    {
        Numerator = numerator;
        Denominator = denominator ?? new [] { 1.0f };
    }

    /// <summary>
    /// Constructs <see cref="TransferFunctionFp32"/> from <paramref name="zeros"/>, <paramref name="poles"/> and <paramref name="gain"/>.
    /// </summary>
    /// <param name="zeros">Zeros</param>
    /// <param name="poles">Poles</param>
    /// <param name="gain">Gain</param>
    public TransferFunctionFp32(ComplexFp32[] zeros, ComplexFp32[] poles, float gain = 1)
    {
        _zeros = zeros;
        _poles = poles;

        Denominator = poles is { Length: > 0 } ? ZpToTf(poles) : new[] { 1.0f };
        Numerator = zeros is { Length: > 0 } ? ZpToTf(zeros) : new[] { 1.0f };

        for (var i = 0; i < Numerator.Length; i++)
        {
            Numerator[i] *= gain;
        }
    }

    /// <summary>
    /// Constructs <see cref="TransferFunctionFp32"/> from <paramref name="zeros"/>, <paramref name="poles"/> and <paramref name="gain"/>.
    /// </summary>
    /// <param name="zeros">Zeros</param>
    /// <param name="poles">Poles</param>
    /// <param name="gain">Gain</param>
    public TransferFunctionFp32(ComplexDiscreteSignalFp32 zeros, ComplexDiscreteSignalFp32 poles, float gain = 1)
        : this(zeros.ToComplexNumbers().ToArray(), poles.ToComplexNumbers().ToArray(), gain)
    {
    }

    /// <summary>
    /// Constructs <see cref="TransferFunctionFp32"/> from <paramref name="stateSpace"/> representation.
    /// </summary>
    /// <param name="stateSpace">State space representation</param>
    public TransferFunctionFp32(StateSpaceFp32 stateSpace)
    {
        var a = stateSpace.A;

        Denominator = new float[a.Length + 1];
        Denominator[0] = 1;
        for (var i = 1; i < Denominator.Length; i++)
        {
            Denominator[i] = -a[0][i - 1];
        }

        var c = stateSpace.C;
        var d = stateSpace.D;

        var num = new float[a.Length + 1];

        for (var i = 0; i < a.Length; i++)
        {
            num[i + 1] = -(a[0][i] - c[i]) + (d[0] - 1) * Denominator[i + 1];
        }

        const float ZeroTolerance = 1e-8f;

        var index = 0;
        for (var i = 1; i < num.Length; i++)
        {
            if (Math.Abs(num[i]) > ZeroTolerance)
            {
                index = i;
                break;
            }
        }

        if (Math.Abs(d[0]) > ZeroTolerance)
        {
            index--;
        }

        Numerator = num.FastCopyFragment(num.Length - index, index);

        if (Math.Abs(d[0]) > ZeroTolerance)
        {
            Numerator[0] = d[0];
        }
    }

    /// <summary>
    /// Gets state-space representation.
    /// </summary>
    public StateSpaceFp32 StateSpaceFp32
    {
        get
        {
            var M = Numerator.Length;
            var K = Denominator.Length;

            if (M > K)
            {
                throw new ArgumentException("Numerator size must not exceed denominator size");
            }

            var a0 = Denominator[0];    // normalize: all further results will be divided by a0

            if (K == 1)
            {
                return new StateSpaceFp32
                {
                    A = new MatrixFp32(1),
                    B = new float[M],
                    C = new float[M],
                    D = new float[1] { Numerator[0] / a0 }
                };
            }

            var num = Numerator;

            if (M < K)
            {
                num = new float[K];
                Numerator.FastCopyTo(num, M, 0, K - M);
            }

            var a = new MatrixFp32(K - 1);
            for (var i = 0; i < K - 1; i++)
            {
                a.GetRow(0)[i] = -Denominator[i + 1] / a0;
            }
            for (var i = 1; i < K - 1; i++)
            {
                a.GetRow(i)[i - 1] = 1;
            }

            var b = new float[K - 1];
            b[0] = 1;

            var c = new float[K - 1];
            for (var i = 0; i < K - 1; i++)
            {
                c[i] = (num[i + 1] - num[0] * Denominator[i + 1] / a0) / a0;
            }

            var d = new float[1] { num[0] / a0 };

            return new StateSpaceFp32
            {
                A = a,
                B = b,
                C = c,
                D = d
            };
        }
    }

    /// <summary>
    /// Gets initial state for <see cref="ZiFilterFp32"/> that corresponds to the steady state of the step response.
    /// </summary>
    public float[] Zi
    {
        get
        {
            var size = Math.Max(Numerator.Length, Denominator.Length);

            var a = Denominator.PadZeros(size);
            var b = Numerator.PadZeros(size);

            var a0 = a[0];

            for (var i = 0; i < a.Length; a[i++] /= a0) ;
            for (var i = 0; i < b.Length; b[i++] /= a0) ;

            var B = new float[size - 1];

            for (var i = 1; i < size; i++)
            {
                B[i - 1] = b[i] - a[i] * b[0];
            }

            MatrixFp32 m = MatrixFp32.Eye(size - 1) - MatrixFp32.Companion(a).Transpose();

            var sum = 0.0f;

            for (var i = 0; i < size - 1; i++)
            {
                sum += m.GetRow(i)[0];
            }

            var zi = new float[size];

            zi[0] = B.Sum() / sum;

            var asum = 1.0f;
            var csum = 0.0f;
            for (var i = 1; i < size - 1; i++)
            {
                asum += a[i];
                csum += b[i] - a[i] * b[0];
                zi[i] = asum * zi[0] - csum;
            }

            return zi;
        }
    }

    /// <summary>
    /// Evaluates impulse response of given <paramref name="length"/>. 
    /// In case of FIR filters method returns full copy of numerator.
    /// </summary>
    /// <param name="length">Length of the impulse response</param>
    public float[] ImpulseResponse(int length = 512)
    {
        if (Denominator.Length == 1)
        {
            return Numerator.FastCopy();
        }

        var b = Numerator;
        var a = Denominator;

        var response = new float[length];

        for (var n = 0; n < response.Length; n++)
        {
            if (n < b.Length) response[n] = b[n];

            for (var m = 1; m < a.Length; m++)
            {
                if (n >= m) response[n] -= a[m] * response[n - m];
            }
        }

        return response;
    }

    /// <summary>
    /// Evaluates frequency response of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Length of the frequency response</param>
    public ComplexDiscreteSignalFp32 FrequencyResponse(int length = 512)
    {
        var ir = ImpulseResponse(length);

        var real = ir.Length == length ? ir :
                   ir.Length  < length ? ir.PadZeros(length) :
                                         ir.FastCopyFragment(length);
        var imag = new float[length];

        var fft = new FftFp32(length);
        fft.Direct(real, imag);

        return new ComplexDiscreteSignalFp32(1, real.Take(length / 2 + 1),
                                            imag.Take(length / 2 + 1));
    }

    /// <summary>
    /// Evaluates group delay in array of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Length of group delay array</param>
    public float[] GroupDelay(int length = 512)
    {
        var cc = new ComplexConvolverFp32()
                        .CrossCorrelate(new ComplexDiscreteSignalFp32(1, Numerator),
                                        new ComplexDiscreteSignalFp32(1, Denominator)).Real;

        var cr = Enumerable.Range(0, cc.Length)
                           .Zip(cc, (r, c) => r * c)
                           .Reverse()
                           .ToArray();

        cc = cc.Reverse().ToArray();    // reverse cc and cr (above) for EvaluatePolynomial()

        var step = ConstantsFp32.Pi / length;
        var omega = 0.0f;
        
        var dn = Denominator.Length - 1;

        var gd = new float[length];

        for (var i = 0; i < gd.Length; i++)
        {
            var z = ComplexFp32.FromPolarCoordinates(1, -omega);
            var num = VMath.EvaluatePolynomial(cr, z);
            var den = VMath.EvaluatePolynomial(cc, z);

            gd[i] = ComplexFp32.Abs(den) < 1e-30f ? 0 : (num / den).Real - dn;

            omega += step;
        }

        return gd;
    }

    /// <summary>
    /// Evaluates phase delay in array of given <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Length of phase delay array</param>
    public float[] PhaseDelay(int length = 512)
    {
        var gd = GroupDelay(length);

        var pd = new float[gd.Length];
        var acc = 0.0f;
        for (var i = 0; i < pd.Length; i++)     // integrate group delay
        {
            acc += gd[i];
            pd[i] = acc / (i + 1);
        }

        return pd;
    }

    /// <summary>
    /// Normalizes frequency response at given frequency 
    /// (normalizes numerator to map frequency response onto [0, 1]).
    /// The gain is that of the stored coefficients. When the transfer function was created from zeros and poles and the
    /// expanded coefficients no longer agree with them to within 1 dB at <paramref name="freq"/> (narrow-band or high-order designs
    /// lose the response in the rounding of single precision coefficients), the gain of the zeros and poles is used instead.
    /// </summary>
    /// <param name="freq">Frequency (radians)</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="freq"/> is not finite.</exception>
    /// <exception cref="InvalidOperationException">
    /// The frequency response is zero, infinite or not defined at <paramref name="freq"/>, or the normalized numerator is out of range of <see cref="float"/>.
    /// The transfer function is not changed then.
    /// </exception>
    public void NormalizeAt(float freq)
    {
        if (!float.IsFinite(freq))
        {
            throw new ArgumentOutOfRangeException(nameof(freq), "The frequency must be a finite number.");
        }

        var scale = FilterResponse.UnitGainScale(FilterResponse.Coefficients(Numerator), FilterResponse.Coefficients(Denominator),
                                                 FilterResponse.Roots(_zeros), FilterResponse.Roots(_poles), freq);

        var scaled = new float[Numerator.Length];

        for (var i = 0; i < scaled.Length; i++)
        {
            scaled[i] = (float)(Numerator[i] * scale);

            if (!float.IsFinite(scaled[i]))
            {
                throw new InvalidOperationException("The normalized numerator is out of range of single precision.");
            }
        }

        scaled.CopyTo(Numerator, 0);
    }

    /// <summary>
    /// Normalizes numerator and denominator (divides them by the first coefficient of denominator).
    /// </summary>
    public void Normalize()
    {
        var a0 = Denominator[0];

        if (Math.Abs(a0) < 1e-10f)
        {
            throw new ArgumentException("The first denominator coefficient can not be zero!");
        }

        for (var i = 0; i < Denominator.Length; i++)
        {
            Denominator[i] /= a0;
        }

        for (var i = 0; i < Numerator.Length; i++)
        {
            Numerator[i] /= a0;
        }
    }

    /// <summary>
    /// Converts zeros (or poles) to numerator (or denominator) of transfer function.
    /// Empty or null <paramref name="zp"/> yields the identity polynomial <c>[1]</c>
    /// (all-pole / no-zero transfer function).
    /// </summary>
    /// <param name="zp">Zeros (or poles)</param>
    public static float[] ZpToTf(ComplexFp32[] zp)
    {
        if (zp is not { Length: > 0 })
            return [1f];

        var poly = new ComplexFp32[] { 1, -zp[0] };

        for (var k = 1; k < zp.Length; k++)
        {
            var poly1 = new ComplexFp32[] { 1, -zp[k] };
            poly = VMath.MultiplyPolynomials(poly, poly1);
        }

        return poly.Select(p => p.Real).ToArray();
    }

    /// <summary>
    /// Converts zeros (or poles) to numerator (or denominator) of transfer function.
    /// </summary>
    /// <param name="zp">Zeros (or poles)</param>
    public static float[] ZpToTf(ComplexDiscreteSignalFp32 zp)
    {
        return ZpToTf(zp.ToComplexNumbers().ToArray());
    }

    /// <summary>
    /// Converts zeros (or poles) to numerator (or denominator) of transfer function. 
    /// Zeros (poles) are given in the form double arrays of real and imaginary parts.
    /// </summary>
    /// <param name="re">Real parts of complex zeros (poles)</param>
    /// <param name="im">Imaginary parts of complex zeros (poles)</param>
    public static float[] ZpToTf(float[] re, float[] im = null)
    {
        if (re is not { Length: > 0 })
            return [1f];

        if (im is null)
        {
            im = new float[re.Length];
        }

        return ZpToTf(re.Zip(im, (r, i) => new ComplexFp32(r, i)).ToArray());
    }

    /// <summary>
    /// Converts numerator (or denominator) of transfer function to zeros (or poles).
    /// </summary>
    /// <param name="numeratorOrDenominator">Numerator or denominator (polynomial)</param>
    /// <param name="maxIterations">Max number of iterations for calculating zeros/poles (roots of polynomials). By default, 25000.</param>
    public static ComplexFp32[] TfToZp(float[] numeratorOrDenominator, int maxIterations = VMath.PolyRootsIterations)
    {
        if (numeratorOrDenominator.Length <= 1)
        {
            return null;
        }

        return VMath.PolynomialRoots(numeratorOrDenominator, maxIterations);
    }

    /// <summary>
    /// Creates transfer function from sequential connection of <paramref name="tf1"/> and <paramref name="tf2"/>.
    /// </summary>
    /// <param name="tf1">First transfer function</param>
    /// <param name="tf2">Second transfer function</param>
    public static TransferFunctionFp32 operator *(TransferFunctionFp32 tf1, TransferFunctionFp32 tf2)
    {
        var num = Operation.Convolve(tf1.Numerator, tf2.Numerator);
        var den = Operation.Convolve(tf1.Denominator, tf2.Denominator);

        return new TransferFunctionFp32(num, den);
    }

    /// <summary>
    /// Creates transfer function from parallel connection of <paramref name="tf1"/> and <paramref name="tf2"/>.
    /// </summary>
    /// <param name="tf1">First transfer function</param>
    /// <param name="tf2">Second transfer function</param>
    public static TransferFunctionFp32 operator +(TransferFunctionFp32 tf1, TransferFunctionFp32 tf2)
    {
        var num1 = Operation.Convolve(tf1.Numerator, tf2.Denominator);
        var num2 = Operation.Convolve(tf2.Numerator, tf1.Denominator);

        var num = num1;
        var add = num2;

        if (num1.Length < num2.Length)
        {
            num = num2;
            add = num1;
        }

        for (var i = 0; i < add.Length; i++)
        {
            num[i] += add[i];
        }

        var den = Operation.Convolve(tf1.Denominator, tf2.Denominator);

        return new TransferFunctionFp32(num, den);
    }

    /// <summary>
    /// Loads numerator and denominator of transfer function from csv stream.
    /// </summary>
    /// <param name="stream">Input stream</param>
    /// <param name="delimiter">Delimiter</param>
    public static TransferFunctionFp32 FromCsv(Stream stream, char delimiter = ',')
    {
        using (var reader = new StreamReader(stream))
        {
            var content = reader.ReadLine();
            var numerator = content.Split(delimiter)
                                   .Select(s => float.Parse(s, NumberStyles.Any, CultureInfo.InvariantCulture))
                                   .ToArray();

            content = reader.ReadLine();
            var denominator = content.Split(delimiter)
                                     .Select(s => float.Parse(s, NumberStyles.Any, CultureInfo.InvariantCulture))
                                     .ToArray();

            return new TransferFunctionFp32(numerator, denominator);
        }
    }

    /// <summary>
    /// Serializes numerator and denominator of transfer function to csv stream.
    /// </summary>
    /// <param name="stream">Output stream</param>
    /// <param name="delimiter">Delimiter</param>
    public void ToCsv(Stream stream, char delimiter = ',')
    {
        using (var writer = new StreamWriter(stream))
        {
            var content = string.Join(delimiter.ToString(), Numerator.Select(k => k.ToString(CultureInfo.InvariantCulture)));
            writer.WriteLine(content);

            content = string.Join(delimiter.ToString(), Denominator.Select(k => k.ToString(CultureInfo.InvariantCulture)));
            writer.WriteLine(content);
        }
    }
}
