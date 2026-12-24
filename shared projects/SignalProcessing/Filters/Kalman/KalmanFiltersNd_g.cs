using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

/// <summary>
/// Discrete Kalman filter whose state, control, and measurement dimensions follow the supplied matrices.
/// </summary>
public sealed class StandardKalmanFilter<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly Matrix<T> _transition;
    readonly Matrix<T> _control;
    readonly Matrix<T> _observation;
    readonly Matrix<T> _processNoise;
    readonly Matrix<T> _measurementNoise;
    Matrix<T> _covariance;
    Matrix<T> _state;

    /// <summary>
    /// Copies the initial state and covariance. The transition must be square, and every other matrix must agree with that state size and with the observation rows.
    /// </summary>
    /// <param name="transition">State transition matrix. It must be square.</param>
    /// <param name="control">Control matrix. Its row count must equal the state size.</param>
    /// <param name="observation">Observation matrix. Its column count must equal the state size.</param>
    /// <param name="processNoise">Process-noise covariance. It must be states by states.</param>
    /// <param name="measurementNoise">Measurement-noise covariance. It must match the observation row count.</param>
    /// <param name="initialState">Initial state. Its length must equal the state size.</param>
    /// <param name="initialCovariance">Initial covariance. It must be states by states.</param>
    /// <exception cref="ArgumentNullException">A required matrix, vector, or delegate is null.</exception>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public StandardKalmanFilter(Matrix<T> transition, Matrix<T> control, Matrix<T> observation, Matrix<T> processNoise, Matrix<T> measurementNoise, T[] initialState, Matrix<T> initialCovariance)
    {
        ArgumentNullException.ThrowIfNull(transition);
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(processNoise);
        ArgumentNullException.ThrowIfNull(measurementNoise);
        ArgumentNullException.ThrowIfNull(initialState);
        ArgumentNullException.ThrowIfNull(initialCovariance);
        int states = transition.Rows;
        if (transition.Columns != states || control.Rows != states || observation.Columns != states
            || processNoise.Rows != states || processNoise.Columns != states
            || measurementNoise.Rows != observation.Rows || measurementNoise.Columns != observation.Rows
            || initialState.Length != states || initialCovariance.Rows != states || initialCovariance.Columns != states)
            throw new ArgumentException("The Kalman matrices do not agree on the state or measurement dimension.");
        _transition = transition;
        _control = control;
        _observation = observation;
        _processNoise = processNoise;
        _measurementNoise = measurementNoise;
        _state = KalmanAlgebra.Column(initialState);
        _covariance = KalmanAlgebra.Copy(initialCovariance);
    }

    /// <summary>
    /// Gets a copy of the current state vector.
    /// </summary>
    public T[] State => KalmanAlgebra.Read(_state);

    /// <summary>
    /// Predicts the state as A x + B u and the covariance as A P A transpose + Q.
    /// </summary>
    /// <param name="control">Control vector. Its length must equal the control column count.</param>
    /// <returns>A copy of the predicted state.</returns>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public T[] Predict(T[] control)
    {
        if (control.Length != _control.Columns)
            throw new ArgumentException("The control dimension does not match the control matrix.", nameof(control));
        _state = KalmanAlgebra.Add(Matrix<T>.Multiply(_transition, _state), Matrix<T>.Multiply(_control, KalmanAlgebra.Column(control)));
        var predicted = Matrix<T>.Multiply(_transition, _covariance);
        _covariance = KalmanAlgebra.Add(Matrix<T>.Multiply(predicted, _transition.Transpose()), _processNoise);
        return State;
    }

    /// <summary>
    /// Applies the Kalman update. The covariance becomes (I - K H) P.
    /// </summary>
    /// <param name="measurement">Measurement vector. Its length must equal the observation row count.</param>
    /// <returns>A copy of the corrected state.</returns>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public T[] Update(T[] measurement)
    {
        if (measurement.Length != _observation.Rows)
            throw new ArgumentException("The measurement dimension does not match the observation matrix.", nameof(measurement));
        var cross = Matrix<T>.Multiply(_covariance, _observation.Transpose());
        var innovation = KalmanAlgebra.Add(Matrix<T>.Multiply(_observation, cross), _measurementNoise);
        var gain = KalmanAlgebra.Gain(cross, innovation);
        var residual = KalmanAlgebra.Subtract(KalmanAlgebra.Column(measurement), Matrix<T>.Multiply(_observation, _state));
        _state = KalmanAlgebra.Add(_state, Matrix<T>.Multiply(gain, residual));
        var identity = Matrix<T>.Eye(_covariance.Rows);
        _covariance = Matrix<T>.Multiply(KalmanAlgebra.Subtract(identity, Matrix<T>.Multiply(gain, _observation)), _covariance);
        return State;
    }
}

