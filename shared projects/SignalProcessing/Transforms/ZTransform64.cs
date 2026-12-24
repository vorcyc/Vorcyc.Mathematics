using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms;

public static partial class ZTransform
{
    /// <summary>Evaluate H(e^{jω}) for a double rational discrete TF.</summary>
    public static Complex<double> EvaluateFrequencyResponse(ReadOnlySpan<double> b, ReadOnlySpan<double> a, double omega)
    {
        if (a.IsEmpty)
            throw new ArgumentException("Denominator must not be empty.", nameof(a));
        double c = Math.Cos(-omega);
        double s = Math.Sin(-omega);
        var num = EvalNegPowPoly64(b, c, s);
        var den = EvalNegPowPoly64(a, c, s);
        if (den == Complex<double>.Zero)
            return Complex<double>.Zero;
        return num / den;
    }

    /// <summary>Evaluate H(e^{jω}) on a double ω grid.</summary>
    public static Complex<double>[] EvaluateFrequencyResponse(
        ReadOnlySpan<double> b,
        ReadOnlySpan<double> a,
        ReadOnlySpan<double> omegaRadians,
        ComputingContext? context = null)
    {
        if (a.IsEmpty)
            throw new ArgumentException("Denominator must not be empty.", nameof(a));

        double[] bb = b.ToArray();
        double[] aa = a.ToArray();
        double[] omega = omegaRadians.ToArray();
        var h = new Complex<double>[omega.Length];
        long work = Math.Max(1, bb.Length + aa.Length);

        if (ComputingContextExecution.UseParallelIndexed(context, omega.Length, work))
        {
            ComputingContextExecution.ForEach(context, 0, omega.Length, i => h[i] = EvaluateFrequencyResponse(bb, aa, omega[i]), workPerItem: work);
            return h;
        }

        int problemSize = omega.Length * (int)Math.Min(work, int.MaxValue / Math.Max(1, omega.Length));
        if (!Vector.IsHardwareAccelerated
            || ComputingContextExecution.ResolveKernelMode(context, problemSize, true, precision: "double") == CpuExecutionMode.Normal)
        {
            for (int i = 0; i < omega.Length; i++)
                h[i] = EvaluateFrequencyResponse(bb, aa, omega[i]);
            return h;
        }

        EvaluateFrequencyResponseSimd64(bb, aa, omega, h);
        return h;
    }

    static Complex<double> EvalNegPowPoly64(ReadOnlySpan<double> coef, double c, double s)
    {
        double wr = 1, wi = 0, sumR = 0, sumI = 0;
        for (int i = 0; i < coef.Length; i++)
        {
            sumR += coef[i] * wr;
            sumI += coef[i] * wi;
            double nr = wr * c - wi * s;
            double ni = wr * s + wi * c;
            wr = nr;
            wi = ni;
        }

        return new Complex<double>(sumR, sumI);
    }

    static void EvaluateFrequencyResponseSimd64(double[] b, double[] a, double[] omega, Complex<double>[] h)
    {
        int m = omega.Length;
        int w = Vector<double>.Count;
        Span<double> outR = stackalloc double[w];
        Span<double> outI = stackalloc double[w];
        int i = 0;
        for (; i <= m - w; i += w)
        {
            Span<double> cBuf = stackalloc double[w];
            Span<double> sBuf = stackalloc double[w];
            for (int lane = 0; lane < w; lane++)
            {
                double om = omega[i + lane];
                cBuf[lane] = Math.Cos(-om);
                sBuf[lane] = Math.Sin(-om);
            }

            var c = new Vector<double>(cBuf);
            var s = new Vector<double>(sBuf);
            EvalNegPowPolySimd64(b, c, s, out var numR, out var numI);
            EvalNegPowPolySimd64(a, c, s, out var denR, out var denI);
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
            h[i] = EvaluateFrequencyResponse(b, a, omega[i]);
    }

    static void EvalNegPowPolySimd64(
        ReadOnlySpan<double> coef,
        Vector<double> cosNegW,
        Vector<double> sinNegW,
        out Vector<double> sumR,
        out Vector<double> sumI)
    {
        var wr = Vector<double>.One;
        var wi = Vector<double>.Zero;
        sumR = Vector<double>.Zero;
        sumI = Vector<double>.Zero;
        for (int i = 0; i < coef.Length; i++)
        {
            var ci = new Vector<double>(coef[i]);
            sumR += ci * wr;
            sumI += ci * wi;
            var nr = wr * cosNegW - wi * sinNegW;
            var ni = wr * sinNegW + wi * cosNegW;
            wr = nr;
            wi = ni;
        }
    }
}
