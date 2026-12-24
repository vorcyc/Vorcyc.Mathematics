namespace Vorcyc.Mathematics.DeepLearning.Modules;

using System.Numerics;
using Vorcyc.Mathematics.DeepLearning;
using Vorcyc.Mathematics.LinearAlgebra;

/// <summary>
/// Group normalization. Each sample is normalized over one group of channels and every spatial position.
/// </summary>
public sealed class BatchGroupNormLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    readonly Parameter<T> _scale;
    readonly Parameter<T> _shift;
    BatchTensor<T>? _normalized;
    T[]? _mean;
    T[]? _variance;

    /// <summary>
    /// Creates a group-normalization layer. Scale starts at one and shift starts at zero.
    /// </summary>
    /// <param name="channels">The number of channels.</param>
    /// <param name="groups">The number of channel groups. It must divide the channel count.</param>
    /// <param name="name">The optional layer name.</param>
    /// <exception cref="ArgumentException">Thrown when a count is not positive or the channel count is not divisible by the group count.</exception>
    public BatchGroupNormLayer(int channels, int groups, string? name = null)
        : base(name)
    {
        if (channels <= 0 || groups <= 0 || channels % groups != 0)
            throw new ArgumentException("The channel count must be divisible by the group count.");
        Channels = channels;
        Groups = groups;
        _scale = new Parameter<T>(new Tensor<T>(1, 1, channels), $"{Name}.scale");
        _shift = new Parameter<T>(new Tensor<T>(1, 1, channels), $"{Name}.shift");
        _scale.Value.Fill(T.One);
        _shift.Value.Fill(T.Zero);
    }

    /// <summary>Gets the number of channels.</summary>
    public int Channels { get; }
    /// <summary>Gets the number of channel groups.</summary>
    public int Groups { get; }
    /// <summary>Gets or sets the constant added inside the variance square root. The initial value is 1e-5.</summary>
    public T Epsilon { get; set; } = T.CreateChecked(1e-5);

    /// <summary>Gets the per-channel scale and shift parameters.</summary>
    public override IReadOnlyList<Parameter<T>> Parameters => [_scale, _shift];

    /// <summary>
    /// Returns the input shape when it has this layer's channel count.
    /// </summary>
    /// <param name="inputShape">The input shape.</param>
    /// <returns>The same shape.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count does not match this layer.</exception>
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != Channels)
            throw new ArgumentException($"Expected {Channels} channels, got {inputShape.Channels}.");
        return inputShape;
    }

    /// <summary>
    /// Normalizes each sample over every group of channels and all spatial positions, then applies the per-channel scale and shift.
    /// </summary>
    /// <param name="input">The input tensor.</param>
    /// <param name="training">Accepted for the layer contract. Group statistics are always computed from the current input.</param>
    /// <returns>The normalized tensor.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count does not match this layer.</exception>
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        GetOutputShape(input.Shape);
        var output = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        _normalized = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int perGroup = Channels / Groups;
        int count = perGroup * input.Height * input.Width;
        _mean = new T[input.Batch * Groups];
        _variance = new T[input.Batch * Groups];
        T epsilon = Epsilon;
        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            for (int group = 0; group < Groups; group++)
            {
                int slot = n * Groups + group;
                T sum = T.Zero;
                int start = group * perGroup;
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                        for (int channel = start; channel < start + perGroup; channel++)
                            sum += input[n, y, x, channel];
                T mean = sum / T.CreateTruncating(count);
                T moment = T.Zero;
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                        for (int channel = start; channel < start + perGroup; channel++)
                        {
                            T delta = input[n, y, x, channel] - mean;
                            moment += delta * delta;
                        }
                T variance = moment / T.CreateTruncating(count);
                _mean[slot] = mean;
                _variance[slot] = variance;
                T invStd = T.One / T.Sqrt(variance + epsilon);
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                        for (int channel = start; channel < start + perGroup; channel++)
                        {
                            T norm = (input[n, y, x, channel] - mean) * invStd;
                            _normalized[n, y, x, channel] = norm;
                            output[n, y, x, channel] = norm * _scale.Value[0, 0, channel] + _shift.Value[0, 0, channel];
                        }
            }
        }, workPerItem: (long)Groups * count);
        CacheForward(input, output);
        return output;
    }

    /// <summary>
    /// Backpropagates through the group normalization and accumulates scale and shift gradients.
    /// </summary>
    /// <param name="gradOutput">The gradient with respect to the normalized output.</param>
    /// <returns>The gradient with respect to the input.</returns>
    /// <exception cref="InvalidOperationException">Thrown when forward has not been called.</exception>
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int perGroup = Channels / Groups;
        int count = perGroup * input.Height * input.Width;
        T countValue = T.CreateTruncating(count);
        T epsilon = Epsilon;
        for (int n = 0; n < input.Batch; n++)
        {
            for (int group = 0; group < Groups; group++)
            {
                int slot = n * Groups + group;
                int start = group * perGroup;
                T invStd = T.One / T.Sqrt(_variance![slot] + epsilon);
                T gradSum = T.Zero;
                T gradDot = T.Zero;
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                        for (int channel = start; channel < start + perGroup; channel++)
                        {
                            T gradNorm = gradOutput[n, y, x, channel] * _scale.Value[0, 0, channel];
                            gradSum += gradNorm;
                            gradDot += gradNorm * _normalized![n, y, x, channel];
                        }
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                        for (int channel = start; channel < start + perGroup; channel++)
                        {
                            T gradNorm = gradOutput[n, y, x, channel] * _scale.Value[0, 0, channel];
                            T norm = _normalized![n, y, x, channel];
                            gradInput[n, y, x, channel] = invStd / countValue * (countValue * gradNorm - gradSum - norm * gradDot);
                        }
            }
        }

        for (int channel = 0; channel < Channels; channel++)
        {
            T shift = T.Zero;
            T scale = T.Zero;
            for (int n = 0; n < input.Batch; n++)
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                    {
                        shift += gradOutput[n, y, x, channel];
                        scale += gradOutput[n, y, x, channel] * _normalized![n, y, x, channel];
                    }
            _shift.Gradient[0, 0, channel] += shift;
            _scale.Gradient[0, 0, channel] += scale;
        }

        return gradInput;
    }
}