/// <summary>
/// Extended Kalman filter. The caller supplies the nonlinear maps and their Jacobians.
/// </summary>
public sealed class ExtendedKalmanFilter<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly Matrix<T> _processNoise;
    readonly Matrix<T> _measurementNoise;
    Matrix<T> _covariance;
    T[] _state;

    /// <summary>
    /// Clones the initial state and copies the covariance. Process noise and the initial covariance must match the state length, and the measurement noise must be square.
    /// </summary>
    /// <param name="processNoise">Process-noise covariance. It must be states by states.</param>
    /// <param name="measurementNoise">Measurement-noise covariance. It must be square.</param>
    /// <param name="initialState">Initial state. Its length is the state dimension.</param>
    /// <param name="initialCovariance">Initial covariance. It must be states by states.</param>
    /// <exception cref="ArgumentNullException">A required matrix, vector, or delegate is null.</exception>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public ExtendedKalmanFilter(Matrix<T> processNoise, Matrix<T> measurementNoise, T[] initialState, Matrix<T> initialCovariance)
    {
        ArgumentNullException.ThrowIfNull(processNoise);
        ArgumentNullException.ThrowIfNull(measurementNoise);
        ArgumentNullException.ThrowIfNull(initialState);
        ArgumentNullException.ThrowIfNull(initialCovariance);
        int states = initialState.Length;
        if (processNoise.Rows != states || processNoise.Columns != states || initialCovariance.Rows != states || initialCovariance.Columns != states)
            throw new ArgumentException("The covariance matrices must match the state dimension.");
        if (measurementNoise.Rows != measurementNoise.Columns)
            throw new ArgumentException("The measurement covariance must be square.", nameof(measurementNoise));
        _processNoise = processNoise;
        _measurementNoise = measurementNoise;
        _state = (T[])initialState.Clone();
        _covariance = KalmanAlgebra.Copy(initialCovariance);
    }

    /// <summary>
    /// Gets a copy of the current state vector.
    /// </summary>
    public T[] State => (T[])_state.Clone();

    /// <summary>
    /// Updates the covariance with the Jacobian, then replaces the state with transition(state, control). The Jacobian must be square in the state, and the transition must keep that length.
    /// </summary>
    /// <param name="control">Control vector passed to the transition and the Jacobian.</param>
    /// <param name="transition">Nonlinear state map. It must return a vector of the same length.</param>
    /// <param name="jacobian">Linearization of the transition at the current state. It must be states by states.</param>
    /// <returns>A copy of the predicted state.</returns>
    /// <exception cref="ArgumentNullException">A required matrix, vector, or delegate is null.</exception>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public T[] Predict(T[] control, Func<T[], T[], T[]> transition, Func<T[], T[], Matrix<T>> jacobian)
    {
        ArgumentNullException.ThrowIfNull(transition);
        ArgumentNullException.ThrowIfNull(jacobian);
        var derivative = jacobian(_state, control);
        if (derivative.Rows != _state.Length || derivative.Columns != _state.Length)
            throw new ArgumentException("The transition Jacobian must be square in the state dimension.", nameof(jacobian));
        var predicted = Matrix<T>.Multiply(derivative, _covariance);
        _covariance = KalmanAlgebra.Add(Matrix<T>.Multiply(predicted, derivative.Transpose()), _processNoise);
        _state = transition(_state, control);
        if (_state.Length != derivative.Rows)
            throw new ArgumentException("The transition must preserve the state dimension.", nameof(transition));
        return State;
    }

    /// <summary>
    /// Corrects the state with the observation Jacobian and the residual measurement minus observation(state). The covariance becomes (I - K H) P.
    /// </summary>
    /// <param name="measurement">Measurement vector.</param>
    /// <param name="observation">Nonlinear measurement map. Its length must equal the measurement length.</param>
    /// <param name="jacobian">Linearization of the observation. Its columns must match the state and its rows must match the measurement and the measurement noise.</param>
    /// <returns>A copy of the corrected state.</returns>
    /// <exception cref="ArgumentNullException">A required matrix, vector, or delegate is null.</exception>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public T[] Update(T[] measurement, Func<T[], T[]> observation, Func<T[], Matrix<T>> jacobian)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(jacobian);
        var derivative = jacobian(_state);
        if (derivative.Columns != _state.Length || derivative.Rows != measurement.Length || derivative.Rows != _measurementNoise.Rows)
            throw new ArgumentException("The observation Jacobian does not match the state and measurement.", nameof(jacobian));
        var predicted = observation(_state);
        if (predicted.Length != measurement.Length)
            throw new ArgumentException("The observation must match the measurement dimension.", nameof(observation));
        var cross = Matrix<T>.Multiply(_covariance, derivative.Transpose());
        var innovation = KalmanAlgebra.Add(Matrix<T>.Multiply(derivative, cross), _measurementNoise);
        var gain = KalmanAlgebra.Gain(cross, innovation);
        var residual = new T[measurement.Length];
        for (int index = 0; index < residual.Length; index++)
            residual[index] = measurement[index] - predicted[index];
        var correction = Matrix<T>.Multiply(gain, KalmanAlgebra.Column(residual));
        for (int index = 0; index < _state.Length; index++)
            _state[index] += correction[index, 0];
        var identity = Matrix<T>.Eye(_state.Length);
        _covariance = Matrix<T>.Multiply(KalmanAlgebra.Subtract(identity, Matrix<T>.Multiply(gain, derivative)), _covariance);
        return State;
    }
}

