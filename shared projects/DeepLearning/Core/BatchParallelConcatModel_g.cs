namespace Vorcyc.Mathematics.DeepLearning;

using System.Numerics;

/// <summary>
/// Runs two batch branches on the same input and concatenates their outputs along channels.
/// </summary>
public sealed class BatchParallelConcatModel<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    private int _leftChannels;

    /// <summary>
    /// Creates a model that runs both branches on the same input and concatenates their channel axes.
    /// </summary>
    /// <param name="left">The first branch.</param>
    /// <param name="right">The second branch.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="left"/> or <paramref name="right"/> is null.</exception>
    public BatchParallelConcatModel(BatchSequential<T> left, BatchSequential<T> right)
    {
        Left = left ?? throw new ArgumentNullException(nameof(left));
        Right = right ?? throw new ArgumentNullException(nameof(right));
    }

    /// <summary>Gets the first branch.</summary>
    public BatchSequential<T> Left { get; }
    /// <summary>Gets the second branch.</summary>
    public BatchSequential<T> Right { get; }

    /// <summary>Gets the trainable parameters from both branches, left branch first.</summary>
    public IReadOnlyList<Parameter<T>> Parameters
    {
        get
        {
            var list = new List<Parameter<T>>(Left.Parameters.Count + Right.Parameters.Count);
            list.AddRange(Left.Parameters);
            list.AddRange(Right.Parameters);
            return list;
        }
    }

    /// <summary>
    /// Sets every parameter gradient in both branches to zero.
    /// </summary>
    public void ZeroGradients()
    {
        Left.ZeroGradients();
        Right.ZeroGradients();
    }

    /// <summary>
    /// Runs both branches on the same input and concatenates the outputs along the channel axis.
    /// </summary>
    /// <param name="input">The shared input tensor.</param>
    /// <param name="training">Whether each branch should use its training behavior.</param>
    /// <returns>The channel-concatenated output.</returns>
    public BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        var leftOut = Left.Forward(input, training);
        _leftChannels = leftOut.Channels;
        var rightOut = Right.Forward(input, training);
        return BatchTensorUtilities.ConcatChannels(leftOut, rightOut);
    }

    /// <summary>
    /// Splits the output gradient by the channel counts from the last forward pass, backpropagates each branch, and adds the input gradients.
    /// </summary>
    /// <param name="gradOutput">The gradient with respect to the concatenated output.</param>
    /// <returns>The sum of the input gradients from both branches.</returns>
    public BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        int leftChannels = _leftChannels;
        int rightChannels = gradOutput.Channels - leftChannels;
        int plane = gradOutput.Height * gradOutput.Width;
        var gradLeft = new BatchTensor<T>(gradOutput.Batch, gradOutput.Height, gradOutput.Width, leftChannels);
        var gradRight = new BatchTensor<T>(gradOutput.Batch, gradOutput.Height, gradOutput.Width, rightChannels);

        for (int n = 0; n < gradOutput.Batch; n++)
        {
            int outOffset = n * plane * gradOutput.Channels;
            gradOutput.Values.Slice(outOffset, plane * leftChannels)
                .CopyTo(gradLeft.Values.Slice(n * plane * leftChannels, plane * leftChannels));
            gradOutput.Values.Slice(outOffset + plane * leftChannels, plane * rightChannels)
                .CopyTo(gradRight.Values.Slice(n * plane * rightChannels, plane * rightChannels));
        }

        var fromLeft = Left.Backward(gradLeft);
        var fromRight = Right.Backward(gradRight);
        var gradInput = new BatchTensor<T>(fromLeft.Batch, fromLeft.Height, fromLeft.Width, fromLeft.Channels);
        for (int i = 0; i < gradInput.Values.Length; i++)
        {
            gradInput.Values[i] = fromLeft.Values[i] + fromRight.Values[i];
        }

        return gradInput;
    }
}
