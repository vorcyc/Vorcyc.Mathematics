using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>Double-precision frequency-domain characteristics.</summary>
public static class FrequencyDomainCharacteristics
{
    /// <summary>Magnitude-weighted mean frequency in hertz.</summary>
    public static double GetCentroid(double[] magnitudes, double samplingRate, int fftLength, ComputingContext? context = null)
    {
        if (fftLength < 1)
            fftLength = Math.Max(1, magnitudes.Length);
        double binWidth = samplingRate / fftLength;
        int n = magnitudes.Length;
        var mode = ComputingContextExecution.ResolveKernelMode(context, n, true, key: DispatchKeys.FreqCentroid, precision: "double");
        if (mode == CpuExecutionMode.Normal || !Vector.IsHardwareAccelerated)
            return CentroidScalar(magnitudes, binWidth);
        return CentroidSimd(magnitudes, binWidth);
    }

    static double CentroidScalar(double[] magnitudes, double binWidth)
    {
        double numerator = 0;
        double denominator = 0;
        for (int i = 0; i < magnitudes.Length; i++)
        {
            numerator += i * binWidth * magnitudes[i];
            denominator += magnitudes[i];
        }

        return denominator > 1e-30 ? numerator / denominator : 0;
    }

    static double CentroidSimd(double[] magnitudes, double binWidth)
    {
        int width = Vector<double>.Count;
        var num = Vector<double>.Zero;
        var den = Vector<double>.Zero;
        int i = 0;
        Span<double> index = stackalloc double[width];
        for (; i + width <= magnitudes.Length; i += width)
        {
            for (int lane = 0; lane < width; lane++)
                index[lane] = (i + lane) * binWidth;
            var mag = new Vector<double>(magnitudes.AsSpan(i, width));
            num += new Vector<double>(index) * mag;
            den += mag;
        }

        double numerator = Vector.Dot(num, Vector<double>.One);
        double denominator = Vector.Dot(den, Vector<double>.One);
        for (; i < magnitudes.Length; i++)
        {
            numerator += i * binWidth * magnitudes[i];
            denominator += magnitudes[i];
        }

        return denominator > 1e-30 ? numerator / denominator : 0;
    }
}