/// <summary>
/// Unscented Kalman filter using Merwe sigma points. Defaults are alpha = 1e-3, beta = 2, and kappa = 0.
/// </summary>
public sealed class UnscentedKalmanFilter<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly Matrix<T> _processNoise;
    readonly Matrix<T> _measurementNoise;
    readonly T _alpha;
    readonly T _beta;
    readonly T _kappa;
    Matrix<T> _covariance;
    T[] _state;

    /// <summary>
    /// Clones the initial state and copies the covariance. Omitted alpha, beta, and kappa become 1e-3, 2, and 0. initialState and initialCovariance are not null-checked.
    /// </summary>
    /// <param name="processNoise">Process-noise covariance. It must match the state length.</param>
    /// <param name="measurementNoise">Measurement-noise covariance.</param>
    /// <param name="initialState">Initial state. Its length is the state dimension.</param>
    /// <param name="initialCovariance">Initial covariance. It must be states by states.</param>
    /// <param name="alpha">Sigma-point spread. Null uses 1e-3.</param>
    /// <param name="beta">Prior knowledge of the distribution. Null uses 2.</param>
    /// <param name="kappa">Secondary scaling. Null uses 0.</param>
    /// <exception cref="ArgumentNullException">processNoise or measurementNoise is null.</exception>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public UnscentedKalmanFilter(Matrix<T> processNoise, Matrix<T> measurementNoise, T[] initialState, Matrix<T> initialCovariance, T? alpha = null, T? beta = null, T? kappa = null)
    {
        ArgumentNullException.ThrowIfNull(processNoise);
        ArgumentNullException.ThrowIfNull(measurementNoise);
        int states = initialState.Length;
        if (processNoise.Rows != states || processNoise.Columns != states || initialCovariance.Rows != states || initialCovariance.Columns != states)
            throw new ArgumentException("The covariance matrices must match the state dimension.");
        _processNoise = processNoise;
        _measurementNoise = measurementNoise;
        _state = (T[])initialState.Clone();
        _covariance = KalmanAlgebra.Copy(initialCovariance);
        _alpha = alpha ?? T.CreateTruncating(1e-3);
        _beta = beta ?? T.CreateTruncating(2);
        _kappa = kappa ?? T.Zero;
    }

    /// <summary>
    /// Gets a copy of the current state vector.
    /// </summary>
    public T[] State => (T[])_state.Clone();

    /// <summary>
    /// Draws Merwe sigma points, pushes each through transition, and replaces the state and covariance with the weighted mean and the weighted outer products plus the process noise.
    /// </summary>
    /// <param name="control">Control vector passed to every sigma point.</param>
    /// <param name="transition">Nonlinear state map. Each result must keep the state length.</param>
    /// <returns>A copy of the predicted state.</returns>
    /// <exception cref="ArgumentNullException">A required matrix, vector, or delegate is null.</exception>
    /// <exception cref="ArgumentException">A transformed sigma point changes length.</exception>
    public T[] Predict(T[] control, Func<T[], T[], T[]> transition)
    {
        ArgumentNullException.ThrowIfNull(transition);
        var (points, meanWeight, covarianceWeight) = SigmaPoints();
        int states = _state.Length;
        var transformed = new T[points.Length][];
        var mean = new T[states];
        for (int point = 0; point < points.Length; point++)
        {
            transformed[point] = transition(points[point], control);
            if (transformed[point].Length != states)
                throw new ArgumentException("The transition must preserve the state dimension.", nameof(transition));
            for (int index = 0; index < states; index++)
                mean[index] += meanWeight[point] * transformed[point][index];
        }

        var covariance = KalmanAlgebra.Copy(_processNoise);
        for (int point = 0; point < points.Length; point++)
            KalmanAlgebra.AddOuter(covariance, covarianceWeight[point], transformed[point], mean);
        _state = mean;
        _covariance = covariance;
        return State;
    }

    /// <summary>
    /// Pushes the sigma points through observation, builds the innovation covariance from the measurement noise, and applies the Kalman correction.
    /// </summary>
    /// <param name="measurement">Measurement vector.</param>
    /// <param name="observation">Nonlinear measurement map.</param>
    /// <returns>A copy of the corrected state.</returns>
    /// <exception cref="ArgumentNullException">A required matrix, vector, or delegate is null.</exception>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public T[] Update(T[] measurement, Func<T[], T[]> observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        var (points, meanWeight, covarianceWeight) = SigmaPoints();
        int states = _state.Length;
        int observed = measurement.Length;
        var predicted = new T[points.Length][];
        var mean = new T[observed];
        for (int point = 0; point < points.Length; point++)
        {
            predicted[point] = observation(points[point]);
            if (predicted[point].Length != observed)
                throw new ArgumentException("The observation must match the measurement dimension.", nameof(observation));
            for (int index = 0; index < observed; index++)
                mean[index] += meanWeight[point] * predicted[point][index];
        }

        var innovation = KalmanAlgebra.Copy(_measurementNoise);
        var cross = new Matrix<T>(states, observed);
        for (int point = 0; point < points.Length; point++)
        {
            KalmanAlgebra.AddOuter(innovation, covarianceWeight[point], predicted[point], mean);
            for (int row = 0; row < states; row++)
            {
                T stateDelta = points[point][row] - _state[row];
                for (int column = 0; column < observed; column++)
                    cross[row, column] += covarianceWeight[point] * stateDelta * (predicted[point][column] - mean[column]);
            }
        }

        var gain = KalmanAlgebra.Gain(cross, innovation);
        var residual = new T[observed];
        for (int index = 0; index < observed; index++)
            residual[index] = measurement[index] - mean[index];
        var correction = Matrix<T>.Multiply(gain, KalmanAlgebra.Column(residual));
        for (int index = 0; index < states; index++)
            _state[index] += correction[index, 0];
        var gainInnovation = Matrix<T>.Multiply(gain, innovation);
        _covariance = KalmanAlgebra.Subtract(_covariance, Matrix<T>.Multiply(gainInnovation, gain.Transpose()));
        return State;
    }

    (T[][] Points, T[] MeanWeight, T[] CovarianceWeight) SigmaPoints()
    {
        int states = _state.Length;
        T lambda = _alpha * _alpha * (T.CreateTruncating(states) + _kappa) - T.CreateTruncating(states);
        T scale = T.CreateTruncating(states) + lambda;
        if (scale <= T.Zero)
            throw new InvalidOperationException("The unscented scale must be positive.");
        var factor = _covariance.CholeskyDecomposition();
        T spread = T.Sqrt(scale);
        int count = 2 * states + 1;
        var points = new T[count][];
        var meanWeight = new T[count];
        var covarianceWeight = new T[count];
        points[0] = (T[])_state.Clone();
        meanWeight[0] = lambda / scale;
        covarianceWeight[0] = meanWeight[0] + (T.One - _alpha * _alpha + _beta);
        T other = T.One / (T.CreateTruncating(2) * scale);
        for (int index = 0; index < states; index++)
        {
            var plus = (T[])_state.Clone();
            var minus = (T[])_state.Clone();
            for (int row = 0; row < states; row++)
            {
                T step = spread * factor[row, index];
                plus[row] += step;
                minus[row] -= step;
            }

            points[index + 1] = plus;
            points[states + index + 1] = minus;
            meanWeight[index + 1] = other;
            meanWeight[states + index + 1] = other;
            covarianceWeight[index + 1] = other;
            covarianceWeight[states + index + 1] = other;
        }

        return (points, meanWeight, covarianceWeight);
    }
}

