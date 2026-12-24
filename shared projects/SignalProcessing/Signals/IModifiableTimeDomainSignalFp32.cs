using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>
/// Represents a time-domain signal that supports modification operations such as appending, inserting, removing, and
/// resampling samples.
/// </summary>
public interface IModifiableTimeDomainSignalFp32 : ITimeDomainSignalFp32
{
    /// <summary>
    /// Gets a locked view of the sample buffer.
    /// </summary>
    ModifiableTimeDomainSignalFp32.LockedSamplesView Samples { get; }

    /// <summary>
    /// Queues samples for a later flush. A null or empty block returns immediately.
    /// </summary>
    /// <param name="samples">Sample block to queue.</param>
    /// <param name="cancellationToken">Token observed while waiting for room in the queue.</param>
    /// <returns>A task that completes when the block has been queued.</returns>
    /// <exception cref="ObjectDisposedException">The signal has been disposed.</exception>
    /// <exception cref="OperationCanceledException">The token is canceled while waiting to write.</exception>
    ValueTask AppendAsync(float[] samples, CancellationToken cancellationToken = default);

    /// <summary>
    /// Merges every queued block into the sample buffer.
    /// </summary>
    /// <returns>The number of samples merged, or 0 when nothing is queued.</returns>
    /// <exception cref="ObjectDisposedException">The buffer has been disposed before the merge.</exception>
    int FlushPendingAppends();

    /// <summary>
    /// Inserts samples at index. An index equal to the length appends.
    /// </summary>
    /// <param name="index">Insertion index. It may equal the current length.</param>
    /// <param name="samples">Samples to insert. The array must not be empty.</param>
    /// <exception cref="ArgumentNullException">samples is null.</exception>
    /// <exception cref="ArgumentException">samples is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">index is greater than the length.</exception>
    /// <exception cref="ObjectDisposedException">The buffer has been disposed.</exception>
    void Insert(int index, float[] samples);

    /// <summary>
    /// Converts timePoint to a sample index and inserts samples there.
    /// </summary>
    /// <param name="timePoint">Time converted to an index with the sampling rate.</param>
    /// <param name="samples">Samples to insert.</param>
    /// <exception cref="ArgumentNullException">samples is null.</exception>
    /// <exception cref="ArgumentException">samples is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The converted index is greater than the length.</exception>
    /// <exception cref="ObjectDisposedException">The buffer has been disposed.</exception>
    void Insert(TimeSpan timePoint, float[] samples);

    /// <summary>
    /// Removes count samples starting at index. count 0, or an index equal to the length, does nothing.
    /// </summary>
    /// <param name="index">First sample to remove.</param>
    /// <param name="count">Number of samples to remove. It must not be negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">count is negative, index is out of range, or the span passes the end.</exception>
    /// <exception cref="ObjectDisposedException">The buffer has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The removal would leave no samples.</exception>
    void RemoveRange(int index, int count);

    /// <summary>
    /// Converts the time interval to an index and a count, then removes that range.
    /// </summary>
    /// <param name="startTimePoint">Start time converted to a sample index.</param>
    /// <param name="duration">Duration converted to a sample count.</param>
    /// <exception cref="ArgumentOutOfRangeException">The converted range is outside the signal.</exception>
    /// <exception cref="ObjectDisposedException">The buffer has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The removal would leave no samples.</exception>
    void RemoveRange(TimeSpan startTimePoint, TimeSpan duration);

    /// <summary>
    /// Returns a new modifiable signal at destinationSamplingRate. An equal rate returns a clone. Otherwise each output sample is a Hann-windowed sinc of half-width order. When the rate decreases and filter is null, a 101-tap lowpass is written over this signal's samples before interpolation. A non-null filter is not applied.
    /// </summary>
    /// <param name="destinationSamplingRate">New sampling rate in hertz.</param>
    /// <param name="filter">Not applied. Null still designs a lowpass when the rate decreases, and that lowpass overwrites this signal.</param>
    /// <param name="order">Half-width of the sinc kernel. The default is 15.</param>
    /// <returns>The resampled signal.</returns>
    ModifiableTimeDomainSignalFp32 Resample(float destinationSamplingRate, FirFilterFp32? filter = null, int order = 15);
}
