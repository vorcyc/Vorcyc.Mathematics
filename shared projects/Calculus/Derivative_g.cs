using System.Numerics;

namespace Vorcyc.Mathematics.Calculus;

/// <summary>
/// Computes derivatives and partial derivatives by finite differences or automatic differentiation.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public class Derivative<T> where T : struct, IFloatingPointIeee754<T>
{


    private readonly SingleVariableFunction<T>? _singleFunc;
    private readonly MultiVariableFunction<T>? _multiFunc;
    private readonly Func<DualNumber<T>, DualNumber<T>>? _singleADFunc;
    private readonly Func<ReadOnlySpan<DualNumber<T>>, DualNumber<T>>? _multiADFunc;
    private readonly bool _isMultiVariable;

    private readonly T _defaultH;
    private readonly T _minH;

    private T[]? _pt;
    private T[]? _ptPlus;
    private T[]? _ptMinus;
    private T[]? _ptPlus2;
    private T[]? _ptMinus2;
    private int _ptDim;

    /// <summary>
    /// Specifies the finite difference method used for numerical differentiation.
    /// </summary>
    /// <remarks>Use this enumeration to select the desired finite difference scheme when performing numerical
    /// differentiation. The available methods include forward, backward, central, and a higher-accuracy central
    /// fourth-order approach. The choice of method affects the accuracy and stability of the derivative
    /// calculation.</remarks>
    public enum Method
    {
        /// <summary>
        /// Represents the forward direction or movement.
        /// </summary>
        Forward,
        /// <summary>
        /// Represents the backward direction or movement.
        /// </summary>
        Backward,
        /// <summary>
        /// Represents the central entity or component within the context of the application.
        /// </summary>
        Central,
        /// <summary>
        /// Represents a central fourth-order finite difference scheme or operator.
        /// </summary>
        /// <remarks>This type is typically used in numerical analysis or scientific computing scenarios
        /// where high-accuracy central difference approximations are required. It may be used for discretizing
        /// derivatives in partial differential equations or similar applications.</remarks>
        CentralFourthOrder
    }

    /// <summary>
    /// Creates a <see cref="Derivative{T}"/> for numerical derivatives of a single-variable function.
    /// </summary>
    /// <param name="func">The function to differentiate.</param>
    /// <param name="defaultH">The step used when an explicit step is not positive.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public Derivative(SingleVariableFunction<T> func, T defaultH)
    {
        _singleFunc = func ?? throw new ArgumentNullException(nameof(func));
        _multiFunc = null;
        _singleADFunc = null;
        _multiADFunc = null;
        _isMultiVariable = false;
        _defaultH = defaultH;
        _minH = T.CreateChecked(1e-15);
    }

    /// <summary>
    /// Creates a <see cref="Derivative{T}"/> for numerical partial derivatives of a multivariate function.
    /// </summary>
    /// <param name="func">The function to differentiate.</param>
    /// <param name="defaultH">The step used when an explicit step is not positive.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public Derivative(MultiVariableFunction<T> func, T defaultH)
    {
        _multiFunc = func ?? throw new ArgumentNullException(nameof(func));
        _singleFunc = null;
        _singleADFunc = null;
        _multiADFunc = null;
        _isMultiVariable = true;
        _defaultH = defaultH;
        _minH = T.CreateChecked(1e-15);
    }

    /// <summary>
    /// Creates a <see cref="Derivative{T}"/> for automatic differentiation of a single-variable dual function.
    /// </summary>
    /// <param name="func">The function written with <see cref="DualNumber{T}"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public Derivative(Func<DualNumber<T>, DualNumber<T>> func)
    {
        _singleADFunc = func ?? throw new ArgumentNullException(nameof(func));
        _singleFunc = null;
        _multiFunc = null;
        _multiADFunc = null;
        _isMultiVariable = false;
        _defaultH = T.CreateChecked(1e-7);
        _minH = T.CreateChecked(1e-15);
    }

    /// <summary>
    /// Creates a <see cref="Derivative{T}"/> for automatic differentiation of a multivariate dual function.
    /// </summary>
    /// <param name="func">The function written with <see cref="DualNumber{T}"/> arguments.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public Derivative(Func<ReadOnlySpan<DualNumber<T>>, DualNumber<T>> func)
    {
        _multiADFunc = func ?? throw new ArgumentNullException(nameof(func));
        _singleFunc = null;
        _multiFunc = null;
        _singleADFunc = null;
        _isMultiVariable = true;
        _defaultH = T.CreateChecked(1e-7);
        _minH = T.CreateChecked(1e-15);
    }

    /// <summary>
    /// Computes a numerical derivative of the bound single-variable function.
    /// </summary>
    /// <param name="x">The point at which the derivative is evaluated.</param>
    /// <param name="order">The derivative order. The default is 1.</param>
    /// <param name="h">The step size. Null selects a step from the magnitude of <paramref name="x"/> and <paramref name="order"/>.</param>
    /// <param name="method">The finite-difference scheme. The default is <see cref="Method.Central"/>.</param>
    /// <returns>The derivative at <paramref name="x"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when this instance was not constructed for a numeric single-variable function.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="order"/> is less than 1, the step is not greater than the minimum step, or <paramref name="order"/> or <paramref name="method"/> is not supported.</exception>
    public T Calculate(T x, int order = 1, T? h = null, Method method = Method.Central)
    {
        if (_isMultiVariable || _singleADFunc != null || _multiADFunc != null)
            throw new InvalidOperationException("This instance does not support numeric single-variable derivative calculation.");
        if (order < 1) throw new ArgumentException("Derivative order must be greater than or equal to 1.", nameof(order));
        T floor = NumericalStep.Optimal(x, order);
        T step = h ?? floor;
        if (step < floor)
            step = floor;
        if (step <= _minH)
            step = T.Max(_defaultH, floor);
        if (step <= _minH)
            throw new ArgumentException($"Step size must be greater than {_minH}.", nameof(h));

        if (order == 1 && method == Method.Central && h is null)
            return NumericalStep.RichardsonFirstOrder(x, _singleFunc!, step);

        if (order == 2 && method == Method.Central && h is null)
            return NumericalStep.RichardsonSecondOrder(x, _singleFunc!, step);

        if (order == 3 && method == Method.Central && h is null)
            return NumericalStep.RichardsonThirdOrder(x, _singleFunc!, step);

        if (order == 4 && method == Method.Central && h is null)
            return NumericalStep.RichardsonFourthOrder(x, _singleFunc!, step);

        return CalculateSingleDerivative(x, order, step, method);
    }

    private T CalculateSingleDerivative(T x, int order, T h, Method method)
    {
        SingleVariableFunction<T> func = _singleFunc!;

        if (method == Method.Central && order is >= 2 and <= 4)
        {
            T two = T.CreateChecked(2);
            T h2 = h * h;
            return order switch
            {
                2 => (func(x + h) - two * func(x) + func(x - h)) / h2,
                3 => (func(x + two * h) - two * func(x + h) + two * func(x - h) - func(x - two * h))
                     / (two * h2 * h),
                4 => (func(x + two * h) - T.CreateChecked(4) * func(x + h) + T.CreateChecked(6) * func(x)
                     - T.CreateChecked(4) * func(x - h) + func(x - two * h)) / (h2 * h2),
                _ => throw new ArgumentException("Unsupported derivative order.")
            };
        }

        if (order == 1)
            return DifferentiateFirstOrder(x, func, h, method);

        SingleVariableFunction<T> lowerOrder = t => CalculateSingleDerivative(t, order - 1, h, method);
        return DifferentiateFirstOrder(x, lowerOrder, h, method);
    }

    private static T DifferentiateFirstOrder(T x, SingleVariableFunction<T> func, T h, Method method)
    {
        T two = T.CreateChecked(2);
        T eight = T.CreateChecked(8);
        T twelve = T.CreateChecked(12);

        return method switch
        {
            Method.Forward => (func(x + h) - func(x)) / h,
            Method.Backward => (func(x) - func(x - h)) / h,
            Method.Central => (func(x + h) - func(x - h)) / (two * h),
            Method.CentralFourthOrder => (-func(x + two * h) + eight * func(x + h) - eight * func(x - h) + func(x - two * h)) / (twelve * h),
            _ => throw new ArgumentException("Unsupported numerical method.")
        };
    }

    /// <summary>
    /// Computes a numerical partial derivative of the bound multivariate function.
    /// </summary>
    /// <param name="point">The point at which the partial derivative is evaluated.</param>
    /// <param name="variableIndex">The index of the variable being differentiated.</param>
    /// <param name="order">The derivative order. The default is 1.</param>
    /// <param name="h">The step size. Null selects a step from the magnitude of the selected coordinate and <paramref name="order"/>.</param>
    /// <param name="method">The finite-difference scheme. The default is <see cref="Method.Central"/>.</param>
    /// <returns>The partial derivative.</returns>
    /// <exception cref="InvalidOperationException">Thrown when this instance was not constructed for a numeric multivariate function.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="point"/> is empty.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="variableIndex"/> is outside <paramref name="point"/>, <paramref name="order"/> is less than 1, the step is not greater than the minimum step, or <paramref name="order"/> or <paramref name="method"/> is not supported.</exception>
    public T CalculatePartial(Span<T> point, int variableIndex, int order = 1, T? h = null, Method method = Method.Central)
    {
        if (!_isMultiVariable || _singleADFunc != null || _multiADFunc != null)
            throw new InvalidOperationException("This instance does not support numeric partial derivative calculation.");
        if (point.IsEmpty) throw new ArgumentNullException(nameof(point));
        if (variableIndex < 0 || variableIndex >= point.Length) throw new ArgumentException("Variable index is out of range.", nameof(variableIndex));
        if (order < 1) throw new ArgumentException("Partial derivative order must be greater than or equal to 1.", nameof(order));
        T floor = NumericalStep.Optimal(point[variableIndex], order);
        T step = h ?? floor;
        if (step < floor)
            step = floor;
        if (step <= _minH)
            step = T.Max(_defaultH, floor);
        if (step <= _minH)
            throw new ArgumentException($"Step size must be greater than {_minH}.", nameof(h));
        return CalculatePartialDerivative(point, variableIndex, order, step, method);
    }

    private T CalculatePartialDerivative(Span<T> point, int variableIndex, int order, T h, Method method)
    {
        int n = point.Length;
        EnsurePartialBuffers(n);
        T Eval(Span<T> p) => _multiFunc!(p);

        if (order == 1)
        {
            point.CopyTo(_ptPlus!);
            point.CopyTo(_ptMinus!);
            _ptPlus![variableIndex] += h;
            if (method == Method.Central || method == Method.CentralFourthOrder)
                _ptMinus![variableIndex] -= h;

            T two = T.CreateChecked(2);
            T eight = T.CreateChecked(8);
            T twelve = T.CreateChecked(12);

            if (method == Method.CentralFourthOrder)
            {
                point.CopyTo(_ptPlus2!);
                point.CopyTo(_ptMinus2!);
                _ptPlus2![variableIndex] += two * h;
                _ptMinus2![variableIndex] -= two * h;
                return (-Eval(_ptPlus2) + eight * Eval(_ptPlus)
                        - eight * Eval(_ptMinus) + Eval(_ptMinus2)) / (twelve * h);
            }

            return method switch
            {
                Method.Forward => (Eval(_ptPlus) - Eval(point)) / h,
                Method.Backward => (Eval(point) - Eval(_ptMinus)) / h,
                Method.Central => (Eval(_ptPlus) - Eval(_ptMinus)) / (two * h),
                _ => throw new ArgumentException("Unsupported numerical method.")
            };
        }

        if (method == Method.Central && order is >= 2 and <= 4)
        {
            T two = T.CreateChecked(2);
            T h2 = h * h;
            point.CopyTo(_pt!);
            point.CopyTo(_ptPlus!);
            point.CopyTo(_ptMinus!);
            _ptPlus![variableIndex] += h;
            _ptMinus![variableIndex] -= h;

            point.CopyTo(_ptPlus2!);
            point.CopyTo(_ptMinus2!);
            _ptPlus2![variableIndex] += two * h;
            _ptMinus2![variableIndex] -= two * h;

            return order switch
            {
                2 => (Eval(_ptPlus) - two * Eval(_pt) + Eval(_ptMinus)) / h2,
                3 => (Eval(_ptPlus2) - two * Eval(_ptPlus) + two * Eval(_ptMinus) - Eval(_ptMinus2)) / (two * h2 * h),
                4 => (Eval(_ptPlus2) - T.CreateChecked(4) * Eval(_ptPlus) + T.CreateChecked(6) * Eval(_pt)
                     - T.CreateChecked(4) * Eval(_ptMinus) + Eval(_ptMinus2)) / (h2 * h2),
                _ => throw new ArgumentException("Unsupported derivative order.")
            };
        }

        T xi = point[variableIndex];
        point.CopyTo(_pt!);
        return NumericalStep.CentralFirst(xi, h, t =>
        {
            _pt![variableIndex] = t;
            return CalculatePartialDerivative(_pt, variableIndex, order - 1, h, method);
        });
    }

    private void EnsurePartialBuffers(int n)
    {
        if (n <= _ptDim && _pt is not null)
            return;

        _ptDim = n;
        _pt = new T[n];
        _ptPlus = new T[n];
        _ptMinus = new T[n];
        _ptPlus2 = new T[n];
        _ptMinus2 = new T[n];
    }

    /// <summary>
    /// Computes the first derivative with forward-mode automatic differentiation.
    /// </summary>
    /// <param name="x">The point at which the derivative is evaluated.</param>
    /// <returns>The derivative at <paramref name="x"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when this instance was not constructed with a single-variable dual function.</exception>
    public T CalculateAD(T x)
    {
        if (_singleADFunc == null) throw new InvalidOperationException("This instance does not support single-variable automatic differentiation.");
        DualNumber<T> input = new DualNumber<T>(x, T.One);
        return _singleADFunc(input).Deriv;
    }

    /// <summary>
    /// Computes the second derivative of a hyper-dual function at <paramref name="x"/>.
    /// </summary>
    /// <param name="x">The point at which the second derivative is evaluated.</param>
    /// <param name="func">The function written with <see cref="HyperDualNumber{T}"/>.</param>
    /// <returns>The second derivative, read from the mixed hyper-dual coefficient.</returns>
    public static T SecondDerivativeAD(T x, Func<HyperDualNumber<T>, HyperDualNumber<T>> func)
    {
        var input = new HyperDualNumber<T>(x, T.One, T.One, T.Zero);
        return func(input).E12;
    }

    /// <summary>
    /// Computes one partial derivative with forward-mode automatic differentiation.
    /// </summary>
    /// <param name="point">The point at which the partial derivative is evaluated.</param>
    /// <param name="variableIndex">The index of the variable being differentiated.</param>
    /// <returns>The partial derivative.</returns>
    /// <exception cref="InvalidOperationException">Thrown when this instance was not constructed with a multivariate dual function.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="point"/> is empty.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="variableIndex"/> is outside <paramref name="point"/>.</exception>
    public T CalculatePartialAD(Span<T> point, int variableIndex)
    {
        if (_multiADFunc == null) throw new InvalidOperationException("This instance does not support multivariable automatic differentiation.");
        if (point.IsEmpty) throw new ArgumentNullException(nameof(point));
        if (variableIndex < 0 || variableIndex >= point.Length) throw new ArgumentException("Variable index is out of range.", nameof(variableIndex));

        DualNumber<T>[] inputs = new DualNumber<T>[point.Length];
        for (int i = 0; i < point.Length; i++)
        {
            inputs[i] = new DualNumber<T>(point[i], i == variableIndex ? T.One : T.Zero);
        }
        return _multiADFunc(inputs).Deriv;
    }

    /// <summary>
    /// Computes the numerical gradient of the bound multivariate function.
    /// </summary>
    /// <param name="point">The point at which the gradient is evaluated.</param>
    /// <param name="h">The step size. Null selects a step from the largest absolute coordinate.</param>
    /// <param name="method">The finite-difference scheme.</param>
    /// <returns>A new array containing one partial derivative per coordinate.</returns>
    /// <exception cref="InvalidOperationException">Thrown when this instance was not constructed for a numeric multivariate function.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="point"/> is empty, or when the step or <paramref name="method"/> is not supported.</exception>
    public T[] Gradient(Span<T> point, T? h = null, Method method = Method.Central)
    {
        if (point.IsEmpty) throw new ArgumentException("Input point cannot be empty.", nameof(point));
        T[] gradient = new T[point.Length];
        Gradient(point, gradient, h, method);
        return gradient;
    }

    /// <summary>
    /// Writes the numerical gradient of the bound multivariate function into <paramref name="destination"/>.
    /// </summary>
    /// <param name="point">The point at which the gradient is evaluated.</param>
    /// <param name="destination">The buffer that receives one partial derivative per coordinate. Its length must be at least the length of <paramref name="point"/>.</param>
    /// <param name="h">The step size. Null selects a step from the largest absolute coordinate.</param>
    /// <param name="method">The finite-difference scheme.</param>
    /// <exception cref="InvalidOperationException">Thrown when this instance was not constructed for a numeric multivariate function.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="point"/> is empty, <paramref name="destination"/> is shorter than <paramref name="point"/>, or the step or <paramref name="method"/> is not supported.</exception>
    public void Gradient(Span<T> point, Span<T> destination, T? h = null, Method method = Method.Central)
    {
        if (!_isMultiVariable || _multiFunc == null || _singleADFunc != null || _multiADFunc != null)
            throw new InvalidOperationException("This instance does not support numeric gradient calculation.");
        if (point.IsEmpty) throw new ArgumentException("Input point cannot be empty.", nameof(point));
        if (destination.Length < point.Length)
            throw new ArgumentException("Destination buffer length is insufficient.", nameof(destination));

        if (method == Method.Central)
        {
            GradientCentral(point, destination, h);
            return;
        }

        for (int i = 0; i < point.Length; i++)
            destination[i] = CalculatePartial(point, i, 1, h, method);
    }

    private void GradientCentral(Span<T> point, Span<T> destination, T? h)
    {
        int n = point.Length;
        EnsurePartialBuffers(n);
        MultiVariableFunction<T> eval = _multiFunc!;

        T step;
        if (h is not null)
        {
            step = h.GetValueOrDefault();
            if (step <= _minH)
                throw new ArgumentException($"Step size must be greater than {_minH}.", nameof(h));
        }
        else
        {
            T scale = T.One;
            for (int i = 0; i < n; i++)
            {
                T ax = T.Abs(point[i]);
                if (ax > scale) scale = ax;
            }
            T floor = NumericalStep.OptimalMagnitude(scale, 1);
            step = floor;
            if (step <= _minH)
                step = T.Max(_defaultH, floor);
        }

        T invTwoStep = T.One / (T.CreateChecked(2) * step);
        T[] ptPlus = _ptPlus!;
        T[] ptMinus = _ptMinus!;

        for (int i = 0; i < n; i++)
        {
            point.CopyTo(ptPlus);
            point.CopyTo(ptMinus);
            ptPlus[i] += step;
            ptMinus[i] -= step;
            destination[i] = (eval(ptPlus) - eval(ptMinus)) * invTwoStep;
        }
    }

    /// <summary>
    /// Computes the gradient with forward-mode automatic differentiation.
    /// </summary>
    /// <param name="point">The point at which the gradient is evaluated.</param>
    /// <returns>A new array containing one partial derivative per coordinate.</returns>
    /// <exception cref="InvalidOperationException">Thrown when this instance was not constructed with a multivariate dual function.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="point"/> is empty.</exception>
    public T[] GradientAD(Span<T> point)
    {
        if (_multiADFunc == null) throw new InvalidOperationException("This instance does not support multivariable automatic differentiation.");
        T[] gradient = new T[point.Length];
        for (int i = 0; i < point.Length; i++)
        {
            gradient[i] = CalculatePartialAD(point, i);
        }
        return gradient;
    }

    /// <summary>
    /// Does nothing. This instance does not cache numerical derivative results.
    /// </summary>
    public void ClearCache() { }
}