/// <summary>
/// Bootstrap particle filter with diagonal process and measurement noise.
/// The filter resamples with the multinomial method when the effective sample size falls below half the particle count.
/// </summary>
public sealed class ParticleFilter<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly T[] _processStd;
    readonly T[] _measurementStd;
    readonly T[][] _particles;
    readonly double[] _logWeights;
    readonly System.Random _random;

    /// <summary>
    /// Draws count particles from initialMean plus initialStd times a standard normal sample, with equal log weights. seed initializes the random source and defaults to 1.
    /// </summary>
    /// <param name="count">Number of particles. It must be at least 1.</param>
    /// <param name="initialMean">Mean of the initial cloud. It must not be empty.</param>
    /// <param name="initialStd">Standard deviation of each state component. Its length must equal initialMean.</param>
    /// <param name="processStd">Process-noise standard deviation of each state component. Its length must equal initialMean.</param>
    /// <param name="measurementStd">Measurement-noise standard deviation. It must not be empty.</param>
    /// <param name="seed">Seed for the random source. The default is 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">count is less than 1.</exception>
    /// <exception cref="ArgumentException">initialMean is empty, a state-noise array has a different length, or measurementStd is empty.</exception>
    public ParticleFilter(int count, T[] initialMean, T[] initialStd, T[] processStd, T[] measurementStd, int seed = 1)
    {
        if (count < 1)
            throw new ArgumentOutOfRangeException(nameof(count));
        if (initialMean.Length == 0 || initialStd.Length != initialMean.Length || processStd.Length != initialMean.Length)
            throw new ArgumentException("The state noise arrays must match the state dimension.");
        if (measurementStd.Length == 0)
            throw new ArgumentException("The measurement noise is empty.", nameof(measurementStd));
        _processStd = (T[])processStd.Clone();
        _measurementStd = (T[])measurementStd.Clone();
        _particles = new T[count][];
        _logWeights = new double[count];
        _random = new System.Random(seed);
        double logWeight = -Math.Log(count);
        for (int particle = 0; particle < count; particle++)
        {
            _logWeights[particle] = logWeight;
            _particles[particle] = new T[initialMean.Length];
            for (int index = 0; index < initialMean.Length; index++)
                _particles[particle][index] = initialMean[index] + initialStd[index] * T.CreateTruncating(Gaussian());
        }
    }

    /// <summary>
    /// Gets the number of particles.
    /// </summary>
    public int Particles => _particles.Length;

    /// <summary>
    /// Returns the weighted mean of the particles after the weights are normalized.
    /// </summary>
    /// <returns>The mean state.</returns>
    public T[] Mean()
    {
        var weights = NormalizedWeights();
        var mean = new T[_particles[0].Length];
        for (int particle = 0; particle < _particles.Length; particle++)
        {
            for (int index = 0; index < mean.Length; index++)
                mean[index] += T.CreateTruncating(weights[particle]) * _particles[particle][index];
        }

        return mean;
    }

    /// <summary>
    /// Replaces every particle with transition(particle) plus diagonal Gaussian process noise.
    /// </summary>
    /// <param name="transition">Noise-free state map. It must keep the state length.</param>
    /// <exception cref="ArgumentNullException">A required matrix, vector, or delegate is null.</exception>
    /// <exception cref="ArgumentException">The transition changes the state length.</exception>
    public void Predict(Func<T[], T[]> transition)
    {
        ArgumentNullException.ThrowIfNull(transition);
        for (int particle = 0; particle < _particles.Length; particle++)
        {
            var next = transition(_particles[particle]);
            if (next.Length != _processStd.Length)
                throw new ArgumentException("The transition must preserve the state dimension.", nameof(transition));
            for (int index = 0; index < next.Length; index++)
                next[index] += _processStd[index] * T.CreateTruncating(Gaussian());
            _particles[particle] = next;
        }
    }

    /// <summary>
    /// Adds a diagonal Gaussian log-likelihood for each particle and resamples with the multinomial method when the effective sample size falls below half the particle count.
    /// </summary>
    /// <param name="measurement">Measurement vector. Its length must equal the measurement-noise length.</param>
    /// <param name="observation">Predicted measurement of one particle. Its length must equal the measurement length.</param>
    /// <exception cref="ArgumentNullException">A required matrix, vector, or delegate is null.</exception>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    /// <exception cref="InvalidOperationException">A measurement standard deviation is not positive.</exception>
    public void Update(T[] measurement, Func<T[], T[]> observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (measurement.Length != _measurementStd.Length)
            throw new ArgumentException("The measurement dimension does not match the noise.", nameof(measurement));
        for (int particle = 0; particle < _particles.Length; particle++)
        {
            var predicted = observation(_particles[particle]);
            if (predicted.Length != measurement.Length)
                throw new ArgumentException("The observation must match the measurement dimension.", nameof(observation));
            double logDensity = 0;
            for (int index = 0; index < measurement.Length; index++)
            {
                double std = double.CreateTruncating(_measurementStd[index]);
                double variance = std * std;
                if (variance <= 0)
                    throw new InvalidOperationException("Measurement noise must be positive.");
                double delta = double.CreateTruncating(measurement[index] - predicted[index]);
                logDensity += -0.5 * (delta * delta / variance + Math.Log(2 * Math.PI * variance));
            }

            _logWeights[particle] += logDensity;
        }

        var weights = NormalizedWeights();
        double sumSquares = 0;
        for (int particle = 0; particle < weights.Length; particle++)
            sumSquares += weights[particle] * weights[particle];
        if (sumSquares <= 0 || 1 / sumSquares < _particles.Length / 2.0)
            Resample(weights);
    }

    double[] NormalizedWeights()
    {
        double max = double.NegativeInfinity;
        for (int particle = 0; particle < _logWeights.Length; particle++)
            max = Math.Max(max, _logWeights[particle]);
        var weights = new double[_logWeights.Length];
        double sum = 0;
        for (int particle = 0; particle < weights.Length; particle++)
        {
            weights[particle] = Math.Exp(_logWeights[particle] - max);
            sum += weights[particle];
        }

        if (sum == 0 || double.IsNaN(sum))
        {
            double uniform = 1.0 / weights.Length;
            for (int particle = 0; particle < weights.Length; particle++)
            {
                weights[particle] = uniform;
                _logWeights[particle] = -Math.Log(weights.Length);
            }

            return weights;
        }

        for (int particle = 0; particle < weights.Length; particle++)
        {
            weights[particle] /= sum;
            _logWeights[particle] = Math.Log(weights[particle]);
        }

        return weights;
    }

    void Resample(double[] weights)
    {
        var cumulative = new double[weights.Length];
        double running = 0;
        for (int particle = 0; particle < weights.Length; particle++)
        {
            running += weights[particle];
            cumulative[particle] = running;
        }

        var redrawn = new T[weights.Length][];
        for (int particle = 0; particle < weights.Length; particle++)
        {
            double draw = _random.NextDouble() * running;
            int chosen = 0;
            while (chosen < cumulative.Length - 1 && cumulative[chosen] < draw)
                chosen++;
            redrawn[particle] = (T[])_particles[chosen].Clone();
            _logWeights[particle] = -Math.Log(weights.Length);
        }

        for (int particle = 0; particle < weights.Length; particle++)
            _particles[particle] = redrawn[particle];
    }

    double Gaussian()
    {
        double unit = Math.Max(_random.NextDouble(), 1e-12);
        double angle = _random.NextDouble();
        return Math.Sqrt(-2 * Math.Log(unit)) * Math.Cos(2 * Math.PI * angle);
    }
}

