namespace Vorcyc.Mathematics.SignalProcessing;

/*
 *你的 Lpc 类功能属于数字信号处理 (DSP) 的范畴。具体来说，它涉及到线性预测编码 (LPC)，
 *这是数字信号处理中的一种技术，用于分析和合成语音信号。
 *LPC 通过预测当前样本值与之前样本值的线性组合来进行信号建模，这在语音编码和语音识别中非常常见。 
 * 
 */

using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>
/// Provides functions related to Linear Predictive Coding (LPC).
/// </summary>
public static class Lpc
{
    /// <summary>
    /// Evaluates LP coefficients using Levinson-Durbin algorithm and returns prediction error.
    /// </summary>
    /// <param name="input">Auto-correlation vector</param>
    /// <param name="a">LP coefficients</param>
    /// <param name="order">Order of LPC</param>
    /// <param name="offset">Optional offset in auto-correlation vector</param>
    public static float LevinsonDurbin(float[] input, float[] a, int order, int offset = 0)
    {
        var err = input[offset];

        a[0] = 1.0f;

        for (var i = 1; i <= order; i++)
        {
            var lambda = 0.0f;
            for (var j = 0; j < i; j++)
            {
                lambda -= a[j] * input[offset + i - j];
            }

            lambda /= err;

            for (var n = 0; n <= i / 2; n++)
            {
                var tmp = a[i - n] + lambda * a[n];
                a[n] = a[n] + lambda * a[i - n];
                a[i - n] = tmp;
            }

            err *= (1.0f - lambda * lambda);
        }

        return err;
    }

    /// <summary>
    /// Converts LPC coefficients to LPC cepstrum (LPCC).
    /// </summary>
    /// <param name="lpc">LPC vector</param>
    /// <param name="gain">Gain</param>
    /// <param name="lpcc">LPC cepstrum</param>
    public static void ToCepstrum(float[] lpc, float gain, float[] lpcc)
    {
        var n = lpcc.Length;
        var p = lpc.Length;     // must be lpcOrder + 1 (!)

        lpcc[0] = MathF.Log(gain);

        for (var m = 1; m < MathF.Min(n, p); m++)
        {
            var acc = 0.0f;
            for (var k = 1; k < m; k++)
            {
                acc += k * lpcc[k] * lpc[m - k];
            }
            lpcc[m] = -lpc[m] - acc / m;
        }

        for (var m = p; m < n; m++)
        {
            var acc = 0.0f;
            for (var k = 1; k < p; k++)
            {
                acc += (m - k) * lpcc[m - k] * lpc[k];
            }
            lpcc[m] = -acc / m;
        }
    }

    /// <summary>
    /// Converts LPC cepstrum to LPC coefficients and returns gain.
    /// </summary>
    /// <param name="lpcc">LPC cepstrum</param>
    /// <param name="lpc">LPC vector</param>
    public static float FromCepstrum(float[] lpcc, float[] lpc)
    {
        // Formulae: https://www.mathworks.com/help/dsp/ref/lpctofromcepstralcoefficients.html

        var p = lpc.Length;     // must be lpcOrder + 1 (!)

        lpc[0] = 1;

        for (var m = 1; m < p; m++)
        {
            var acc = 0.0f;
            for (var k = 1; k < m; k++)
            {
                acc += k * lpcc[k] * lpc[m - k];
            }
            lpc[m] = -lpcc[m] - acc / m;
        }

        return MathF.Exp(lpcc[0]);
    }

    /// <summary>
    /// Estimates LPC order for a given <paramref name="samplingRate"/> according to the best practices.
    /// </summary>
    /// <param name="samplingRate">Sampling rate</param>
    public static int EstimateOrder(int samplingRate)
    {
        return 2 + samplingRate / 1000;
    }

    /// <summary>
    /// Converts LPC coefficients to Line Spectral Frequencies <paramref name="lsf"/>. 
    /// The length of <paramref name="lsf"/> must be equal to <paramref name="lpc"/> length. Last element will be PI.
    /// </summary>
    /// <param name="lpc">LPC vector</param>
    /// <param name="lsf">Line spectral frequencies</param>
    public static void ToLsf(float[] lpc, float[] lsf)
    {
        var first = lpc[0];

        if (MathF.Abs(first - 1) > 1e-10f)
        {
            for (var i = 0; i < lpc.Length; lpc[i] /= first, i++) ;
        }

        var p = new float[lpc.Length + 1];
        var q = new float[lpc.Length + 1];

        p[0] = q[0] = 1;

        for (var i = 1; i < p.Length - 1; i++)
        {
            p[i] = lpc[i] - lpc[p.Length - i - 1];
            q[i] = lpc[i] + lpc[p.Length - i - 1];
        }

        p[p.Length - 1] = -1;
        q[q.Length - 1] = 1;

        var pRoots = VMath.PolynomialRoots(p).Select(r => r.Phase).ToArray();
        var qRoots = VMath.PolynomialRoots(q).Select(r => r.Phase).ToArray();

        Array.Sort(pRoots);
        Array.Sort(qRoots);

        var k = 0;
        for (var i = 0; i < qRoots.Length; i++)
        {
            if (qRoots[i] > 0) lsf[k++] = qRoots[i];
        }
        for (var i = 0; i < pRoots.Length; i++)
        {
            if (pRoots[i] > 0) lsf[k++] = pRoots[i];
        }

        Array.Sort(lsf);
    }