/// <summary>
/// Instance normalization. Each sample and channel is normalized over its spatial positions.
/// </summary>
public sealed class BatchInstanceNormLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    readonly Parameter<T> _scale;
    readonly Parameter<T> _shift;
    BatchTensor<T>? _normalized;
    T[]? _variance;

    /// <summary>
    /// Creates an instance-normalization layer. Scale starts at one and shift starts at zero.
    /// </summary>
    /// <param name="channels">The number of channels.</param>
    /// <param name="name">The optional layer name.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="channels"/> is not positive.</exception>
    public BatchInstanceNormLayer(int channels, string? name = null)
        : base(name)
    {
        if (channels <= 0)
            throw new ArgumentOutOfRangeException(nameof(channels));
        Channels = channels;
        _scale = new Parameter<T>(new Tensor<T>(1, 1, channels), $"{Name}.scale");
        _shift = new Parameter<T>(new Tensor<T>(1, 1, channels), $"{Name}.shift");
        _scale.Value.Fill(T.One);
        _shift.Value.Fill(T.Zero);
    }

    /// <summary>Gets the number of channels.</summary>
    public int Channels { get; }
    /// <summary>Gets or sets the constant added inside the variance square root. The initial value is 1e-5.</summary>
    public T Epsilon { get; set; } = T.CreateChecked(1e-5);

    /// <summary>Gets the per-channel scale and shift parameters.</summary>
    public override IReadOnlyList<Parameter<T>> Parameters => [_scale, _shift];

    /// <summary>
    /// Returns the input shape when it has this layer's channel count.
    /// </summary>
    /// <param name="inputShape">The input shape.</param>
    /// <returns>The same shape.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count does not match this layer.</exception>
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != Channels)
            throw new ArgumentException($"Expected {Channels} channels, got {inputShape.Channels}.");
        return inputShape;
    }

    /// <summary>
    /// Normalizes each sample and channel over its spatial positions, then applies the per-channel scale and shift.
    /// </summary>
    /// <param name="input">The input tensor.</param>
    /// <param name="training">Accepted for the layer contract. Statistics are always computed from the current input.</param>
    /// <returns>The normalized tensor.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count does not match this layer, or when the tensor has no spatial position.</exception>
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        GetOutputShape(input.Shape);
        var output = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        _normalized = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int count = input.Height * input.Width;
        if (count < 1)
            throw new ArgumentException("Instance normalization needs a spatial position.");
        _variance = new T[input.Batch * Channels];
        T epsilon = Epsilon;
        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            for (int channel = 0; channel < Channels; channel++)
            {
                T sum = T.Zero;
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                        sum += input[n, y, x, channel];
                T mean = sum / T.CreateTruncating(count);
                T moment = T.Zero;
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                    {
                        T delta = input[n, y, x, channel] - mean;
                        moment += delta * delta;
                    }
                T variance = moment / T.CreateTruncating(count);
                _variance[n * Channels + channel] = variance;
                T invStd = T.One / T.Sqrt(variance + epsilon);
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                    {
                        T norm = (input[n, y, x, channel] - mean) * invStd;
                        _normalized[n, y, x, channel] = norm;
                        output[n, y, x, channel] = norm * _scale.Value[0, 0, channel] + _shift.Value[0, 0, channel];
                    }
            }
        }, workPerItem: (long)Channels * count);
        CacheForward(input, output);
        return output;
    }

    /// <summary>
    /// Backpropagates through the instance normalization and accumulates scale and shift gradients.
    /// </summary>
    /// <param name="gradOutput">The gradient with respect to the normalized output.</param>
    /// <returns>The gradient with respect to the input.</returns>
    /// <exception cref="InvalidOperationException">Thrown when forward has not been called.</exception>
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int count = input.Height * input.Width;
        T countValue = T.CreateTruncating(count);
        T epsilon = Epsilon;
        for (int n = 0; n < input.Batch; n++)
        {
            for (int channel = 0; channel < Channels; channel++)
            {
                T invStd = T.One / T.Sqrt(_variance![n * Channels + channel] + epsilon);
                T gradSum = T.Zero;
                T gradDot = T.Zero;
                T scale = _scale.Value[0, 0, channel];
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                    {
                        T gradNorm = gradOutput[n, y, x, channel] * scale;
                        gradSum += gradNorm;
                        gradDot += gradNorm * _normalized![n, y, x, channel];
                    }
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                    {
                        T gradNorm = gradOutput[n, y, x, channel] * scale;
                        T norm = _normalized![n, y, x, channel];
                        gradInput[n, y, x, channel] = invStd / countValue * (countValue * gradNorm - gradSum - norm * gradDot);
                    }
            }
        }

        for (int channel = 0; channel < Channels; channel++)
        {
            T shift = T.Zero;
            T scale = T.Zero;
            for (int n = 0; n < input.Batch; n++)
                for (int y = 0; y < input.Height; y++)
                    for (int x = 0; x < input.Width; x++)
                    {
                        shift += gradOutput[n, y, x, channel];
                        scale += gradOutput[n, y, x, channel] * _normalized![n, y, x, channel];
                    }
            _shift.Gradient[0, 0, channel] += shift;
            _scale.Gradient[0, 0, channel] += scale;
        }

        return gradInput;
    }
}
