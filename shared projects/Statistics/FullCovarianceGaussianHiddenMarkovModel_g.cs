using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Statistics;

/// <summary>
/// Hidden Markov model with a full covariance Gaussian emission at each state.
/// Viterbi and Baum–Welch are the inference methods. The forward and backward recursions inside Baum–Welch run in the log domain.
/// </summary>
public sealed class FullCovarianceGaussianHiddenMarkovModel<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    readonly int _states;
    readonly int _dimension;
    readonly T[] _logInitial;
    readonly T[,] _logTransition;
    readonly T[][] _mean;
    readonly Matrix<T>[] _covariance;

    /// <summary>
    /// Creates a full-covariance Gaussian hidden Markov model with uniform transitions and identity covariances.
    /// </summary>
    /// <param name="states">Number of hidden states.</param>
    /// <param name="dimension">Length of each observation vector.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="states"/> or <paramref name="dimension"/> is less than 1.</exception>
    public FullCovarianceGaussianHiddenMarkovModel(int states, int dimension)
    {
        if (states < 1)
            throw new ArgumentOutOfRangeException(nameof(states));
        if (dimension < 1)
            throw new ArgumentOutOfRangeException(nameof(dimension));
        _states = states;
        _dimension = dimension;
        _logInitial = new T[states];
        _logTransition = new T[states, states];
        _mean = new T[states][];
        _covariance = new Matrix<T>[states];
        T stateLog = T.Log(T.One / T.CreateTruncating(states));
        for (int state = 0; state < states; state++)
        {
            _logInitial[state] = stateLog;
            _mean[state] = new T[dimension];
            _mean[state][0] = T.CreateTruncating(state);
            _covariance[state] = Matrix<T>.Eye(dimension);
            for (int next = 0; next < states; next++)
                _logTransition[state, next] = stateLog;
        }
    }

    /// <summary>Gets the number of hidden states.</summary>
    public int States => _states;

    /// <summary>Replaces the initial distribution, transitions, means, and covariances. Covariances are projected to stay positive definite.</summary>
    public void SetParameters(T[] initial, T[,] transition, T[][] mean, T[][,] covariance)
    {
        if (initial.Length != _states || mean.Length != _states || covariance.Length != _states
            || transition.GetLength(0) != _states || transition.GetLength(1) != _states)
            throw new ArgumentException("The parameter shapes do not match this model.");
        for (int state = 0; state < _states; state++)
        {
            if (mean[state].Length != _dimension || covariance[state].GetLength(0) != _dimension || covariance[state].GetLength(1) != _dimension)
                throw new ArgumentException("The emission parameters must match the observation dimension.");
            _logInitial[state] = LogProbability(initial[state]);
            _mean[state] = (T[])mean[state].Clone();
            _covariance[state] = Project(covariance[state]);
            for (int next = 0; next < _states; next++)
                _logTransition[state, next] = LogProbability(transition[state, next]);
        }
    }

    /// <summary>
    /// Returns the most probable state path. An empty sequence returns an empty path.
    /// </summary>
    /// <param name="observations">Observation vectors.</param>
    /// <returns>The Viterbi state path.</returns>
    public int[] Viterbi(T[][] observations)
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
    /// Reestimates the parameters from one sequence of observation vectors.
    /// </summary>
    /// <param name="observations">Observation vectors.</param>
    /// <param name="iterations">Number of Baum–Welch updates.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="iterations"/> is less than 1.</exception>
    /// <exception cref="ArgumentException"><paramref name="observations"/> is empty.</exception>
    public void BaumWelch(T[][] observations, int iterations)
    {
        if (iterations < 1)
            throw new ArgumentOutOfRangeException(nameof(iterations));
        if (observations.Length == 0)
            throw new ArgumentException("The observation sequence is empty.", nameof(observations));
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
                T weight = T.Zero;
                var mean = new T[_dimension];
                var second = new T[_dimension, _dimension];
                for (int time = 0; time < observations.Length; time++)
                {
                    T responsibility = ExpFinite(gamma[time, state]);
                    weight += responsibility;
                    for (int row = 0; row < _dimension; row++)
                    {
                        mean[row] += responsibility * observations[time][row];
                        for (int column = 0; column < _dimension; column++)
                            second[row, column] += responsibility * observations[time][row] * observations[time][column];
                    }
                }

                if (weight <= T.Zero)
                    continue;
                for (int row = 0; row < _dimension; row++)
                    mean[row] /= weight;
                var covariance = new T[_dimension, _dimension];
                for (int row = 0; row < _dimension; row++)
                    for (int column = 0; column < _dimension; column++)
                        covariance[row, column] = second[row, column] / weight - mean[row] * mean[column];
                _mean[state] = mean;
                _covariance[state] = Project(covariance);
            }
        }
    }

    T[,] ForwardTable(T[][] observations)
    {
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

    T[,] BackwardTable(T[][] observations)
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

    T LogEmission(T[] observation, int state)
    {
        if (observation.Length != _dimension)
            throw new ArgumentException("The observation dimension does not match the model.");
        Matrix<T> factor = _covariance[state].CholeskyDecomposition();
        T logDeterminant = T.Zero;
        var solved = new T[_dimension];
        for (int row = 0; row < _dimension; row++)
        {
            logDeterminant += T.Log(factor[row, row]);
            T sum = observation[row] - _mean[state][row];
            for (int column = 0; column < row; column++)
                sum -= factor[row, column] * solved[column];
            solved[row] = sum / factor[row, row];
        }

        T mahalanobis = T.Zero;
        for (int index = 0; index < solved.Length; index++)
            mahalanobis += solved[index] * solved[index];
        return -T.CreateTruncating(0.5) * (T.CreateTruncating(_dimension) * T.Log(T.CreateTruncating(2 * Math.PI)) + T.CreateTruncating(2) * logDeterminant + mahalanobis);
    }

    static Matrix<T> Project(T[,] covariance)
    {
        int n = covariance.GetLength(0);
        var matrix = new Matrix<T>(n, n);
        for (int row = 0; row < n; row++)
            for (int column = 0; column < n; column++)
                matrix[row, column] = (covariance[row, column] + covariance[column, row]) * T.CreateTruncating(0.5);
        var factors = MatrixDecomposition.SymmetricEigendecomposition(matrix);
        T floor = T.CreateTruncating(1e-8);
        var restored = new Matrix<T>(n, n);
        for (int row = 0; row < n; row++)
        {
            T value = factors.Eigenvalues[row] > floor ? factors.Eigenvalues[row] : floor;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    restored[i, j] += factors.Eigenvectors[i, row] * value * factors.Eigenvectors[j, row];
        }

        return restored;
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