    /// <summary>
    /// Converts Line Spectral Frequencies <paramref name="lsf"/> to LPC coefficients. 
    /// The length of <paramref name="lsf"/> must be equal to <paramref name="lpc"/> length. Last element must be PI.
    /// </summary>
    /// <param name="lsf">Line spectral frequencies</param>
    /// <param name="lpc">LPC vector</param>
    public static void FromLsf(float[] lsf, float[] lpc)
    {
        var n = lsf.Length - 1;
        var halfOrder = n / 2;

        var pPoles = new ComplexFp32[n];
        var qPoles = new ComplexFp32[n + 2 * (n % 2)];

        var k = 0;
        for (var i = 0; k < halfOrder; i += 2, k++)
        {
            qPoles[k] = new ComplexFp32(MathF.Cos(lsf[i]), MathF.Sin(lsf[i]));
            pPoles[k] = new ComplexFp32(MathF.Cos(lsf[i + 1]), MathF.Sin(lsf[i + 1]));
        }
        for (var i = 0; k < 2 * halfOrder; i += 2, k++)
        {
            qPoles[k] = new ComplexFp32(MathF.Cos(lsf[i]), MathF.Sin(-lsf[i]));
            pPoles[k] = new ComplexFp32(MathF.Cos(lsf[i + 1]), MathF.Sin(-lsf[i + 1]));
        }

        if (n % 2 == 1)
        {
            qPoles[n] = new ComplexFp32(MathF.Cos(lsf[n - 1]), MathF.Sin(lsf[n - 1]));
            qPoles[n + 1] = new ComplexFp32(MathF.Cos(lsf[n - 1]), MathF.Sin(-lsf[n - 1]));
        }

        var ps = new ComplexDiscreteSignalFp32(1, TransferFunctionFp32.ZpToTf(pPoles));
        var qs = new ComplexDiscreteSignalFp32(1, TransferFunctionFp32.ZpToTf(qPoles));

        if (n % 2 == 1)
        {
            ps = Operation.Convolve(ps, new ComplexDiscreteSignalFp32(1, new[] { 1.0f, 0f, -1.0f }));
        }
        else
        {
            ps = Operation.Convolve(ps, new ComplexDiscreteSignalFp32(1, new[] { 1.0f, -1.0f }));
            qs = Operation.Convolve(qs, new ComplexDiscreteSignalFp32(1, new[] { 1.0f, 1.0f }));
        }

        for (var i = 0; i < lpc.Length; i++)
        {
            lpc[i] = 0.5f * (ps.Real[i] + qs.Real[i]);
        }
    }

    /// <summary>Levinson-Durbin on double autocorrelation. The recurrence stays serial; the inner products use the double kernel.</summary>
    public static double LevinsonDurbin(double[] input, double[] a, int order, int offset = 0)
    {
        double err = input[offset];
        a[0] = 1.0;
        Span<double> lagScratch = order <= 64 ? stackalloc double[Math.Max(order, 1)] : new double[Math.Max(order, 1)];
        for (int i = 1; i <= order; i++)
        {
            double lambda = 0.0;
            if (i >= 8)
            {
                Span<double> lags = lagScratch[..i];
                for (int j = 0; j < i; j++)
                    lags[j] = input[offset + i - j];
                lambda = -SampleKernels.Dot(a.AsSpan(0, i), lags);
            }
            else
            {
                for (int j = 0; j < i; j++)
                    lambda -= a[j] * input[offset + i - j];
            }

            lambda /= err;
            for (int n = 0; n <= i / 2; n++)
            {
                double tmp = a[i - n] + lambda * a[n];
                a[n] = a[n] + lambda * a[i - n];
                a[i - n] = tmp;
            }

            err *= 1.0 - lambda * lambda;
        }

        return err;
    }

