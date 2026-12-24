using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms;

public static partial class LaplaceTransform
{
    /// <summary>Evaluate H(s) = num(s) / den(s) at a complex s.</summary>
    public static Complex<double> Evaluate(ReadOnlySpan<double> numerator, ReadOnlySpan<double> denominator, Complex<double> s)
    {
        if (denominator.IsEmpty)
            throw new ArgumentException("Denominator must not be empty.", nameof(denominator));
        var num = EvalPoly64(numerator, s);
        var den = EvalPoly64(denominator, s);
        if (den == Complex<double>.Zero)
            return Complex<double>.Zero;
        return num / den;
    }

    /// <summary>Frequency response H(jω) for double ω in rad/s.</summary>
    public static Complex<double>[] FrequencyResponse(
        ReadOnlySpan<double> numerator,
        ReadOnlySpan<double> denominator,
        ReadOnlySpan<double> omegaRadPerSec,
        ComputingContext? context = null)
    {
        if (denominator.IsEmpty)
            throw new ArgumentException("Denominator must not be empty.", nameof(denominator));

        double[] num = numerator.ToArray();
        double[] den = denominator.ToArray();
        double[] omega = omegaRadPerSec.ToArray();
        var h = new Complex<double>[omega.Length];
        long work = Math.Max(1, num.Length + den.Length);

        if (ComputingContextExecution.UseParallelIndexed(context, omega.Length, work))
        {
            ComputingContextExecution.ForEach(context, 0, omega.Length, i => h[i] = Evaluate(num, den, new Complex<double>(0, omega[i])), workPerItem: work);
            return h;
        }

        if (!Vector.IsHardwareAccelerated
            || ComputingContextExecution.ResolveKernelMode(context, omega.Length, true, precision: "double") == CpuExecutionMode.Normal)
        {
            for (int i = 0; i < omega.Length; i++)
                h[i] = Evaluate(num, den, new Complex<double>(0, omega[i]));
            return h;
        }

        FrequencyResponseSimd64(num, den, omega, h);
        return h;
    }

    static Complex<double> EvalPoly64(ReadOnlySpan<double> c, Complex<double> s)
    {
        if (c.Length == 0)
            return Complex<double>.Zero;
        var acc = new Complex<double>(c[^1], 0);
        for (int p = c.Length - 2; p >= 0; p--)
            acc = acc * s + c[p];
        return acc;
    }

    static void FrequencyResponseSimd64(double[] num, double[] den, double[] omega, Complex<double>[] h)
    {
        int m = omega.Length;
        int w = Vector<double>.Count;
        Span<double> outR = stackalloc double[w];
        Span<double> outI = stackalloc double[w];
        int i = 0;
        for (; i <= m - w; i += w)
        {
            var omegaV = new Vector<double>(omega.AsSpan(i, w));
            EvalPolySimd64(num, omegaV, out var numR, out var numI);
            EvalPolySimd64(den, omegaV, out var denR, out var denI);
            var den2 = denR * denR + denI * denI;
            var zero = Vector<double>.Zero;
            var re = (numR * denR + numI * denI) / den2;
            var im = (numI * denR - numR * denI) / den2;
            var mask = Vector.Equals(den2, zero);
            re = Vector.ConditionalSelect(mask, zero, re);
            im = Vector.ConditionalSelect(mask, zero, im);
            re.CopyTo(outR);
            im.CopyTo(outI);
            for (int lane = 0; lane < w; lane++)
                h[i + lane] = new Complex<double>(outR[lane], outI[lane]);
        }

        for (; i < m; i++)
            h[i] = Evaluate(num, den, new Complex<double>(0, omega[i]));
    }

    static void EvalPolySimd64(ReadOnlySpan<double> c, Vector<double> omega, out Vector<double> accR, out Vector<double> accI)
    {
        if (c.Length == 0)
        {
            accR = Vector<double>.Zero;
            accI = Vector<double>.Zero;
            return;
        }

        accR = new Vector<double>(c[^1]);
        accI = Vector<double>.Zero;
        for (int p = c.Length - 2; p >= 0; p--)
        {
            var newR = -accI * omega;
            var newI = accR * omega;
            accR = newR + new Vector<double>(c[p]);
            accI = newI;
        }
    }
}
