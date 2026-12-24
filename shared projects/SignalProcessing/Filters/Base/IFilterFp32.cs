using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base
{
    /// <summary>
    /// Interface for offline filters.
    /// </summary>
    public interface IFilterFp32
    {
        /// <summary>
        /// Applies filter to entire <paramref name="signal"/> and returns new filtered signal.
        /// </summary>
        /// <param name="signal">Signal</param>
        /// <param name="method">Filtering method</param>
        SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto);
    }
}
