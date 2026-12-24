using System.Numerics;

namespace Vorcyc.Mathematics.Statistics;

/// <summary>
/// Finite-state hidden Markov model with a finite observation alphabet.
/// Forward likelihood, Viterbi, and Baum–Welch run in the log domain.
/// </summary>
public sealed class HiddenMarkovModel<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    readonly int _states;
    readonly int _symbols;
    readonly T[] _logInitial;
    readonly T[,] _logTransition;
    readonly T[,] _logEmission;

    /// <summary>
    /// Creates a uniform hidden Markov model.
    /// </summary>
    /// <param name="states">Number of hidden states.</param>
    /// <param name="symbols">Number of observation symbols.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="states"/> or <paramref name="symbols"/> is less than 1.</exception>
    public HiddenMarkovModel(int states, int symbols)
    {
        if (states < 1 || symbols < 1)
            throw new ArgumentOutOfRangeException(nameof(states));
        _states = states;
        _symbols = symbols;
        _logInitial = new T[states];
        _logTransition = new T[states, states];
        _logEmission = new T[states, symbols];
        T stateLog = T.Log(T.One / T.CreateTruncating(states));
        T symbolLog = T.Log(T.One / T.CreateTruncating(symbols));
        for (int state = 0; state < states; state++)
        {
            _logInitial[state] = stateLog;
            for (int next = 0; next < states; next++)
                _logTransition[state, next] = stateLog;
            for (int symbol = 0; symbol < symbols; symbol++)
                _logEmission[state, symbol] = symbolLog;
        }
    }

    /// <summary>Gets the number of hidden states.</summary>
    public int States => _states;

    /// <summary>Gets the number of observation symbols.</summary>
    public int Symbols => _symbols;

    /// <summary>Gets a copy of the initial-state distribution.</summary>
    public T[] Initial
    {
        get
        {
            var values = new T[_states];
            for (int state = 0; state < _states; state++)
                values[state] = ExpFinite(_logInitial[state]);
            return values;
        }
    }

    /// <summary>Gets a copy of the state-transition matrix. Rows are source states.</summary>
    public T[,] Transition
    {
        get
        {
            var values = new T[_states, _states];
            for (int from = 0; from < _states; from++)
                for (int to = 0; to < _states; to++)
                    values[from, to] = ExpFinite(_logTransition[from, to]);
            return values;
        }
    }

    /// <summary>Gets a copy of the emission matrix. Rows are states and columns are symbols.</summary>
    public T[,] Emission
    {
        get
        {
            var values = new T[_states, _symbols];
            for (int state = 0; state < _states; state++)
                for (int symbol = 0; symbol < _symbols; symbol++)
                    values[state, symbol] = ExpFinite(_logEmission[state, symbol]);
            return values;
        }
    }

    /// <summary>Replaces the parameters. Each row of the matrices, and the initial vector, must be a distribution.</summary>
    public void SetParameters(T[] initial, T[,] transition, T[,] emission)
    {
        if (initial.Length != _states || transition.GetLength(0) != _states || transition.GetLength(1) != _states
            || emission.GetLength(0) != _states || emission.GetLength(1) != _symbols)
            throw new ArgumentException("The parameter shapes do not match this model.");
        CopyLog(initial, _logInitial);
        for (int from = 0; from < _states; from++)
            for (int to = 0; to < _states; to++)
                _logTransition[from, to] = LogProbability(transition[from, to]);
        for (int state = 0; state < _states; state++)
            for (int symbol = 0; symbol < _symbols; symbol++)
                _logEmission[state, symbol] = LogProbability(emission[state, symbol]);
    }

    /// <summary>Returns the log probability of an observation sequence.</summary>
    public T Forward(int[] observations)
    {
        var alpha = ForwardTable(observations);
        int last = observations.Length - 1;
        T total = T.NegativeInfinity;
        for (int state = 0; state < _states; state++)
            total = LogSum(total, alpha[last, state]);
        return total;
    }

    /// <summary>Returns the most probable state path.</summary>
    public int[] Viterbi(int[] observations)
    {
        if (observations.Length == 0)
            return [];
        Validate(observations);
        var delta = new T[observations.Length, _states];
        var pointer = new int[observations.Length, _states];
        for (int state = 0; state < _states; state++)
            delta[0, state] = _logInitial[state] + _logEmission[state, observations[0]];
        for (int time = 1; time < observations.Length; time++)
        {
            for (int state = 0; state < _states; state++)
            {
                T best = T.NegativeInfinity;
                int origin = 0;
                for (int previous = 0; previous < _states; previous++)
                {
                    T score = delta[time - 1, previous] + _logTransition[previous, state];
                    if (score > best)
                    {
                        best = score;
                        origin = previous;
                    }
                }

                delta[time, state] = best + _logEmission[state, observations[time]];
                pointer[time, state] = origin;
            }
        }

        var path = new int[observations.Length];
        T bestEnd = T.NegativeInfinity;
        for (int state = 0; state < _states; state++)
        {
            if (delta[observations.Length - 1, state] > bestEnd)
            {
                bestEnd = delta[observations.Length - 1, state];
                path[^1] = state;
            }
        }

        for (int time = observations.Length - 1; time > 0; time--)
            path[time - 1] = pointer[time, path[time]];
        return path;
    }

    /// <summary>Reestimates the parameters from one observation sequence.</summary>
    public void BaumWelch(int[] observations, int iterations)
    {
        if (iterations < 1)
            throw new ArgumentOutOfRangeException(nameof(iterations));
        Validate(observations);
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            var alpha = ForwardTable(observations);
            var beta = BackwardTable(observations);
            T likelihood = T.NegativeInfinity;
            int last = observations.Length - 1;
            for (int state = 0; state < _states; state++)
                likelihood = LogSum(likelihood, alpha[last, state]);

            var nextInitial = new T[_states];
            var nextTransition = new T[_states, _states];
            var nextEmission = new T[_states, _symbols];
            var transitionMass = new T[_states];
            var emissionMass = new T[_states];
            for (int state = 0; state < _states; state++)
            {
                nextInitial[state] = T.NegativeInfinity;
                transitionMass[state] = T.NegativeInfinity;
                emissionMass[state] = T.NegativeInfinity;
                for (int next = 0; next < _states; next++)
                    nextTransition[state, next] = T.NegativeInfinity;
                for (int symbol = 0; symbol < _symbols; symbol++)
                    nextEmission[state, symbol] = T.NegativeInfinity;
            }

            for (int time = 0; time < observations.Length; time++)
            {
                for (int state = 0; state < _states; state++)
                {
                    T gamma = alpha[time, state] + beta[time, state] - likelihood;
                    nextInitial[state] = time == 0 ? gamma : nextInitial[state];
                    emissionMass[state] = LogSum(emissionMass[state], gamma);
                    nextEmission[state, observations[time]] = LogSum(nextEmission[state, observations[time]], gamma);
                    if (time == observations.Length - 1)
                        continue;
                    for (int next = 0; next < _states; next++)
                    {
                        T xi = alpha[time, state] + _logTransition[state, next] + _logEmission[next, observations[time + 1]]
                            + beta[time + 1, next] - likelihood;
                        nextTransition[state, next] = LogSum(nextTransition[state, next], xi);
                        transitionMass[state] = LogSum(transitionMass[state], xi);
                    }
                }
            }

            for (int state = 0; state < _states; state++)
            {
                _logInitial[state] = nextInitial[state];
                for (int next = 0; next < _states; next++)
                    _logTransition[state, next] = nextTransition[state, next] - transitionMass[state];
                for (int symbol = 0; symbol < _symbols; symbol++)
                    _logEmission[state, symbol] = nextEmission[state, symbol] - emissionMass[state];
            }
        }
    }

    T[,] ForwardTable(int[] observations)
    {
        Validate(observations);
        var alpha = new T[observations.Length, _states];
        for (int state = 0; state < _states; state++)
            alpha[0, state] = _logInitial[state] + _logEmission[state, observations[0]];
        for (int time = 1; time < observations.Length; time++)
        {
            for (int state = 0; state < _states; state++)
            {
                T incoming = T.NegativeInfinity;
                for (int previous = 0; previous < _states; previous++)
                    incoming = LogSum(incoming, alpha[time - 1, previous] + _logTransition[previous, state]);
                alpha[time, state] = incoming + _logEmission[state, observations[time]];
            }
        }

        return alpha;
    }

    T[,] BackwardTable(int[] observations)
    {
        var beta = new T[observations.Length, _states];
        int last = observations.Length - 1;
        for (int state = 0; state < _states; state++)
            beta[last, state] = T.Zero;
        for (int time = last - 1; time >= 0; time--)
        {
            for (int state = 0; state < _states; state++)
            {
                T outgoing = T.NegativeInfinity;
                for (int next = 0; next < _states; next++)
                    outgoing = LogSum(outgoing, _logTransition[state, next] + _logEmission[next, observations[time + 1]] + beta[time + 1, next]);
                beta[time, state] = outgoing;
            }
        }

        return beta;
    }

    void Validate(int[] observations)
    {
        if (observations.Length == 0)
            throw new ArgumentException("The observation sequence is empty.", nameof(observations));
        for (int i = 0; i < observations.Length; i++)
        {
            if ((uint)observations[i] >= (uint)_symbols)
                throw new ArgumentOutOfRangeException(nameof(observations));
        }
    }

    static void CopyLog(T[] source, T[] target)
    {
        for (int i = 0; i < source.Length; i++)
            target[i] = LogProbability(source[i]);
    }

    static T LogProbability(T probability)
    {
        if (probability < T.Zero || probability > T.One || T.IsNaN(probability))
            throw new ArgumentOutOfRangeException(nameof(probability));
        return probability == T.Zero ? T.NegativeInfinity : T.Log(probability);
    }

    static T ExpFinite(T log)
        => T.IsNegativeInfinity(log) ? T.Zero : T.Exp(log);

    static T LogSum(T left, T right)
    {
        if (T.IsNegativeInfinity(left))
            return right;
        if (T.IsNegativeInfinity(right))
            return left;
        T high = left > right ? left : right;
        T low = left > right ? right : left;
        return high + T.Log(T.One + T.Exp(low - high));
    }
}
