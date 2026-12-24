using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.DeepLearning.Modules;

/// <summary>Long short-term memory layer over the width axis of a batch tensor.</summary>
/// <typeparam name="T">Element type.</typeparam>
public sealed class BatchLstmLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    private readonly Parameter<T> _inputWeights;
    private readonly Parameter<T> _hiddenWeights;
    private readonly Parameter<T> _bias;
    private T[] _cache = [];
    private int _cacheBatch;
    private int _cacheTime;
    private int _cacheHeight;

    /// <summary>Creates an LSTM layer.</summary>
    /// <param name="inputSize">Input feature count.</param>
    /// <param name="hiddenSize">Hidden state size.</param>
    /// <param name="name">Layer name.</param>
    public BatchLstmLayer(int inputSize, int hiddenSize, string? name = null)
        : base(name)
    {
        if (inputSize <= 0 || hiddenSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(inputSize));
        InputSize = inputSize;
        HiddenSize = hiddenSize;
        _inputWeights = new Parameter<T>(new Tensor<T>(inputSize, 4 * hiddenSize, 1), $"{Name}.weight_ih");
        _hiddenWeights = new Parameter<T>(new Tensor<T>(hiddenSize, 4 * hiddenSize, 1), $"{Name}.weight_hh");
        _bias = new Parameter<T>(new Tensor<T>(4 * hiddenSize, 1, 1), $"{Name}.bias");
        TensorUtilities.FillUniformRandom(_inputWeights.Value, T.CreateTruncating(0.1));
        TensorUtilities.FillUniformRandom(_hiddenWeights.Value, T.CreateTruncating(0.1));
        _bias.Value.Fill(T.Zero);
    }

    /// <summary>Input feature count.</summary>
    public int InputSize { get; }

    /// <summary>Hidden state size.</summary>
    public int HiddenSize { get; }

    /// <inheritdoc />
    public override IReadOnlyList<Parameter<T>> Parameters => [_inputWeights, _hiddenWeights, _bias];

    /// <inheritdoc />
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != InputSize)
            throw new ArgumentException($"Expected {InputSize} input channels, got {inputShape.Channels}.");
        return new BatchShape(inputShape.Batch, inputShape.Height, inputShape.Width, HiddenSize);
    }

    /// <inheritdoc />
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        var shape = GetOutputShape(input.Shape);
        var output = new BatchTensor<T>(shape.Batch, shape.Height, shape.Width, shape.Channels);
        int hidden = HiddenSize;
        int gates = 4 * hidden;
        int time = input.Width;
        _cacheBatch = input.Batch;
        _cacheTime = time;
        _cacheHeight = input.Height;
        // Per step: h_prev, c_prev, i, f, g, o, c, h
        int stride = hidden * 8;
        _cache = new T[input.Batch * input.Height * time * stride];

        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            for (int y = 0; y < input.Height; y++)
            {
                var h = new T[hidden];
                var c = new T[hidden];
                for (int t = 0; t < time; t++)
                {
                    int cacheBase = (((n * input.Height + y) * time + t) * stride);
                    h.CopyTo(_cache, cacheBase);
                    c.CopyTo(_cache, cacheBase + hidden);
                    var z = new T[gates];
                    for (int j = 0; j < gates; j++)
                    {
                        T sum = _bias.Value[j, 0, 0];
                        for (int i = 0; i < InputSize; i++)
                            sum += input[n, y, t, i] * _inputWeights.Value[i, j, 0];
                        for (int k = 0; k < hidden; k++)
                            sum += h[k] * _hiddenWeights.Value[k, j, 0];
                        z[j] = sum;
                    }

                    for (int k = 0; k < hidden; k++)
                    {
                        T ig = Sigmoid(z[k]);
                        T fg = Sigmoid(z[hidden + k]);
                        T gg = T.Tanh(z[2 * hidden + k]);
                        T og = Sigmoid(z[3 * hidden + k]);
                        T nextC = fg * c[k] + ig * gg;
                        T nextH = og * T.Tanh(nextC);
                        _cache[cacheBase + 2 * hidden + k] = ig;
                        _cache[cacheBase + 3 * hidden + k] = fg;
                        _cache[cacheBase + 4 * hidden + k] = gg;
                        _cache[cacheBase + 5 * hidden + k] = og;
                        _cache[cacheBase + 6 * hidden + k] = nextC;
                        _cache[cacheBase + 7 * hidden + k] = nextH;
                        c[k] = nextC;
                        h[k] = nextH;
                        output[n, y, t, k] = nextH;
                    }
                }
            }
        }, workPerItem: (long)input.Height * time * hidden * InputSize);

        CacheForward(input, output);
        return output;
    }

    /// <inheritdoc />
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int hidden = HiddenSize;
        int gates = 4 * hidden;
        int stride = hidden * 8;
        for (int n = 0; n < input.Batch; n++)
        {
            for (int y = 0; y < input.Height; y++)
            {
                var dhNext = new T[hidden];
                var dcNext = new T[hidden];
                for (int t = input.Width - 1; t >= 0; t--)
                {
                    int cacheBase = (((n * input.Height + y) * input.Width + t) * stride);
                    var dz = new T[gates];
                    var dhPrev = new T[hidden];
                    for (int k = 0; k < hidden; k++)
                    {
                        T ig = _cache[cacheBase + 2 * hidden + k];
                        T fg = _cache[cacheBase + 3 * hidden + k];
                        T gg = _cache[cacheBase + 4 * hidden + k];
                        T og = _cache[cacheBase + 5 * hidden + k];
                        T cell = _cache[cacheBase + 6 * hidden + k];
                        T prevC = _cache[cacheBase + hidden + k];
                        T tanhC = T.Tanh(cell);
                        T dh = gradOutput[n, y, t, k] + dhNext[k];
                        T dc = dh * og * (T.One - tanhC * tanhC) + dcNext[k];
                        T di = dc * gg;
                        T df = dc * prevC;
                        T dg = dc * ig;
                        T dout = dh * tanhC;
                        dz[k] = di * ig * (T.One - ig);
                        dz[hidden + k] = df * fg * (T.One - fg);
                        dz[2 * hidden + k] = dg * (T.One - gg * gg);
                        dz[3 * hidden + k] = dout * og * (T.One - og);
                        dcNext[k] = dc * fg;
                    }

                    for (int j = 0; j < gates; j++)
                    {
                        _bias.Gradient[j, 0, 0] += dz[j];
                        for (int i = 0; i < InputSize; i++)
                        {
                            _inputWeights.Gradient[i, j, 0] += dz[j] * input[n, y, t, i];
                            gradInput[n, y, t, i] += dz[j] * _inputWeights.Value[i, j, 0];
                        }

                        for (int k = 0; k < hidden; k++)
                        {
                            _hiddenWeights.Gradient[k, j, 0] += dz[j] * _cache[cacheBase + k];
                            dhPrev[k] += dz[j] * _hiddenWeights.Value[k, j, 0];
                        }
                    }

                    dhNext = dhPrev;
                }
            }
        }

        return gradInput;
    }

    static T Sigmoid(T value) => T.One / (T.One + T.Exp(-value));
}