/// <summary>
/// Rauch–Tung–Striebel smoother for the same linear model as <see cref="StandardKalmanFilter{T}"/>.
/// The forward pass stores each filtered and predicted state. The backward gain is <c>P Aᵀ inv(P⁻)</c>.
/// </summary>
public sealed class RauchTungStriebelSmoother<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly Matrix<T> _transition;
    readonly Matrix<T> _control;
    readonly Matrix<T> _observation;
    readonly Matrix<T> _processNoise;
    readonly Matrix<T> _measurementNoise;
    readonly Matrix<T> _initialCovariance;
    readonly T[] _initialState;

    /// <summary>
    /// Stores the linear model and clones the initial state and covariance. It does not filter by itself. The state size must be at least 1.
    /// </summary>
    /// <param name="transition">State transition matrix. It must be square.</param>
    /// <param name="control">Control matrix. Its row count must equal the state size.</param>
    /// <param name="observation">Observation matrix. Its column count must equal the state size.</param>
    /// <param name="processNoise">Process-noise covariance. It must be states by states.</param>
    /// <param name="measurementNoise">Measurement-noise covariance. It must match the observation row count.</param>
    /// <param name="initialState">Initial state. Its length must equal the state size.</param>
    /// <param name="initialCovariance">Initial covariance. It must be states by states.</param>
    /// <exception cref="ArgumentNullException">A required matrix, vector, or delegate is null.</exception>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public RauchTungStriebelSmoother(Matrix<T> transition, Matrix<T> control, Matrix<T> observation, Matrix<T> processNoise, Matrix<T> measurementNoise, T[] initialState, Matrix<T> initialCovariance)
    {
        ArgumentNullException.ThrowIfNull(transition);
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(processNoise);
        ArgumentNullException.ThrowIfNull(measurementNoise);
        ArgumentNullException.ThrowIfNull(initialState);
        ArgumentNullException.ThrowIfNull(initialCovariance);
        int states = transition.Rows;
        if (states < 1 || transition.Columns != states || control.Rows != states || observation.Columns != states
            || processNoise.Rows != states || processNoise.Columns != states
            || measurementNoise.Rows != observation.Rows || measurementNoise.Columns != observation.Rows
            || initialState.Length != states || initialCovariance.Rows != states || initialCovariance.Columns != states)
            throw new ArgumentException("The Kalman matrices do not agree on the state or measurement dimension.");
        _transition = transition;
        _control = control;
        _observation = observation;
        _processNoise = processNoise;
        _measurementNoise = measurementNoise;
        _initialState = (T[])initialState.Clone();
        _initialCovariance = KalmanAlgebra.Copy(initialCovariance);
    }

    /// <summary>
    /// Filters the measurements and then smooths them backwards. Each control and measurement is one time step.
    /// </summary>
    public T[][] Smooth(T[][] controls, T[][] measurements)
    {
        ArgumentNullException.ThrowIfNull(controls);
        ArgumentNullException.ThrowIfNull(measurements);
        if (controls.Length != measurements.Length || controls.Length < 1)
            throw new ArgumentException("The controls and measurements must have the same positive length.");
        int count = measurements.Length;
        var filteredState = new Matrix<T>[count];
        var filteredCovariance = new Matrix<T>[count];
        var predictedState = new Matrix<T>[count];
        var predictedCovariance = new Matrix<T>[count];
        Matrix<T> state = KalmanAlgebra.Column(_initialState);
        Matrix<T> covariance = KalmanAlgebra.Copy(_initialCovariance);
        for (int step = 0; step < count; step++)
        {
            if (controls[step].Length != _control.Columns)
                throw new ArgumentException("The control dimension does not match the control matrix.");
            if (measurements[step].Length != _observation.Rows)
                throw new ArgumentException("The measurement dimension does not match the observation matrix.");
            state = KalmanAlgebra.Add(Matrix<T>.Multiply(_transition, state), Matrix<T>.Multiply(_control, KalmanAlgebra.Column(controls[step])));
            var predicted = Matrix<T>.Multiply(_transition, covariance);
            covariance = KalmanAlgebra.Add(Matrix<T>.Multiply(predicted, _transition.Transpose()), _processNoise);
            predictedState[step] = KalmanAlgebra.Copy(state);
            predictedCovariance[step] = KalmanAlgebra.Copy(covariance);

            var cross = Matrix<T>.Multiply(covariance, _observation.Transpose());
            var innovation = KalmanAlgebra.Add(Matrix<T>.Multiply(_observation, cross), _measurementNoise);
            var gain = KalmanAlgebra.Gain(cross, innovation);
            var residual = KalmanAlgebra.Subtract(KalmanAlgebra.Column(measurements[step]), Matrix<T>.Multiply(_observation, state));
            state = KalmanAlgebra.Add(state, Matrix<T>.Multiply(gain, residual));
            var identity = Matrix<T>.Eye(covariance.Rows);
            covariance = Matrix<T>.Multiply(KalmanAlgebra.Subtract(identity, Matrix<T>.Multiply(gain, _observation)), covariance);
            filteredState[step] = KalmanAlgebra.Copy(state);
            filteredCovariance[step] = KalmanAlgebra.Copy(covariance);
        }

        var smoothed = new T[count][];
        smoothed[count - 1] = KalmanAlgebra.Read(filteredState[count - 1]);
        for (int step = count - 2; step >= 0; step--)
        {
            var cross = Matrix<T>.Multiply(filteredCovariance[step], _transition.Transpose());
            var gain = KalmanAlgebra.Gain(cross, predictedCovariance[step + 1]);
            var correction = KalmanAlgebra.Subtract(KalmanAlgebra.Column(smoothed[step + 1]), predictedState[step + 1]);
            smoothed[step] = KalmanAlgebra.Read(KalmanAlgebra.Add(filteredState[step], Matrix<T>.Multiply(gain, correction)));
        }

        return smoothed;
    }
}

