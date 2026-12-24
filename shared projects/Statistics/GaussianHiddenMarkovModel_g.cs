using System.Numerics;

namespace Vorcyc.Mathematics.Statistics;

/// <summary>
/// Hidden Markov model with a diagonal Gaussian emission at each state.
/// Forward likelihood, Viterbi, and Baum–Welch run in the log domain.
/// </summary>
public sealed class GaussianHiddenMarkovModel<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    readonly int _states;
    readonly T[] _logInitial;
    readonly T[,] _logTransition;
    readonly T[] _mean;
    readonly T[] _variance;

    /// <summary>
    /// Creates a diagonal-Gaussian hidden Markov model with uniform transitions, unit variances, and means equal to the state index.
    /// </summary>
    /// <param name="states">Number of hidden states.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="states"/> is less than 1.</exception>
    public GaussianHiddenMarkovModel(int states)
    {
        if (states < 1)
            throw new ArgumentOutOfRangeException(nameof(states));
        _states = states;
        _logInitial = new T[states];
        _logTransition = new T[states, states];
        _mean = new T[states];
        _variance = new T[states];
        T stateLog = T.Log(T.One / T.CreateTruncating(states));
        for (int state = 0; state < states; state++)
        {
            _logInitial[state] = stateLog;
            _mean[state] = T.CreateTruncating(state);
            _variance[state] = T.One;
            for (int next = 0; next < states; next++)
                _logTransition[state, next] = stateLog;
        }
    }

    /// <summary>Gets the number of hidden states.</summary>
    public int States => _states;

    /// <summary>Gets a copy of the Gaussian mean of each state.</summary>
    public T[] Mean
    {
        get
        {
            var values = new T[_states];
            _mean.CopyTo(values, 0);
            return values;
        }
    }

    /// <summary>Gets a copy of the Gaussian variance of each state.</summary>
    public T[] Variance
    {
        get
        {
            var values = new T[_states];
            _variance.CopyTo(values, 0);
            return values;
        }
    }

    /// <summary>Replaces the initial distribution, transitions, and Gaussian parameters. Variances must be positive.</summary>
    public void SetParameters(T[] initial, T[,] transition, T[] mean, T[] variance)
    {
        if (initial.Length != _states || mean.Length != _states || variance.Length != _states
            || transition.GetLength(0) != _states || transition.GetLength(1) != _states)
            throw new ArgumentException("The parameter shapes do not match this model.");
        for (int state = 0; state < _states; state++)
        {
            if (variance[state] <= T.Zero)
                throw new ArgumentOutOfRangeException(nameof(variance));
            _logInitial[state] = LogProbability(initial[state]);
            _mean[state] = mean[state];
            _variance[state] = variance[state];
            for (int next = 0; next < _states; next++)
                _logTransition[state, next] = LogProbability(transition[state, next]);
        }
    }

    /// <summary>
    /// Returns the log probability of an observation sequence.
    /// </summary>
    /// <param name="observations">Scalar observations.</param>
    /// <returns>The log likelihood of <paramref name="observations"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="observations"/> is empty.</exception>
    public T Forward(T[] observations)
    {
        var alpha = ForwardTable(observations);
        int last = observations.Length - 1;
        T total = T.NegativeInfinity;
        for (int state = 0; state < _states; state++)
            total = LogSum(total, alpha[last, state]);
        return total;
    }

    /// <summary>
    /// Returns the most probable state path. An empty sequence returns an empty path.
    /// </summary>
    /// <param name="observations">Scalar observations.</param>
    /// <returns>The Viterbi state path.</returns>
    public int[] Viterbi(T[] observations)
    {
        if (observations.Length == 0)
            return [];
        var delta = new T[observations.Length, _states];
        var pointer = new int[observations.Length, _states];
        for (int state = 0; state < _states; state++)
            delta[0, state] = _logInitial[state] + LogEmission(observations[0], state);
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

                delta[time, state] = best + LogEmission(observations[time], state);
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

    /// <summary>
    /// Reestimates the parameters from one observation sequence.
    /// </summary>
    /// <param name="observations">Scalar observations.</param>
    /// <param name="iterations">Number of Baum–Welch updates.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="iterations"/> is less than 1.</exception>
    /// <exception cref="ArgumentException"><paramref name="observations"/> is empty.</exception>
    public void BaumWelch(T[] observations, int iterations)
    {
        if (iterations < 1)
            throw new ArgumentOutOfRangeException(nameof(iterations));
        if (observations.Length == 0)
            throw new ArgumentException("The observation sequence is empty.", nameof(observations));
        T floor = T.CreateTruncating(1e-8);
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            var alpha = ForwardTable(observations);
            var beta = BackwardTable(observations);
            int last = observations.Length - 1;
            T likelihood = T.NegativeInfinity;
            for (int state = 0; state < _states; state++)
                likelihood = LogSum(likelihood, alpha[last, state]);
            var gamma = new T[observations.Length, _states];
            var nextInitial = new T[_states];
            var nextTransition = new T[_states, _states];
            var transitionMass = new T[_states];
            for (int state = 0; state < _states; state++)
            {
                nextInitial[state] = T.NegativeInfinity;
                transitionMass[state] = T.NegativeInfinity;
                for (int next = 0; next < _states; next++)
                    nextTransition[state, next] = T.NegativeInfinity;
            }

            for (int time = 0; time < observations.Length; time++)
            {
                for (int state = 0; state < _states; state++)
                {
                    gamma[time, state] = alpha[time, state] + beta[time, state] - likelihood;
                    if (time == 0)
                        nextInitial[state] = gamma[time, state];
                    if (time == last)
                        continue;
                    for (int next = 0; next < _states; next++)
                    {
                        T xi = alpha[time, state] + _logTransition[state, next] + LogEmission(observations[time + 1], next) + beta[time + 1, next] - likelihood;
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
                T weight = T.NegativeInfinity;
                T mean = T.Zero;
                T second = T.Zero;
                for (int time = 0; time < observations.Length; time++)
                {
                    T responsibility = ExpFinite(gamma[time, state]);
                    weight += responsibility;
                    mean += responsibility * observations[time];
                    second += responsibility * observations[time] * observations[time];
                }

                if (weight <= T.Zero)
                    continue;
                _mean[state] = mean / weight;
                T centered = second / weight - _mean[state] * _mean[state];
                _variance[state] = centered > floor ? centered : floor;
            }
        }
    }

    T[,] ForwardTable(T[] observations)
    {
        if (observations.Length == 0)
            throw new ArgumentException("The observation sequence is empty.", nameof(observations));
        var alpha = new T[observations.Length, _states];
        for (int state = 0; state < _states; state++)
            alpha[0, state] = _logInitial[state] + LogEmission(observations[0], state);
        for (int time = 1; time < observations.Length; time++)
        {
            for (int state = 0; state < _states; state++)
            {
                T incoming = T.NegativeInfinity;
                for (int previous = 0; previous < _states; previous++)
                    incoming = LogSum(incoming, alpha[time - 1, previous] + _logTransition[previous, state]);
                alpha[time, state] = incoming + LogEmission(observations[time], state);
            }
        }

        return alpha;
    }

    T[,] BackwardTable(T[] observations)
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
                    outgoing = LogSum(outgoing, _logTransition[state, next] + LogEmission(observations[time + 1], next) + beta[time + 1, next]);
                beta[time, state] = outgoing;
            }
        }

        return beta;
    }

    T LogEmission(T observation, int state)
    {
        T variance = _variance[state];
        T delta = observation - _mean[state];
        return -T.CreateTruncating(0.5) * (T.Log(T.CreateTruncating(2 * Math.PI) * variance) + delta * delta / variance);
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