/// <summary>Gated recurrent unit layer over the width axis of a batch tensor.</summary>
/// <typeparam name="T">Element type.</typeparam>
public sealed class BatchGruLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    private readonly Parameter<T> _inputWeights;
    private readonly Parameter<T> _hiddenWeights;
    private readonly Parameter<T> _bias;
    private T[] _cache = [];

    /// <summary>Creates a GRU layer.</summary>
    /// <param name="inputSize">Input feature count.</param>
    /// <param name="hiddenSize">Hidden state size.</param>
    /// <param name="name">Layer name.</param>
    public BatchGruLayer(int inputSize, int hiddenSize, string? name = null)
        : base(name)
    {
        if (inputSize <= 0 || hiddenSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(inputSize));
        InputSize = inputSize;
        HiddenSize = hiddenSize;
        _inputWeights = new Parameter<T>(new Tensor<T>(inputSize, 3 * hiddenSize, 1), $"{Name}.weight_ih");
        _hiddenWeights = new Parameter<T>(new Tensor<T>(hiddenSize, 3 * hiddenSize, 1), $"{Name}.weight_hh");
        _bias = new Parameter<T>(new Tensor<T>(3 * hiddenSize, 1, 1), $"{Name}.bias");
        TensorUtilities.FillUniformRandom(_inputWeights.Value, T.CreateTruncating(0.1));
        TensorUtilities.FillUniformRandom(_hiddenWeights.Value, T.CreateTruncating(0.1));
        _bias.Value.Fill(T.Zero);
    }

    /// <summary>Input feature count.</summary>
    public int InputSize { get; }

    /// <summary>Hidden state size.</summary>
    public int HiddenSize { get; }

    /// <inheritdoc />
    public override IReadOnlyList<Parameter<T>> Parameters => [_inputWeights, _hiddenWeights, _bias];

    /// <inheritdoc />
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != InputSize)
            throw new ArgumentException($"Expected {InputSize} input channels, got {inputShape.Channels}.");
        return new BatchShape(inputShape.Batch, inputShape.Height, inputShape.Width, HiddenSize);
    }

    /// <inheritdoc />
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        var shape = GetOutputShape(input.Shape);
        var output = new BatchTensor<T>(shape.Batch, shape.Height, shape.Width, shape.Channels);
        int hidden = HiddenSize;
        int stride = hidden * 5;
        _cache = new T[input.Batch * input.Height * input.Width * stride];
        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            for (int y = 0; y < input.Height; y++)
            {
                var h = new T[hidden];
                for (int t = 0; t < input.Width; t++)
                {
                    int cacheBase = ((n * input.Height + y) * input.Width + t) * stride;
                    h.CopyTo(_cache, cacheBase);
                    var z = new T[hidden];
                    var r = new T[hidden];
                    var candidate = new T[hidden];
                    for (int k = 0; k < hidden; k++)
                    {
                        T zs = _bias.Value[k, 0, 0];
                        T rs = _bias.Value[hidden + k, 0, 0];
                        for (int i = 0; i < InputSize; i++)
                        {
                            zs += input[n, y, t, i] * _inputWeights.Value[i, k, 0];
                            rs += input[n, y, t, i] * _inputWeights.Value[i, hidden + k, 0];
                        }

                        for (int p = 0; p < hidden; p++)
                        {
                            zs += h[p] * _hiddenWeights.Value[p, k, 0];
                            rs += h[p] * _hiddenWeights.Value[p, hidden + k, 0];
                        }

                        z[k] = Sigmoid(zs);
                        r[k] = Sigmoid(rs);
                    }

                    for (int k = 0; k < hidden; k++)
                    {
                        T ns = _bias.Value[2 * hidden + k, 0, 0];
                        for (int i = 0; i < InputSize; i++)
                            ns += input[n, y, t, i] * _inputWeights.Value[i, 2 * hidden + k, 0];
                        for (int p = 0; p < hidden; p++)
                            ns += r[p] * h[p] * _hiddenWeights.Value[p, 2 * hidden + k, 0];
                        candidate[k] = T.Tanh(ns);
                        T next = (T.One - z[k]) * candidate[k] + z[k] * h[k];
                        _cache[cacheBase + hidden + k] = z[k];
                        _cache[cacheBase + 2 * hidden + k] = r[k];
                        _cache[cacheBase + 3 * hidden + k] = candidate[k];
                        _cache[cacheBase + 4 * hidden + k] = next;
                        output[n, y, t, k] = next;
                    }

                    for (int k = 0; k < hidden; k++)
                        h[k] = output[n, y, t, k];
                }
            }
        }, workPerItem: (long)input.Height * input.Width * hidden * InputSize);
        CacheForward(input, output);
        return output;
    }

    /// <inheritdoc />
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int hidden = HiddenSize;
        int stride = hidden * 5;
        for (int n = 0; n < input.Batch; n++)
        {
            for (int y = 0; y < input.Height; y++)
            {
                var dhNext = new T[hidden];
                for (int t = input.Width - 1; t >= 0; t--)
                {
                    int cacheBase = ((n * input.Height + y) * input.Width + t) * stride;
                    var dz = new T[hidden];
                    var dr = new T[hidden];
                    var dn = new T[hidden];
                    var dhPrev = new T[hidden];
                    for (int k = 0; k < hidden; k++)
                    {
                        T prev = _cache[cacheBase + k];
                        T zg = _cache[cacheBase + hidden + k];
                        T ng = _cache[cacheBase + 3 * hidden + k];
                        T dh = gradOutput[n, y, t, k] + dhNext[k];
                        dn[k] = dh * (T.One - zg) * (T.One - ng * ng);
                        dz[k] = dh * (prev - ng) * zg * (T.One - zg);
                        dhPrev[k] += dh * zg;
                    }

                    for (int p = 0; p < hidden; p++)
                    {
                        T resetGrad = T.Zero;
                        for (int k = 0; k < hidden; k++)
                            resetGrad += dn[k] * _hiddenWeights.Value[p, 2 * hidden + k, 0] * _cache[cacheBase + p];
                        T rg = _cache[cacheBase + 2 * hidden + p];
                        dr[p] = resetGrad * rg * (T.One - rg);
                        dhPrev[p] += resetGrad * rg;
                    }

                    for (int k = 0; k < hidden; k++)
                    {
                        _bias.Gradient[k, 0, 0] += dz[k];
                        _bias.Gradient[hidden + k, 0, 0] += dr[k];
                        _bias.Gradient[2 * hidden + k, 0, 0] += dn[k];
                        for (int i = 0; i < InputSize; i++)
                        {
                            T x = input[n, y, t, i];
                            _inputWeights.Gradient[i, k, 0] += dz[k] * x;
                            _inputWeights.Gradient[i, hidden + k, 0] += dr[k] * x;
                            _inputWeights.Gradient[i, 2 * hidden + k, 0] += dn[k] * x;
                            gradInput[n, y, t, i] += dz[k] * _inputWeights.Value[i, k, 0]
                                + dr[k] * _inputWeights.Value[i, hidden + k, 0]
                                + dn[k] * _inputWeights.Value[i, 2 * hidden + k, 0];
                        }

                        for (int p = 0; p < hidden; p++)
                        {
                            T prev = _cache[cacheBase + p];
                            T rg = _cache[cacheBase + 2 * hidden + p];
                            _hiddenWeights.Gradient[p, k, 0] += dz[k] * prev;
                            _hiddenWeights.Gradient[p, hidden + k, 0] += dr[k] * prev;
                            _hiddenWeights.Gradient[p, 2 * hidden + k, 0] += dn[k] * rg * prev;
                            dhPrev[p] += dz[k] * _hiddenWeights.Value[p, k, 0] + dr[k] * _hiddenWeights.Value[p, hidden + k, 0];
                        }
                    }

                    dhNext = dhPrev;
                }
            }
        }

        return gradInput;
    }

    static T Sigmoid(T value) => T.One / (T.One + T.Exp(-value));
}