/// <summary>
/// Discrete information filter. The state is recovered by solving the information matrix against the information vector.
/// Prediction converts to covariance form, applies the linear model, and converts back.
/// </summary>
public sealed class InformationFilter<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly Matrix<T> _transition;
    readonly Matrix<T> _control;
    readonly Matrix<T> _observation;
    readonly Matrix<T> _processNoise;
    readonly Matrix<T> _measurementNoise;
    Matrix<T> _information;
    Matrix<T> _vector;

    /// <summary>
    /// Copies the information matrix and sets the information vector to that matrix times initialState.
    /// </summary>
    /// <param name="transition">State transition matrix. It must be square and the state size must be at least 1.</param>
    /// <param name="control">Control matrix. Its row count must equal the state size.</param>
    /// <param name="observation">Observation matrix. Its column count must equal the state size.</param>
    /// <param name="processNoise">Process-noise covariance. It must be states by states.</param>
    /// <param name="measurementNoise">Measurement-noise covariance. It must match the observation row count.</param>
    /// <param name="initialState">Initial state. Its length must equal the state size.</param>
    /// <param name="initialInformation">Initial information matrix. It must be states by states.</param>
    /// <exception cref="ArgumentNullException">A required matrix, vector, or delegate is null.</exception>
    /// <exception cref="ArgumentException">The information-filter matrices do not agree on the state or measurement dimension.</exception>
    public InformationFilter(Matrix<T> transition, Matrix<T> control, Matrix<T> observation, Matrix<T> processNoise, Matrix<T> measurementNoise, T[] initialState, Matrix<T> initialInformation)
    {
        ArgumentNullException.ThrowIfNull(transition);
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(processNoise);
        ArgumentNullException.ThrowIfNull(measurementNoise);
        ArgumentNullException.ThrowIfNull(initialState);
        ArgumentNullException.ThrowIfNull(initialInformation);
        int states = transition.Rows;
        if (states < 1 || transition.Columns != states || control.Rows != states || observation.Columns != states
            || processNoise.Rows != states || processNoise.Columns != states
            || measurementNoise.Rows != observation.Rows || measurementNoise.Columns != observation.Rows
            || initialState.Length != states || initialInformation.Rows != states || initialInformation.Columns != states)
            throw new ArgumentException("The information-filter matrices do not agree on the state or measurement dimension.");
        _transition = transition;
        _control = control;
        _observation = observation;
        _processNoise = processNoise;
        _measurementNoise = measurementNoise;
        _information = KalmanAlgebra.Copy(initialInformation);
        _vector = Matrix<T>.Multiply(_information, KalmanAlgebra.Column(initialState));
    }

    /// <summary>
    /// Gets the state by solving the information matrix against the information vector.
    /// </summary>
    public T[] State => _information.Solve(KalmanAlgebra.Read(_vector));

    /// <summary>
    /// Inverts the information matrix, predicts in covariance form, inverts back, and sets the information vector to the new matrix times the predicted state.
    /// </summary>
    /// <param name="control">Control vector. Its length must equal the control column count.</param>
    /// <returns>The predicted state.</returns>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public T[] Predict(T[] control)
    {
        if (control.Length != _control.Columns)
            throw new ArgumentException("The control dimension does not match the control matrix.", nameof(control));
        var covariance = KalmanAlgebra.Inverse(_information);
        var state = KalmanAlgebra.Column(State);
        var predicted = Matrix<T>.Multiply(_transition, covariance);
        var predictedCovariance = KalmanAlgebra.Add(Matrix<T>.Multiply(predicted, _transition.Transpose()), _processNoise);
        _information = KalmanAlgebra.Inverse(predictedCovariance);
        var predictedState = KalmanAlgebra.Add(Matrix<T>.Multiply(_transition, state), Matrix<T>.Multiply(_control, KalmanAlgebra.Column(control)));
        _vector = Matrix<T>.Multiply(_information, predictedState);
        return State;
    }

    /// <summary>
    /// Adds H transpose times R inverse times H to the information matrix, and the same weights times the measurement to the information vector.
    /// </summary>
    /// <param name="measurement">Measurement vector. Its length must equal the observation row count.</param>
    /// <returns>The corrected state.</returns>
    /// <exception cref="ArgumentException">A matrix or vector does not match the state, control, or measurement dimension.</exception>
    public T[] Update(T[] measurement)
    {
        if (measurement.Length != _observation.Rows)
            throw new ArgumentException("The measurement dimension does not match the observation matrix.", nameof(measurement));
        var measurementInformation = KalmanAlgebra.Inverse(_measurementNoise);
        var weighted = Matrix<T>.Multiply(_observation.Transpose(), measurementInformation);
        _information = KalmanAlgebra.Add(_information, Matrix<T>.Multiply(weighted, _observation));
        _vector = KalmanAlgebra.Add(_vector, Matrix<T>.Multiply(weighted, KalmanAlgebra.Column(measurement)));
        return State;
    }
}

