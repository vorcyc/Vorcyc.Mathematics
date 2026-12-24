using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Filters;

/// <summary>
/// Represents median filter.
/// </summary>
public class MedianFilterFp32 : IFilterFp32, IOnlineFilterFp32
{
    /// <summary>
    /// Gets the size of median filter.
    /// </summary>
    public int Size { get; }

    /// <summary>
    /// Delay line (circular buffer).
    /// </summary>
    private readonly float[] _delayLine;

    /// <summary>
    /// Buffer filled with sorted values from delay line.
    /// </summary>
    private readonly List<float> _sortedSamples;

    /// <summary>
    /// Index of the current sample.
    /// </summary>
    private int _n;

    /// <summary>
    /// Constructs <see cref="MedianFilterFp32"/> of given <paramref name="size"/>.
    /// </summary>
    /// <param name="size">Size of the filter</param>
    public MedianFilterFp32(int size = 9)
    {
        Guard.AgainstEvenNumber(size, "The size of the filter");

        Size = size;

        _sortedSamples = Enumerable.Repeat(0f, Size).ToList();
        _delayLine = new float[Size];
    }

    /// <summary>
    /// Applies filter to entire <paramref name="signal"/> and returns new filtered signal.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="method">Filtering method</param>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
        => ApplyTo(signal, method, null);

    /// <summary>
    /// Runs the median filter into a new signal at the same sampling rate. method is not used. context selects whether windows run in parallel.
    /// </summary>
    /// <param name="signal">Signal to filter.</param>
    /// <param name="method">Accepted for the filter interface. This method does not branch on it.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>A new filtered signal.</returns>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method, ComputingContext? context = null)
    {
        var output = new float[signal.Length];
        Filter(signal.Samples, output, context);
        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }

    /// <summary>
    /// Applies median filter to <paramref name="input"/> and writes result to <paramref name="output"/>.
    /// </summary>
    public void Filter(ReadOnlySpan<float> input, Span<float> output) => Filter(input, output, null);

    /// <summary>
    /// Applies the median filter. Each output depends only on its window, so those indices may run in parallel.
    /// </summary>
    public void Filter(ReadOnlySpan<float> input, Span<float> output, ComputingContext? context = null)
    {
        if (input.Length < Size || !ComputingContextExecution.UseParallelIndexed(context, input.Length, Size))
        {
            FilterSerial(input, output);
            return;
        }

        float[] src = input.ToArray();
        float[] dst = new float[src.Length];
        int size = Size;
        int half = size / 2;
        ComputingContextExecution.ForEach(context, 0, src.Length, j =>
        {
            var window = new float[size];
            int start = j - half;
            for (int k = 0; k < size; k++)
            {
                int t = start + k;
                window[k] = (uint)t < (uint)src.Length ? src[t] : 0f;
            }

            Array.Sort(window);
            dst[j] = window[half];
        }, size);
        dst.AsSpan(0, Math.Min(dst.Length, output.Length)).CopyTo(output);
        RestoreAfter(src);

        void FilterSerial(ReadOnlySpan<float> source, Span<float> destination)
        {
            Reset();
            int i = 0;
            int j = 0;
            for (i = 0; i < Size / 2; i++)
                Process(source[i]);
            for (; j < source.Length - Size / 2; j++, i++)
                destination[j] = Process(source[i]);
            for (i = 0; i < Size / 2; i++, j++)
                destination[j] = Process(0);
        }
    }

    /// <summary>
    /// Processes one sample.
    /// </summary>
    /// <param name="sample">Input sample</param>
    public float Process(float sample)
    {
        if (_n == Size)
        {
            _n = 0;
        }

        var sampleToRemove = _delayLine[_n];
        _delayLine[_n++] = sample;
                   
        var removeIndex = _sortedSamples.BinarySearch(sampleToRemove);
        _sortedSamples.RemoveAt(removeIndex);

        // insertion like in insertion sort

        int i = _sortedSamples.Count - 1; 

        while (i >= 0 && sample < _sortedSamples[i])
        {
            i--;
        }

        _sortedSamples.Insert(i + 1, sample);

        return _sortedSamples[Size / 2];
    }

    /// <summary>
    /// Resets filter.
    /// </summary>
    private void RestoreAfter(float[] input)
    {
        int total = input.Length + Size / 2;
        _n = total % Size;
        int first = total - Size;
        for (int k = 0; k < Size; k++)
        {
            int t = first + k;
            _delayLine[(_n + k) % Size] = (uint)t < (uint)input.Length ? input[t] : 0f;
        }
        _sortedSamples.Clear();
        _sortedSamples.AddRange(_delayLine);
        _sortedSamples.Sort();
    }

    /// <summary>
    /// Clears the circular delay line and the sorted window, and sets the write index to 0.
    /// </summary>
    public void Reset()
    {
        _n = 0;

        for (var i = 0; i < _sortedSamples.Count; _sortedSamples[i++] = 0) ;

        Array.Clear(_delayLine, 0, Size);
    }
}