/// <summary>Embedding lookup that maps token indices stored in the first channel to vectors.</summary>
/// <typeparam name="T">Element type.</typeparam>
public sealed class BatchEmbeddingLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    private readonly Parameter<T> _table;

    /// <summary>Creates an embedding layer.</summary>
    /// <param name="vocabularySize">Number of embedding rows.</param>
    /// <param name="embeddingSize">Embedding width.</param>
    /// <param name="name">Layer name.</param>
    public BatchEmbeddingLayer(int vocabularySize, int embeddingSize, string? name = null)
        : base(name)
    {
        if (vocabularySize <= 0 || embeddingSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(vocabularySize));
        VocabularySize = vocabularySize;
        EmbeddingSize = embeddingSize;
        _table = new Parameter<T>(new Tensor<T>(embeddingSize, vocabularySize, 1), $"{Name}.weight");
        TensorUtilities.FillUniformRandom(_table.Value, T.CreateTruncating(0.1));
    }

    /// <summary>Number of embedding rows.</summary>
    public int VocabularySize { get; }

    /// <summary>Embedding width.</summary>
    public int EmbeddingSize { get; }

    /// <inheritdoc />
    public override IReadOnlyList<Parameter<T>> Parameters => [_table];

    /// <inheritdoc />
    public override BatchShape GetOutputShape(BatchShape inputShape)
        => new(inputShape.Batch, inputShape.Height, inputShape.Width, EmbeddingSize);

    /// <inheritdoc />
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        var shape = GetOutputShape(input.Shape);
        var output = new BatchTensor<T>(shape.Batch, shape.Height, shape.Width, shape.Channels);
        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            for (int y = 0; y < input.Height; y++)
            {
                for (int t = 0; t < input.Width; t++)
                {
                    int index = Token(input[n, y, t, 0]);
                    for (int e = 0; e < EmbeddingSize; e++)
                        output[n, y, t, e] = _table.Value[e, index, 0];
                }
            }
        }, workPerItem: input.Height * input.Width * EmbeddingSize);
        CacheForward(input, output);
        return output;
    }

    /// <inheritdoc />
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        for (int n = 0; n < input.Batch; n++)
        {
            for (int y = 0; y < input.Height; y++)
            {
                for (int t = 0; t < input.Width; t++)
                {
                    int index = Token(input[n, y, t, 0]);
                    for (int e = 0; e < EmbeddingSize; e++)
                        _table.Gradient[e, index, 0] += gradOutput[n, y, t, e];
                }
            }
        }

        return gradInput;
    }

    int Token(T value)
    {
        int index = int.CreateTruncating(T.Round(value));
        return Math.Clamp(index, 0, VocabularySize - 1);
    }
}

