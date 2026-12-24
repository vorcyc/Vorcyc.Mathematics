namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base;

using Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>
/// Represents the chain of sequentially connected filters.
/// </summary>
public class FilterChainFp32 : IFilterFp32, IOnlineFilterFp32
{
    /// <summary>
    /// List of filters in the chain.
    /// </summary>
    private readonly List<IOnlineFilterFp32> _filters;

    /// <summary>
    /// Constructs <see cref="FilterChainFp32"/> from collection of <paramref name="filters"/>.
    /// </summary>
    /// <param name="filters">Collection of online filters</param>
    public FilterChainFp32(IEnumerable<IOnlineFilterFp32> filters = null)
    {
        _filters = filters?.ToList() ?? new List<IOnlineFilterFp32>();
    }

    /// <summary>
    /// Constructs <see cref="FilterChainFp32"/> from collection of transfer functions (e.g., SOS sections). 
    /// This constructor creates objects of <see cref="IirFilterFp32"/> under the hood.
    /// </summary>
    /// <param name="tfs">Collection of transfer functions</param>
    public FilterChainFp32(IEnumerable<TransferFunctionFp32> tfs)
    {
        _filters = new List<IOnlineFilterFp32>();

        foreach (var tf in tfs)
        {
            _filters.Add(new IirFilterFp32(tf));
        }
    }

    /// <summary>
    /// Adds <paramref name="filter"/> to the chain.
    /// </summary>
    /// <param name="filter">Online filter</param>
    public void Add(IOnlineFilterFp32 filter) => _filters.Add(filter);

    /// <summary>
    /// Inserts <paramref name="filter"/> at specified <paramref name="index"/> in the chain.
    /// </summary>
    /// <param name="index">Index of the filter in chain</param>
    /// <param name="filter">Online filter</param>
    public void Insert(int index, IOnlineFilterFp32 filter) => _filters.Insert(index, filter);

    /// <summary>
    /// Removes filter at specified <paramref name="index"/> from the chain.
    /// </summary>
    /// <param name="index">Index of the filter in chain</param>
    public void RemoveAt(int index) => _filters.RemoveAt(index);

    /// <summary>
    /// Processes one sample by the chain of filters.
    /// </summary>
    /// <param name="sample">Input sample</param>
    public float Process(float sample)
    {
        var output = sample;

        foreach (var filter in _filters)
        {
            output = filter.Process(output);
        }

        return output;
    }

    /// <summary>
    /// Resets all filters in the chain.
    /// </summary>
    public void Reset()
    {
        foreach (var filter in _filters)
        {
            filter.Reset();
        }
    }

    /// <summary>
    /// Applies filters to entire <paramref name="signal"/> and returns new filtered signal.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="method">Filtering method</param>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto) => this.FilterOnline(signal);
}