static class KalmanAlgebra
{
    public static Matrix<T> Column<T>(T[] values)
        where T : struct, IFloatingPointIeee754<T>
    {
        var matrix = new Matrix<T>(values.Length, 1);
        for (int index = 0; index < values.Length; index++)
            matrix[index, 0] = values[index];
        return matrix;
    }

    public static T[] Read<T>(Matrix<T> column)
        where T : struct, IFloatingPointIeee754<T>
    {
        var values = new T[column.Rows];
        for (int index = 0; index < values.Length; index++)
            values[index] = column[index, 0];
        return values;
    }

    public static Matrix<T> Copy<T>(Matrix<T> source)
        where T : struct, IFloatingPointIeee754<T>
    {
        var copy = new Matrix<T>(source.Rows, source.Columns);
        for (int row = 0; row < source.Rows; row++)
            for (int column = 0; column < source.Columns; column++)
                copy[row, column] = source[row, column];
        return copy;
    }

    public static Matrix<T> Add<T>(Matrix<T> left, Matrix<T> right)
        where T : struct, IFloatingPointIeee754<T>
    {
        var sum = new Matrix<T>(left.Rows, left.Columns);
        for (int row = 0; row < left.Rows; row++)
            for (int column = 0; column < left.Columns; column++)
                sum[row, column] = left[row, column] + right[row, column];
        return sum;
    }