/// <summary>Scaled dot-product self-attention over the width axis.</summary>
/// <typeparam name="T">Element type.</typeparam>
public sealed class BatchAttentionLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    private readonly Parameter<T> _query;
    private readonly Parameter<T> _key;
    private readonly Parameter<T> _value;
    private readonly Parameter<T> _output;
    private T[] _weights = [];

    /// <summary>Creates a scaled dot-product attention layer.</summary>
    /// <param name="modelSize">Feature count of queries, keys, and values.</param>
    /// <param name="name">Layer name.</param>
    public BatchAttentionLayer(int modelSize, string? name = null)
        : base(name)
    {
        if (modelSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(modelSize));
        ModelSize = modelSize;
        _query = CreateWeight($"{Name}.query");
        _key = CreateWeight($"{Name}.key");
        _value = CreateWeight($"{Name}.value");
        _output = CreateWeight($"{Name}.output");
    }

    /// <summary>Feature count.</summary>
    public int ModelSize { get; }

    /// <inheritdoc />
    public override IReadOnlyList<Parameter<T>> Parameters => [_query, _key, _value, _output];

    /// <inheritdoc />
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != ModelSize)
            throw new ArgumentException($"Expected {ModelSize} input channels, got {inputShape.Channels}.");
        return inputShape;
    }

    /// <inheritdoc />
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        GetOutputShape(input.Shape);
        var output = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int time = input.Width;
        int size = ModelSize;
        _weights = new T[input.Batch * input.Height * time * time];
        T scale = T.One / T.Sqrt(T.CreateTruncating(size));
        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            for (int y = 0; y < input.Height; y++)
            {
                var query = Project(input, n, y, _query.Value);
                var key = Project(input, n, y, _key.Value);
                var value = Project(input, n, y, _value.Value);
                var mixed = new T[time * size];
                for (int t = 0; t < time; t++)
                {
                    var scores = new T[time];
                    T max = T.NegativeInfinity;
                    for (int s = 0; s < time; s++)
                    {
                        T dot = T.Zero;
                        for (int d = 0; d < size; d++)
                            dot += query[t * size + d] * key[s * size + d];
                        scores[s] = dot * scale;
                        max = T.Max(max, scores[s]);
                    }

                    T sum = T.Zero;
                    for (int s = 0; s < time; s++)
                    {
                        scores[s] = T.Exp(scores[s] - max);
                        sum += scores[s];
                    }

                    int weightBase = ((n * input.Height + y) * time + t) * time;
                    for (int s = 0; s < time; s++)
                    {
                        scores[s] /= sum;
                        _weights[weightBase + s] = scores[s];
                        for (int d = 0; d < size; d++)
                            mixed[t * size + d] += scores[s] * value[s * size + d];
                    }
                }

                for (int t = 0; t < time; t++)
                {
                    for (int o = 0; o < size; o++)
                    {
                        T sum = T.Zero;
                        for (int d = 0; d < size; d++)
                            sum += mixed[t * size + d] * _output.Value[d, o, 0];
                        output[n, y, t, o] = sum;
                    }
                }
            }
        }, workPerItem: (long)input.Height * time * time * size);
        CacheForward(input, output);
        return output;
    }

    /// <inheritdoc />
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int time = input.Width;
        int size = ModelSize;
        T scale = T.One / T.Sqrt(T.CreateTruncating(size));
        for (int n = 0; n < input.Batch; n++)
        {
            for (int y = 0; y < input.Height; y++)
            {
                var query = Project(input, n, y, _query.Value);
                var key = Project(input, n, y, _key.Value);
                var value = Project(input, n, y, _value.Value);
                var mixed = new T[time * size];
                for (int t = 0; t < time; t++)
                {
                    int weightBase = ((n * input.Height + y) * time + t) * time;
                    for (int s = 0; s < time; s++)
                        for (int d = 0; d < size; d++)
                            mixed[t * size + d] += _weights[weightBase + s] * value[s * size + d];
                }

                var gradMixed = new T[time * size];
                for (int t = 0; t < time; t++)
                {
                    for (int o = 0; o < size; o++)
                    {
                        T go = gradOutput[n, y, t, o];
                        for (int d = 0; d < size; d++)
                        {
                            _output.Gradient[d, o, 0] += mixed[t * size + d] * go;
                            gradMixed[t * size + d] += go * _output.Value[d, o, 0];
                        }
                    }
                }

                var gradQuery = new T[time * size];
                var gradKey = new T[time * size];
                var gradValue = new T[time * size];
                for (int t = 0; t < time; t++)
                {
                    int weightBase = ((n * input.Height + y) * time + t) * time;
                    var gradWeight = new T[time];
                    for (int s = 0; s < time; s++)
                    {
                        T weight = _weights[weightBase + s];
                        for (int d = 0; d < size; d++)
                        {
                            gradWeight[s] += gradMixed[t * size + d] * value[s * size + d];
                            gradValue[s * size + d] += weight * gradMixed[t * size + d];
                        }
                    }

                    T weighted = T.Zero;
                    for (int s = 0; s < time; s++)
                        weighted += gradWeight[s] * _weights[weightBase + s];
                    for (int s = 0; s < time; s++)
                    {
                        T gradScore = _weights[weightBase + s] * (gradWeight[s] - weighted) * scale;
                        for (int d = 0; d < size; d++)
                        {
                            gradQuery[t * size + d] += gradScore * key[s * size + d];
                            gradKey[s * size + d] += gradScore * query[t * size + d];
                        }
                    }
                }

                AccumulateProjection(input, n, y, gradQuery, _query, gradInput);
                AccumulateProjection(input, n, y, gradKey, _key, gradInput);
                AccumulateProjection(input, n, y, gradValue, _value, gradInput);
            }
        }

        return gradInput;
    }

    Parameter<T> CreateWeight(string name)
    {
        var parameter = new Parameter<T>(new Tensor<T>(ModelSize, ModelSize, 1), name);
        TensorUtilities.FillUniformRandom(parameter.Value, T.CreateTruncating(0.1));
        return parameter;
    }

    T[] Project(BatchTensor<T> input, int n, int y, Tensor<T> weight)
    {
        var projected = new T[input.Width * ModelSize];
        for (int t = 0; t < input.Width; t++)
        {
            for (int o = 0; o < ModelSize; o++)
            {
                T sum = T.Zero;
                for (int d = 0; d < ModelSize; d++)
                    sum += input[n, y, t, d] * weight[d, o, 0];
                projected[t * ModelSize + o] = sum;
            }
        }

        return projected;
    }

    static void AccumulateProjection(BatchTensor<T> input, int n, int y, T[] gradient, Parameter<T> weight, BatchTensor<T> gradInput)
    {
        int size = input.Channels;
        for (int t = 0; t < input.Width; t++)
        {
            for (int o = 0; o < size; o++)
            {
                T go = gradient[t * size + o];
                for (int d = 0; d < size; d++)
                {
                    weight.Gradient[d, o, 0] += input[n, y, t, d] * go;
                    gradInput[n, y, t, d] += go * weight.Value[d, o, 0];
                }
            }
        }
    }
}