    /// <summary>Converts double LPC coefficients to cepstrum.</summary>
    public static void ToCepstrum(double[] lpc, double gain, double[] lpcc)
    {
        int n = lpcc.Length;
        int p = lpc.Length;
        lpcc[0] = Math.Log(gain);
        for (int m = 1; m < Math.Min(n, p); m++)
        {
            double acc = 0.0;
            for (int k = 1; k < m; k++)
                acc += k * lpcc[k] * lpc[m - k];
            lpcc[m] = -lpc[m] - acc / m;
        }

        for (int m = p; m < n; m++)
        {
            double acc = 0.0;
            for (int k = 1; k < p; k++)
                acc += (m - k) * lpcc[m - k] * lpc[k];
            lpcc[m] = -acc / m;
        }
    }

    /// <summary>Converts double LPC cepstrum to coefficients and returns the gain.</summary>
    public static double FromCepstrum(double[] lpcc, double[] lpc)
    {
        int p = lpc.Length;
        lpc[0] = 1;
        for (int m = 1; m < p; m++)
        {
            double acc = 0.0;
            for (int k = 1; k < m; k++)
                acc += k * lpcc[k] * lpc[m - k];
            lpc[m] = -lpcc[m] - acc / m;
        }

        return Math.Exp(lpcc[0]);
    }

    /// <summary>Converts double LPC coefficients to line spectral frequencies.</summary>
    public static void ToLsf(double[] lpc, double[] lsf)
    {
        double first = lpc[0];
        if (Math.Abs(first - 1) > 1e-10)
        {
            for (int i = 0; i < lpc.Length; i++)
                lpc[i] /= first;
        }

        var p = new double[lpc.Length + 1];
        var q = new double[lpc.Length + 1];
        p[0] = q[0] = 1;
        for (int i = 1; i < p.Length - 1; i++)
        {
            p[i] = lpc[i] - lpc[p.Length - i - 1];
            q[i] = lpc[i] + lpc[p.Length - i - 1];
        }

        p[p.Length - 1] = -1;
        q[q.Length - 1] = 1;
        var pRoots = VMath.PolynomialRoots(p)!.Select(r => r.Phase).ToArray();
        var qRoots = VMath.PolynomialRoots(q)!.Select(r => r.Phase).ToArray();
        Array.Sort(pRoots);
        Array.Sort(qRoots);
        int k = 0;
        for (int i = 0; i < qRoots.Length; i++)
        {
            if (qRoots[i] > 0) lsf[k++] = qRoots[i];
        }
        for (int i = 0; i < pRoots.Length; i++)
        {
            if (pRoots[i] > 0) lsf[k++] = pRoots[i];
        }

        Array.Sort(lsf);
    }

    /// <summary>Converts double line spectral frequencies to LPC coefficients.</summary>
    public static void FromLsf(double[] lsf, double[] lpc)
    {
        int n = lsf.Length - 1;
        int halfOrder = n / 2;
        var pPoles = new Complex<double>[n];
        var qPoles = new Complex<double>[n + 2 * (n % 2)];
        int k = 0;
        for (int i = 0; k < halfOrder; i += 2, k++)
        {
            qPoles[k] = new Complex<double>(Math.Cos(lsf[i]), Math.Sin(lsf[i]));
            pPoles[k] = new Complex<double>(Math.Cos(lsf[i + 1]), Math.Sin(lsf[i + 1]));
        }
        for (int i = 0; k < 2 * halfOrder; i += 2, k++)
        {
            qPoles[k] = new Complex<double>(Math.Cos(lsf[i]), Math.Sin(-lsf[i]));
            pPoles[k] = new Complex<double>(Math.Cos(lsf[i + 1]), Math.Sin(-lsf[i + 1]));
        }

        if (n % 2 == 1)
        {
            qPoles[n] = new Complex<double>(Math.Cos(lsf[n - 1]), Math.Sin(lsf[n - 1]));
            qPoles[n + 1] = new Complex<double>(Math.Cos(lsf[n - 1]), Math.Sin(-lsf[n - 1]));
        }

        double[] pTf = TransferFunction<double>.ZpToTf(pPoles);
        double[] qTf = TransferFunction<double>.ZpToTf(qPoles);
        pTf = n % 2 == 1 ? Convolve(pTf, [1.0, 0.0, -1.0]) : Convolve(pTf, [1.0, -1.0]);
        if (n % 2 == 0)
            qTf = Convolve(qTf, [1.0, 1.0]);
        for (int i = 0; i < lpc.Length; i++)
            lpc[i] = 0.5 * (pTf[i] + qTf[i]);
    }

    static double[] Convolve(double[] left, double[] right)
    {
        var output = new double[left.Length + right.Length - 1];
        for (int i = 0; i < left.Length; i++)
        {
            for (int j = 0; j < right.Length; j++)
                output[i + j] += left[i] * right[j];
        }

        return output;
    }
}