    public static Matrix<T> Subtract<T>(Matrix<T> left, Matrix<T> right)
        where T : struct, IFloatingPointIeee754<T>
    {
        var difference = new Matrix<T>(left.Rows, left.Columns);
        for (int row = 0; row < left.Rows; row++)
            for (int column = 0; column < left.Columns; column++)
                difference[row, column] = left[row, column] - right[row, column];
        return difference;
    }

    public static Matrix<T> Inverse<T>(Matrix<T> matrix)
        where T : struct, IFloatingPointIeee754<T>
        => Gain(Matrix<T>.Eye(matrix.Rows), matrix);

    public static Matrix<T> Gain<T>(Matrix<T> cross, Matrix<T> innovation)
        where T : struct, IFloatingPointIeee754<T>
    {
        int measurements = innovation.Rows;
        var inverse = new Matrix<T>(measurements, measurements);
        for (int column = 0; column < measurements; column++)
        {
            var basis = new T[measurements];
            basis[column] = T.One;
            var solved = innovation.Solve(basis);
            for (int row = 0; row < measurements; row++)
                inverse[row, column] = solved[row];
        }

        return Matrix<T>.Multiply(cross, inverse);
    }

    public static void AddOuter<T>(Matrix<T> target, T weight, T[] sample, T[] mean)
        where T : struct, IFloatingPointIeee754<T>
    {
        for (int row = 0; row < sample.Length; row++)
        {
            T rowDelta = sample[row] - mean[row];
            for (int column = 0; column < sample.Length; column++)
                target[row, column] += weight * rowDelta * (sample[column] - mean[column]);
        }
    }
}