/// <summary>Bidirectional LSTM that concatenates the forward and backward hidden states.</summary>
/// <typeparam name="T">Element type.</typeparam>
public sealed class BatchBidirectionalLstmLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    private readonly BatchLstmLayer<T> _forward;
    private readonly BatchLstmLayer<T> _backward;

    /// <summary>Creates a bidirectional LSTM layer.</summary>
    /// <param name="inputSize">Input feature count.</param>
    /// <param name="hiddenSize">Hidden state size of each direction.</param>
    /// <param name="name">Layer name.</param>
    public BatchBidirectionalLstmLayer(int inputSize, int hiddenSize, string? name = null)
        : base(name)
    {
        if (inputSize <= 0 || hiddenSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(inputSize));
        InputSize = inputSize;
        HiddenSize = hiddenSize;
        _forward = new BatchLstmLayer<T>(inputSize, hiddenSize, $"{Name}.forward");
        _backward = new BatchLstmLayer<T>(inputSize, hiddenSize, $"{Name}.backward");
    }

    /// <summary>Input feature count.</summary>
    public int InputSize { get; }

    /// <summary>Hidden state size of each direction.</summary>
    public int HiddenSize { get; }

    /// <inheritdoc />
    public override IReadOnlyList<Parameter<T>> Parameters => [.. _forward.Parameters, .. _backward.Parameters];

    /// <inheritdoc />
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != InputSize)
            throw new ArgumentException($"Expected {InputSize} input channels, got {inputShape.Channels}.");
        return new BatchShape(inputShape.Batch, inputShape.Height, inputShape.Width, 2 * HiddenSize);
    }

    /// <inheritdoc />
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        var shape = GetOutputShape(input.Shape);
        var forward = _forward.Forward(input, training);
        var backward = _backward.Forward(ReverseTime(input), training);
        var restored = ReverseTime(backward);
        var output = new BatchTensor<T>(shape.Batch, shape.Height, shape.Width, shape.Channels);
        for (int n = 0; n < shape.Batch; n++)
        {
            for (int y = 0; y < shape.Height; y++)
            {
                for (int t = 0; t < shape.Width; t++)
                {
                    for (int k = 0; k < HiddenSize; k++)
                    {
                        output[n, y, t, k] = forward[n, y, t, k];
                        output[n, y, t, HiddenSize + k] = restored[n, y, t, k];
                    }
                }
            }
        }

        CacheForward(input, output);
        return output;
    }

    /// <inheritdoc />
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var forwardGrad = new BatchTensor<T>(input.Batch, input.Height, input.Width, HiddenSize);
        var backwardGrad = new BatchTensor<T>(input.Batch, input.Height, input.Width, HiddenSize);
        for (int n = 0; n < input.Batch; n++)
        {
            for (int y = 0; y < input.Height; y++)
            {
                for (int t = 0; t < input.Width; t++)
                {
                    for (int k = 0; k < HiddenSize; k++)
                    {
                        forwardGrad[n, y, t, k] = gradOutput[n, y, t, k];
                        backwardGrad[n, y, t, k] = gradOutput[n, y, t, HiddenSize + k];
                    }
                }
            }
        }

        var gradForward = _forward.Backward(forwardGrad);
        var gradBackward = ReverseTime(_backward.Backward(ReverseTime(backwardGrad)));
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        for (int i = 0; i < gradInput.Values.Length; i++)
            gradInput.Values[i] = gradForward.Values[i] + gradBackward.Values[i];
        return gradInput;
    }

    internal static BatchTensor<T> ReverseTime(BatchTensor<T> input)
    {
        var reversed = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        for (int n = 0; n < input.Batch; n++)
            for (int y = 0; y < input.Height; y++)
                for (int t = 0; t < input.Width; t++)
                    for (int c = 0; c < input.Channels; c++)
                        reversed[n, y, t, c] = input[n, y, input.Width - 1 - t, c];
        return reversed;
    }
}

/// <summary>Bidirectional GRU that concatenates the forward and backward hidden states.</summary>
/// <typeparam name="T">Element type.</typeparam>
public sealed class BatchBidirectionalGruLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    private readonly BatchGruLayer<T> _forward;
    private readonly BatchGruLayer<T> _backward;

    /// <summary>Creates a bidirectional GRU layer.</summary>
    /// <param name="inputSize">Input feature count.</param>
    /// <param name="hiddenSize">Hidden state size of each direction.</param>
    /// <param name="name">Layer name.</param>
    public BatchBidirectionalGruLayer(int inputSize, int hiddenSize, string? name = null)
        : base(name)
    {
        if (inputSize <= 0 || hiddenSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(inputSize));
        InputSize = inputSize;
        HiddenSize = hiddenSize;
        _forward = new BatchGruLayer<T>(inputSize, hiddenSize, $"{Name}.forward");
        _backward = new BatchGruLayer<T>(inputSize, hiddenSize, $"{Name}.backward");
    }

    /// <summary>Input feature count.</summary>
    public int InputSize { get; }

    /// <summary>Hidden state size of each direction.</summary>
    public int HiddenSize { get; }

    /// <inheritdoc />
    public override IReadOnlyList<Parameter<T>> Parameters => [.. _forward.Parameters, .. _backward.Parameters];

    /// <inheritdoc />
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != InputSize)
            throw new ArgumentException($"Expected {InputSize} input channels, got {inputShape.Channels}.");
        return new BatchShape(inputShape.Batch, inputShape.Height, inputShape.Width, 2 * HiddenSize);
    }

    /// <inheritdoc />
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        var shape = GetOutputShape(input.Shape);
        var forward = _forward.Forward(input, training);
        var backward = ReverseTime(_backward.Forward(ReverseTime(input), training));
        var output = new BatchTensor<T>(shape.Batch, shape.Height, shape.Width, shape.Channels);
        for (int n = 0; n < shape.Batch; n++)
        {
            for (int y = 0; y < shape.Height; y++)
            {
                for (int t = 0; t < shape.Width; t++)
                {
                    for (int k = 0; k < HiddenSize; k++)
                    {
                        output[n, y, t, k] = forward[n, y, t, k];
                        output[n, y, t, HiddenSize + k] = backward[n, y, t, k];
                    }
                }
            }
        }

        CacheForward(input, output);
        return output;
    }

    /// <inheritdoc />
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var forwardGrad = new BatchTensor<T>(input.Batch, input.Height, input.Width, HiddenSize);
        var backwardGrad = new BatchTensor<T>(input.Batch, input.Height, input.Width, HiddenSize);
        for (int n = 0; n < input.Batch; n++)
        {
            for (int y = 0; y < input.Height; y++)
            {
                for (int t = 0; t < input.Width; t++)
                {
                    for (int k = 0; k < HiddenSize; k++)
                    {
                        forwardGrad[n, y, t, k] = gradOutput[n, y, t, k];
                        backwardGrad[n, y, t, k] = gradOutput[n, y, t, HiddenSize + k];
                    }
                }
            }
        }

        var gradForward = _forward.Backward(forwardGrad);
        var gradBackward = ReverseTime(_backward.Backward(ReverseTime(backwardGrad)));
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        for (int i = 0; i < gradInput.Values.Length; i++)
            gradInput.Values[i] = gradForward.Values[i] + gradBackward.Values[i];
        return gradInput;
    }

    static BatchTensor<T> ReverseTime(BatchTensor<T> input)
    {
        var reversed = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        for (int n = 0; n < input.Batch; n++)
            for (int y = 0; y < input.Height; y++)
                for (int t = 0; t < input.Width; t++)
                    for (int c = 0; c < input.Channels; c++)
                        reversed[n, y, t, c] = input[n, y, input.Width - 1 - t, c];
        return reversed;
    }
}

