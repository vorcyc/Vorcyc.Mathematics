using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>One detected extremum.</summary>
/// <typeparam name="T">Floating-point type of the sample value.</typeparam>
/// <param name="Index">Sample index of the extremum. A flat plateau uses the center index.</param>
/// <param name="Value">Sample value at the extremum.</param>
/// <param name="IsMaximum">True for a local maximum, false for a local minimum.</param>
public readonly record struct Peak<T>(int Index, T Value, bool IsMaximum)
    where T : unmanaged, IFloatingPointIeee754<T>;

/// <summary>Local peak and valley detection.</summary>
public static class PeakDetection
{
    /// <summary>
    /// Finds local maxima and minima. A plateau is reported at its center.
    /// </summary>
    /// <param name="samples">Samples to search. Fewer than three samples returns an empty result.</param>
    /// <param name="maxima">True to report local maxima.</param>
    /// <param name="minima">True to report local minima.</param>
    /// <param name="relativeThreshold">Minimum prominence as a fraction of the sample range. Zero keeps every extremum.</param>
    /// <param name="minDistance">Minimum index distance between extrema of the same kind. Values of 1 or less keep every extremum.</param>
    /// <param name="maxPeaks">Maximum number of extrema to keep, chosen by absolute value. Zero or a negative value keeps every extremum.</param>
    /// <returns>Detected extrema, ordered by sample index.</returns>
    public static Peak<float>[] Find(
        ReadOnlySpan<float> samples,
        bool maxima = true,
        bool minima = false,
        float relativeThreshold = 0f,
        int minDistance = 1,
        int maxPeaks = 0)
        => Find<float>(samples, maxima, minima, relativeThreshold, minDistance, maxPeaks);

    /// <summary>
    /// Finds local maxima and minima. A plateau is reported at its center.
    /// When two extrema of the same kind are closer than <paramref name="minDistance"/>, the one with the smaller absolute value is dropped.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Samples to search. Fewer than three samples returns an empty result.</param>
    /// <param name="maxima">True to report local maxima.</param>
    /// <param name="minima">True to report local minima.</param>
    /// <param name="relativeThreshold">Minimum prominence as a fraction of the sample range. Zero keeps every extremum.</param>
    /// <param name="minDistance">Minimum index distance between extrema of the same kind. Values of 1 or less keep every extremum.</param>
    /// <param name="maxPeaks">Maximum number of extrema to keep, chosen by absolute value. Zero or a negative value keeps every extremum.</param>
    /// <returns>Detected extrema, ordered by sample index.</returns>
    public static Peak<T>[] Find<T>(
        ReadOnlySpan<T> samples,
        bool maxima = true,
        bool minima = false,
        T relativeThreshold = default,
        int minDistance = 1,
        int maxPeaks = 0)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = samples.Length;
        if (n < 3 || (!maxima && !minima))
            return [];

        T min = samples[0], max = samples[0];
        for (int i = 1; i < n; i++)
        {
            if (samples[i] < min) min = samples[i];
            if (samples[i] > max) max = samples[i];
        }

        T range = max - min;
        T threshold = relativeThreshold > T.Zero ? relativeThreshold * range : T.Zero;
        var found = new List<Peak<T>>();
        int i0 = 1;
        while (i0 < n - 1)
        {
            int start = i0;
            int end = i0;
            while (end + 1 < n && samples[end + 1] == samples[start])
                end++;

            if (end >= n - 1)
                break;

            T left = samples[start - 1];
            T right = samples[end + 1];
            T value = samples[start];
            int center = (start + end) / 2;
            bool isMax = value > left && value > right;
            bool isMin = value < left && value < right;
            if (maxima && isMax && (threshold == T.Zero || value - min >= threshold))
                found.Add(new Peak<T>(center, value, true));
            if (minima && isMin && (threshold == T.Zero || max - value >= threshold))
                found.Add(new Peak<T>(center, value, false));

            i0 = end + 1;
        }

        if (minDistance > 1 && found.Count > 1)
            found = Suppress(found, minDistance);

        if (maxPeaks > 0 && found.Count > maxPeaks)
        {
            found.Sort((a, b) => T.Abs(b.Value).CompareTo(T.Abs(a.Value)));
            found.RemoveRange(maxPeaks, found.Count - maxPeaks);
            found.Sort((a, b) => a.Index.CompareTo(b.Index));
        }

        return found.ToArray();
    }

    static List<Peak<T>> Suppress<T>(List<Peak<T>> peaks, int minDistance)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var order = peaks.ToArray();
        Array.Sort(order, (a, b) => T.Abs(b.Value).CompareTo(T.Abs(a.Value)));
        var kept = new List<Peak<T>>();
        foreach (var peak in order)
        {
            bool close = false;
            foreach (var other in kept)
            {
                if (other.IsMaximum == peak.IsMaximum && Math.Abs(other.Index - peak.Index) < minDistance)
                {
                    close = true;
                    break;
                }
            }

            if (!close)
                kept.Add(peak);
        }

        kept.Sort((a, b) => a.Index.CompareTo(b.Index));
        return kept;
    }
}