/// <summary>Multi-head scaled dot-product self-attention with an optional attention mask.</summary>
/// <typeparam name="T">Element type.</typeparam>
public sealed class BatchMultiHeadAttentionLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    private readonly Parameter<T> _query;
    private readonly Parameter<T> _key;
    private readonly Parameter<T> _value;
    private readonly Parameter<T> _output;
    private T[] _weights = [];
    private int _keyTime;
    private BatchTensor<T>? _cachedMemory;

    /// <summary>Creates a multi-head attention layer.</summary>
    /// <param name="modelSize">Feature count. The value must be divisible by <paramref name="headCount"/>.</param>
    /// <param name="headCount">Number of attention heads.</param>
    /// <param name="causalMask">When true, a query cannot attend to later positions.</param>
    /// <param name="name">Layer name.</param>
    public BatchMultiHeadAttentionLayer(int modelSize, int headCount, bool causalMask = false, string? name = null)
        : base(name)
    {
        if (modelSize <= 0 || headCount <= 0 || modelSize % headCount != 0)
            throw new ArgumentOutOfRangeException(nameof(headCount));
        ModelSize = modelSize;
        HeadCount = headCount;
        CausalMask = causalMask;
        _query = CreateWeight($"{Name}.query");
        _key = CreateWeight($"{Name}.key");
        _value = CreateWeight($"{Name}.value");
        _output = CreateWeight($"{Name}.output");
    }

    /// <summary>Feature count.</summary>
    public int ModelSize { get; }

    /// <summary>Number of attention heads.</summary>
    public int HeadCount { get; }

    /// <summary>When true, a query cannot attend to later key positions.</summary>
    public bool CausalMask { get; }

    /// <summary>Allowed attention positions. A true entry lets the query row attend to the key column. Null allows every position.</summary>
    public bool[,]? AttentionMask { get; set; }

    /// <summary>
    /// Cross-attention memory. Null keeps self-attention. Otherwise queries come from the input and keys and values come from this tensor.
    /// The causal mask applies only while this is null.
    /// </summary>
    public BatchTensor<T>? Memory { get; set; }

    /// <summary>Head width.</summary>
    public int HeadSize => ModelSize / HeadCount;

    /// <inheritdoc />
    public override IReadOnlyList<Parameter<T>> Parameters => [_query, _key, _value, _output];

    /// <inheritdoc />
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != ModelSize)
            throw new ArgumentException($"Expected {ModelSize} input channels, got {inputShape.Channels}.");
        return inputShape;
    }

    /// <inheritdoc />
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        GetOutputShape(input.Shape);
        var memory = Memory;
        int time = input.Width;
        int keyTime = memory == null ? time : memory.Width;
        if (memory != null && (memory.Batch != input.Batch || memory.Height != input.Height || memory.Channels != ModelSize))
            throw new ArgumentException("Memory must match the query batch, height, and channels.");
        _keyTime = keyTime;
        _cachedMemory = memory;
        bool selfAttention = memory == null;
        if (AttentionMask != null && (AttentionMask.GetLength(0) != time || AttentionMask.GetLength(1) != keyTime))
            throw new ArgumentException("The attention mask must have one row per query position and one column per key position.");
        var output = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int size = ModelSize;
        int heads = HeadCount;
        int head = HeadSize;
        _weights = new T[input.Batch * input.Height * heads * time * keyTime];
        T scale = T.One / T.Sqrt(T.CreateTruncating(head));
        var keySource = memory ?? input;
        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            for (int y = 0; y < input.Height; y++)
            {
                var query = Project(input, n, y, _query.Value);
                var key = Project(keySource, n, y, _key.Value);
                var value = Project(keySource, n, y, _value.Value);
                var mixed = new T[time * size];
                for (int h = 0; h < heads; h++)
                {
                    int offset = h * head;
                    for (int t = 0; t < time; t++)
                    {
                        var scores = new T[keyTime];
                        T max = T.NegativeInfinity;
                        bool any = false;
                        for (int s = 0; s < keyTime; s++)
                        {
                            if (!Allowed(t, s, selfAttention))
                            {
                                scores[s] = T.NegativeInfinity;
                                continue;
                            }

                            T dot = T.Zero;
                            for (int d = 0; d < head; d++)
                                dot += query[t * size + offset + d] * key[s * size + offset + d];
                            scores[s] = dot * scale;
                            max = T.Max(max, scores[s]);
                            any = true;
                        }

                        int weightBase = ((((n * input.Height + y) * heads + h) * time + t) * keyTime);
                        if (!any)
                        {
                            for (int s = 0; s < keyTime; s++)
                                _weights[weightBase + s] = T.Zero;
                            continue;
                        }

                        T sum = T.Zero;
                        for (int s = 0; s < keyTime; s++)
                        {
                            scores[s] = Allowed(t, s, selfAttention) ? T.Exp(scores[s] - max) : T.Zero;
                            sum += scores[s];
                        }

                        for (int s = 0; s < keyTime; s++)
                        {
                            scores[s] = sum == T.Zero ? T.Zero : scores[s] / sum;
                            _weights[weightBase + s] = scores[s];
                            for (int d = 0; d < head; d++)
                                mixed[t * size + offset + d] += scores[s] * value[s * size + offset + d];
                        }
                    }
                }

                for (int t = 0; t < time; t++)
                {
                    for (int o = 0; o < size; o++)
                    {
                        T sum = T.Zero;
                        for (int d = 0; d < size; d++)
                            sum += mixed[t * size + d] * _output.Value[d, o, 0];
                        output[n, y, t, o] = sum;
                    }
                }
            }
        }, workPerItem: (long)input.Height * heads * time * keyTime * head);
        CacheForward(input, output);
        return output;
    }

    /// <inheritdoc />
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var memory = _cachedMemory;
        var keySource = memory ?? input;
        bool selfAttention = memory == null;
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        var gradMemory = selfAttention
            ? gradInput
            : new BatchTensor<T>(keySource.Batch, keySource.Height, keySource.Width, keySource.Channels);
        int time = input.Width;
        int keyTime = _keyTime;
        int size = ModelSize;
        int heads = HeadCount;
        int head = HeadSize;
        T scale = T.One / T.Sqrt(T.CreateTruncating(head));
        for (int n = 0; n < input.Batch; n++)
        {
            for (int y = 0; y < input.Height; y++)
            {
                var query = Project(input, n, y, _query.Value);
                var key = Project(keySource, n, y, _key.Value);
                var value = Project(keySource, n, y, _value.Value);
                var mixed = new T[time * size];
                for (int h = 0; h < heads; h++)
                {
                    int offset = h * head;
                    for (int t = 0; t < time; t++)
                    {
                        int weightBase = ((((n * input.Height + y) * heads + h) * time + t) * keyTime);
                        for (int s = 0; s < keyTime; s++)
                            for (int d = 0; d < head; d++)
                                mixed[t * size + offset + d] += _weights[weightBase + s] * value[s * size + offset + d];
                    }
                }

                var gradMixed = new T[time * size];
                for (int t = 0; t < time; t++)
                {
                    for (int o = 0; o < size; o++)
                    {
                        T go = gradOutput[n, y, t, o];
                        for (int d = 0; d < size; d++)
                        {
                            _output.Gradient[d, o, 0] += mixed[t * size + d] * go;
                            gradMixed[t * size + d] += go * _output.Value[d, o, 0];
                        }
                    }
                }

                var gradQuery = new T[time * size];
                var gradKey = new T[keyTime * size];
                var gradValue = new T[keyTime * size];
                for (int h = 0; h < heads; h++)
                {
                    int offset = h * head;
                    for (int t = 0; t < time; t++)
                    {
                        int weightBase = ((((n * input.Height + y) * heads + h) * time + t) * keyTime);
                        var gradWeight = new T[keyTime];
                        for (int s = 0; s < keyTime; s++)
                        {
                            T weight = _weights[weightBase + s];
                            for (int d = 0; d < head; d++)
                            {
                                gradWeight[s] += gradMixed[t * size + offset + d] * value[s * size + offset + d];
                                gradValue[s * size + offset + d] += weight * gradMixed[t * size + offset + d];
                            }
                        }

                        T weighted = T.Zero;
                        for (int s = 0; s < keyTime; s++)
                            weighted += gradWeight[s] * _weights[weightBase + s];
                        for (int s = 0; s < keyTime; s++)
                        {
                            if (_weights[weightBase + s] == T.Zero && !Allowed(t, s, selfAttention))
                                continue;
                            T gradScore = _weights[weightBase + s] * (gradWeight[s] - weighted) * scale;
                            for (int d = 0; d < head; d++)
                            {
                                gradQuery[t * size + offset + d] += gradScore * key[s * size + offset + d];
                                gradKey[s * size + offset + d] += gradScore * query[t * size + offset + d];
                            }
                        }
                    }
                }

                AccumulateProjection(input, n, y, gradQuery, _query, gradInput);
                AccumulateProjection(keySource, n, y, gradKey, _key, gradMemory);
                AccumulateProjection(keySource, n, y, gradValue, _value, gradMemory);
            }
        }

        return gradInput;
    }

    bool Allowed(int query, int key, bool selfAttention)
    {
        if (selfAttention && CausalMask && key > query)
            return false;
        return AttentionMask == null || AttentionMask[query, key];
    }

    Parameter<T> CreateWeight(string name)
    {
        var parameter = new Parameter<T>(new Tensor<T>(ModelSize, ModelSize, 1), name);
        TensorUtilities.FillUniformRandom(parameter.Value, T.CreateTruncating(0.1));
        return parameter;
    }

    T[] Project(BatchTensor<T> input, int n, int y, Tensor<T> weight)
    {
        var projected = new T[input.Width * ModelSize];
        for (int t = 0; t < input.Width; t++)
        {
            for (int o = 0; o < ModelSize; o++)
            {
                T sum = T.Zero;
                for (int d = 0; d < ModelSize; d++)
                    sum += input[n, y, t, d] * weight[d, o, 0];
                projected[t * ModelSize + o] = sum;
            }
        }

        return projected;
    }

    static void AccumulateProjection(BatchTensor<T> input, int n, int y, T[] gradient, Parameter<T> weight, BatchTensor<T> gradInput)
    {
        int size = input.Channels;
        for (int t = 0; t < input.Width; t++)
        {
            for (int o = 0; o < size; o++)
            {
                T go = gradient[t * size + o];
                for (int d = 0; d < size; d++)
                {
                    weight.Gradient[d, o, 0] += input[n, y, t, d] * go;
                    gradInput[n, y, t, d] += go * weight.Value[d, o, 0];
                }
            }
        }
    }
}

/// <summary>Plain recurrent layer over the width axis. Each step is h_t = tanh(W_ih x_t + W_hh h_{t-1} + b).</summary>
public sealed class BatchRnnLayer<T> : BatchLayerBase<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    readonly Parameter<T> _inputWeights;
    readonly Parameter<T> _hiddenWeights;
    readonly Parameter<T> _bias;
    T[] _cache = [];

    /// <summary>
    /// Creates a tanh recurrent layer. Input and recurrent weights are drawn uniformly from -0.1 to 0.1, and the bias starts at zero.
    /// </summary>
    /// <param name="inputSize">The number of input features at each time step.</param>
    /// <param name="hiddenSize">The number of hidden units.</param>
    /// <param name="name">The optional layer name.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="inputSize"/> or <paramref name="hiddenSize"/> is not positive.</exception>
    public BatchRnnLayer(int inputSize, int hiddenSize, string? name = null)
        : base(name)
    {
        if (inputSize <= 0 || hiddenSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(inputSize));
        InputSize = inputSize;
        HiddenSize = hiddenSize;
        _inputWeights = new Parameter<T>(new Tensor<T>(inputSize, hiddenSize, 1), $"{Name}.weight_ih");
        _hiddenWeights = new Parameter<T>(new Tensor<T>(hiddenSize, hiddenSize, 1), $"{Name}.weight_hh");
        _bias = new Parameter<T>(new Tensor<T>(hiddenSize, 1, 1), $"{Name}.bias");
        TensorUtilities.FillUniformRandom(_inputWeights.Value, T.CreateTruncating(0.1));
        TensorUtilities.FillUniformRandom(_hiddenWeights.Value, T.CreateTruncating(0.1));
        _bias.Value.Fill(T.Zero);
    }

    /// <summary>Gets the number of input features at each time step.</summary>
    public int InputSize { get; }
    /// <summary>Gets the number of hidden units.</summary>
    public int HiddenSize { get; }

    /// <summary>Gets the input weights, recurrent weights, and bias.</summary>
    public override IReadOnlyList<Parameter<T>> Parameters => [_inputWeights, _hiddenWeights, _bias];

    /// <summary>
    /// Returns a shape with the same batch, height, and width, and with the hidden size as the channel count.
    /// </summary>
    /// <param name="inputShape">The input shape. Width is the time axis.</param>
    /// <returns>The output shape.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count is not the input size.</exception>
    public override BatchShape GetOutputShape(BatchShape inputShape)
    {
        if (inputShape.Channels != InputSize)
            throw new ArgumentException($"Expected {InputSize} input channels, got {inputShape.Channels}.");
        return new BatchShape(inputShape.Batch, inputShape.Height, inputShape.Width, HiddenSize);
    }

    /// <summary>
    /// Runs the recurrence from left to right along the width axis. Each height row is an independent sequence.
    /// </summary>
    /// <param name="input">The input sequences.</param>
    /// <param name="training">Accepted for the layer contract. The recurrence does not change when the flag is false.</param>
    /// <returns>The hidden state at every time step.</returns>
    /// <exception cref="ArgumentException">Thrown when the channel count is not the input size.</exception>
    public override BatchTensor<T> Forward(BatchTensor<T> input, bool training = true)
    {
        var shape = GetOutputShape(input.Shape);
        var output = new BatchTensor<T>(shape.Batch, shape.Height, shape.Width, shape.Channels);
        int hidden = HiddenSize;
        int time = input.Width;
        _cache = new T[input.Batch * input.Height * time * hidden * 2];
        NeuralParallel.ForEach(0, input.Batch, n =>
        {
            for (int y = 0; y < input.Height; y++)
            {
                var state = new T[hidden];
                for (int t = 0; t < time; t++)
                {
                    int cacheBase = ((n * input.Height + y) * time + t) * hidden * 2;
                    for (int k = 0; k < hidden; k++)
                    {
                        T sum = _bias.Value[k, 0, 0];
                        for (int i = 0; i < InputSize; i++)
                            sum += input[n, y, t, i] * _inputWeights.Value[i, k, 0];
                        for (int j = 0; j < hidden; j++)
                            sum += state[j] * _hiddenWeights.Value[j, k, 0];
                        T next = T.Tanh(sum);
                        _cache[cacheBase + k] = sum;
                        _cache[cacheBase + hidden + k] = state[k];
                        state[k] = next;
                        output[n, y, t, k] = next;
                    }
                }
            }
        }, workPerItem: (long)input.Height * time * hidden * (InputSize + hidden));
        CacheForward(input, output);
        return output;
    }

    /// <summary>
    /// Backpropagates through time from the last width position and accumulates input, recurrent, and bias gradients.
    /// </summary>
    /// <param name="gradOutput">The gradient with respect to each hidden state.</param>
    /// <returns>The gradient with respect to the input sequences.</returns>
    /// <exception cref="InvalidOperationException">Thrown when forward has not been called.</exception>
    public override BatchTensor<T> Backward(BatchTensor<T> gradOutput)
    {
        EnsureCached();
        var input = CachedInput!;
        var gradInput = new BatchTensor<T>(input.Batch, input.Height, input.Width, input.Channels);
        int hidden = HiddenSize;
        for (int n = 0; n < input.Batch; n++)
        {
            for (int y = 0; y < input.Height; y++)
            {
                var dhNext = new T[hidden];
                for (int t = input.Width - 1; t >= 0; t--)
                {
                    int cacheBase = ((n * input.Height + y) * input.Width + t) * hidden * 2;
                    var dz = new T[hidden];
                    var dhPrev = new T[hidden];
                    for (int k = 0; k < hidden; k++)
                    {
                        T activation = T.Tanh(_cache[cacheBase + k]);
                        T dh = gradOutput[n, y, t, k] + dhNext[k];
                        dz[k] = dh * (T.One - activation * activation);
                        _bias.Gradient[k, 0, 0] += dz[k];
                    }

                    for (int k = 0; k < hidden; k++)
                    {
                        for (int i = 0; i < InputSize; i++)
                        {
                            _inputWeights.Gradient[i, k, 0] += dz[k] * input[n, y, t, i];
                            gradInput[n, y, t, i] += dz[k] * _inputWeights.Value[i, k, 0];
                        }

                        for (int j = 0; j < hidden; j++)
                        {
                            _hiddenWeights.Gradient[j, k, 0] += dz[k] * _cache[cacheBase + hidden + j];
                            dhPrev[j] += dz[k] * _hiddenWeights.Value[j, k, 0];
                        }
                    }

                    dhNext = dhPrev;
                }
            }
        }

        return gradInput;
    }
}
