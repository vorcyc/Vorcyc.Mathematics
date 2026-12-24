using System.Numerics;

namespace Vorcyc.Mathematics.Symbolic;

public static partial class SymbolicAlgebra
{
    /// <summary>
    /// Inverse of the Laplace table. <c>1/s</c> returns the constant 1, which is the same transform as <c>heaviside</c>.
    /// </summary>
    /// <param name="expr">Transform-domain expression text.</param>
    /// <param name="image">Transform variable name.</param>
    /// <param name="time">Time variable name of the inverse.</param>
    /// <returns>Inverse Laplace transform as expression text.</returns>
    public static string InverseLaplace(string expr, string image, string time)
        => Print(Rewrite(InvertLaplace(Rewrite(Parse(expr)), image, time)), 0);

    /// <summary>Inverse of the two Fourier rows, angular convention.</summary>
    /// <param name="expr">Frequency-domain expression text.</param>
    /// <param name="omega">Angular-frequency variable name.</param>
    /// <param name="time">Time variable name of the inverse.</param>
    /// <returns>Inverse Fourier transform as expression text.</returns>
    public static string InverseFourier(string expr, string omega, string time)
        => Print(Rewrite(InvertFourier(Rewrite(Parse(expr)), omega, time)), 0);

    /// <summary>Unilateral Z transform of a constant, <c>a^n</c>, <c>n</c>, or <c>n*a^n</c>.</summary>
    /// <param name="expr">Sequence expression text.</param>
    /// <param name="index">Sequence index name.</param>
    /// <param name="z">Transform variable name.</param>
    /// <returns>Z transform as expression text.</returns>
    public static string ZTransform(string expr, string index, string z)
        => Print(Rewrite(ForwardZ(Rewrite(Parse(expr)), index, z)), 0);

    /// <summary>Inverse of <see cref="ZTransform"/>.</summary>
    /// <param name="expr">Transform-domain expression text.</param>
    /// <param name="z">Transform variable name.</param>
    /// <param name="index">Sequence index name of the inverse.</param>
    /// <returns>Inverse Z transform as expression text.</returns>
    public static string InverseZ(string expr, string z, string index)
        => Print(Rewrite(InvertZ(Rewrite(Parse(expr)), z, index)), 0);

    /// <summary>
    /// Finite sum of a polynomial of degree at most 4, or of a geometric term <c>c*a^n</c>.
    /// An infinite upper limit is accepted only for a numeric ratio whose absolute value is below 1.
    /// </summary>
    /// <param name="expr">Summand expression text.</param>
    /// <param name="variable">Summation index.</param>
    /// <param name="lower">Lower limit expression text.</param>
    /// <param name="upper">Upper limit expression text. Infinity is accepted for a convergent geometric sum.</param>
    /// <returns>Closed-form sum as expression text.</returns>
    public static string SymSum(string expr, string variable, string lower, string upper)
    {
        var body = Rewrite(Parse(expr));
        var start = Parse(lower);
        var end = Parse(upper);
        if (IsInfinity(end))
            return Print(Rewrite(InfiniteGeometric(body, variable, start)), 0);
        if (TryPolynomialSum(body, variable, start, end, out var polynomial))
            return Print(Rewrite(polynomial), 0);
        if (TryGeometric(body, variable, out var coef, out var ratio))
            return Print(Rewrite(FiniteGeometric(coef, ratio, start, end)), 0);
        throw new InvalidOperationException("symsum has no closed form for " + Print(body, 0) + ".");
    }

    /// <summary>Distributes products and expands integer powers up to 8 of a sum.</summary>
    /// <param name="expr">Expression text to expand.</param>
    /// <returns>Expanded expression text.</returns>
    public static string Expand(string expr)
        => Print(Rewrite(ExpandNode(Parse(expr))), 0);

    /// <summary>
    /// One root nearest <paramref name="start"/>. Polynomials use the same solver as <c>solve</c>.
    /// Other scalar expressions use Newton's method and must converge.
    /// </summary>
    /// <param name="equation">Equation text. An expression without an equals sign is treated as equal to zero.</param>
    /// <param name="variable">Name of the unknown.</param>
    /// <param name="start">Starting value used to choose the nearest root, and as the Newton start for a non-polynomial equation.</param>
    /// <returns>Numerical root nearest <paramref name="start"/>.</returns>
    public static Complex VpaSolve(string equation, string variable, double start)
    {
        var cut = equation.IndexOf('=');
        var diff = cut < 0
            ? Parse(equation)
            : Bin(K.Add, Parse(equation[..cut]), Neg(Parse(equation[(cut + 1)..])));
        diff = Rewrite(diff);
        if (TryMonic(diff, variable, out var monic))
        {
            var roots = MonicRoots(monic);
            var best = roots[0];
            var guess = new Complex(start, 0);
            foreach (var root in roots)
            {
                if ((root - guess).Magnitude < (best - guess).Magnitude)
                    best = root;
            }

            return best;
        }

        var x = start;
        var value = ValueOf(diff, variable, x);
        for (var iter = 0; iter < 40; iter++)
        {
            if (Math.Abs(value) < 1e-12)
                return new Complex(x, 0);
            var step = 1e-6 * (1 + Math.Abs(x));
            var slope = (ValueOf(diff, variable, x + step) - value) / step;
            if (Math.Abs(slope) < 1e-14)
                break;
            x -= value / slope;
            if (!double.IsFinite(x))
                break;
            value = ValueOf(diff, variable, x);
        }

        throw new InvalidOperationException("vpasolve did not converge from the starting value.");
    }

    private static E InvertLaplace(E e, string image, string time)
    {
        if (e.Kind == K.Add)
            return Bin(K.Add, InvertLaplace(e.Left!, image, time), InvertLaplace(e.Right!, image, time));
        if (e.Kind == K.Neg)
            return Neg(InvertLaplace(e.Left!, image, time));
        if (e.Kind == K.Mul && !Mentions(e.Left!, image))
            return Bin(K.Mul, e.Left!, InvertLaplace(e.Right!, image, time));
        if (TryLaplaceAtom(e, image, time, out var atom))
            return atom;
        throw new InvalidOperationException("ilaplace has no closed form for " + Print(e, 0) + ".");
    }

    private static bool TryLaplaceAtom(E e, string image, string time, out E atom)
    {
        atom = e;
        if (e.Kind != K.Div || !TrySignal(e.Left!, image, out var along, out var coef))
            return false;
        if (TryPower(e.Right!, image, out var power, out var den) && Math.Abs(den - 1) < 1e-9 && !along && power >= 1)
        {
            if (power == 1)
            {
                atom = Scaled(coef, Num(1));
                return true;
            }

            double fact = 1;
            for (var k = 2; k <= power - 1; k++)
                fact *= k;
            var body = power == 2 ? Name(time) : Bin(K.Pow, Name(time), Num(power - 1));
            atom = Scaled(coef / fact, body);
            return true;
        }

        if (!along && TryAffine(e.Right!, image, out var shift))
        {
            atom = Scaled(coef, Call("exp", Scaled(-shift, Name(time))));
            return true;
        }

        if (!TryQuadratic(e.Right!, image, out var constant))
            return false;
        if (Math.Abs(constant) < 1e-14)
            return false;
        var width = Math.Sqrt(Math.Abs(constant));
        var angle = Math.Abs(width - 1) < 1e-9 ? Name(time) : Bin(K.Mul, Literal(width), Name(time));
        if (constant > 0)
            atom = along ? Scaled(coef, Call("cos", angle)) : Scaled(coef / width, Call("sin", angle));
        else
            atom = along ? Scaled(coef, Call("cosh", angle)) : Scaled(coef / width, Call("sinh", angle));
        return true;
    }

    private static E InvertFourier(E e, string omega, string time)
    {
        if (e.Kind == K.Add)
            return Bin(K.Add, InvertFourier(e.Left!, omega, time), InvertFourier(e.Right!, omega, time));
        if (e.Kind == K.Neg)
            return Neg(InvertFourier(e.Left!, omega, time));
        if (TryGaussianImage(e, omega, out var rate))
            return Call("exp", Scaled(-rate, Bin(K.Pow, Name(time), Num(2))));
        if (e.Kind == K.Mul && !Mentions(e.Left!, omega))
            return Bin(K.Mul, e.Left!, InvertFourier(e.Right!, omega, time));
        if (e.Kind == K.Div && TryNumber(e.Left!, out var height) && TryOffsetSquare(e.Right!, omega, out var offset) && height > 0)
        {
            var decay = height / 2;
            if (Math.Abs(decay * decay - offset) <= 1e-8 * (1 + offset))
                return Call("exp", Neg(Bin(K.Mul, Literal(decay), Call("abs", Name(time)))));
        }
        throw new InvalidOperationException("ifourier has no closed form for " + Print(e, 0) + ".");
    }

    private static bool TryGaussianImage(E e, string omega, out double rate)
    {
        rate = 0;
        if (e.Kind != K.Mul)
            return false;
        return GaussianPair(e.Left!, e.Right!, omega, out rate) || GaussianPair(e.Right!, e.Left!, omega, out rate);
    }

    private static bool GaussianPair(E amplitude, E decay, string omega, out double rate)
    {
        rate = 0;
        if (amplitude.Kind != K.Call || amplitude.Text != "sqrt")
            return false;
        double fromRoot;
        var arg = amplitude.Args[0];
        if (arg.Kind == K.Name && arg.Text == "pi")
            fromRoot = 1;
        else if (arg.Kind == K.Div && arg.Left is { Kind: K.Name, Text: "pi" } && TryNumber(arg.Right!, out var divisor) && divisor > 0)
            fromRoot = divisor;
        else
            return false;
        if (decay.Kind != K.Call || decay.Text != "exp")
            return false;
        var exponent = decay.Args[0];
        if (exponent.Kind == K.Neg)
            exponent = exponent.Left!;
        else if (exponent.Kind == K.Mul && IsNegOne(exponent.Left))
            exponent = exponent.Right!;
        else
            return false;
        if (exponent.Kind != K.Div || !TryNamedSquare(exponent.Left!, omega, out var one) || Math.Abs(one - 1) > 1e-8)
            return false;
        if (!TryNumber(exponent.Right!, out var scale) || scale <= 0)
            return false;
        rate = scale / 4;
        return Math.Abs(rate - fromRoot) <= 1e-8 * (1 + fromRoot);
    }

    private static E ForwardZ(E e, string index, string z)
    {
        if (e.Kind == K.Add)
            return Bin(K.Add, ForwardZ(e.Left!, index, z), ForwardZ(e.Right!, index, z));
        if (e.Kind == K.Neg)
            return Neg(ForwardZ(e.Left!, index, z));
        if (e.Kind == K.Mul && !Mentions(e.Left!, index))
            return Bin(K.Mul, e.Left!, ForwardZ(e.Right!, index, z));
        if (!Mentions(e, index))
            return Bin(K.Mul, e, Pole(z, Num(1), 1));
        if (e.Kind == K.Name && e.Text == index)
            return Pole(z, Num(1), 2);
        if (e.Kind == K.Mul && e.Left is { Kind: K.Name } && e.Left.Text == index
            && TryGeometric(e.Right!, index, out var rampCoef, out var rampRatio)
            && rampCoef.Kind == K.Num && rampCoef.N == rampCoef.D)
        {
            if (rampRatio.Kind != K.Num)
                throw new InvalidOperationException("ztrans only accepts a numeric base.");
            return Bin(K.Mul, rampRatio, Pole(z, rampRatio, 2));
        }

        if (TryGeometric(e, index, out var coef, out var ratio) && !Mentions(coef, index))
        {
            if (ratio.Kind != K.Num)
                throw new InvalidOperationException("ztrans only accepts a numeric base.");
            return Bin(K.Mul, coef, Pole(z, ratio, 1));
        }

        throw new InvalidOperationException("ztrans has no closed form for " + Print(e, 0) + ".");
    }

    private static E Pole(string z, E point, int power)
    {
        var den = Bin(K.Add, Name(z), Neg(point));
        if (power == 2)
            den = Bin(K.Pow, den, Num(2));
        return Bin(K.Div, Name(z), den);
    }

    private static E InvertZ(E e, string z, string index)
    {
        if (e.Kind == K.Add)
            return Bin(K.Add, InvertZ(e.Left!, z, index), InvertZ(e.Right!, z, index));
        if (e.Kind == K.Neg)
            return Neg(InvertZ(e.Left!, z, index));
        if (e.Kind == K.Mul && TryNumber(e.Left!, out var scale) && e.Right!.Kind == K.Div)
            return InvertQuotient(e.Right, z, index, scale);
        if (e.Kind == K.Mul && !Mentions(e.Left!, z))
            return Bin(K.Mul, e.Left!, InvertZ(e.Right!, z, index));
        if (e.Kind == K.Div)
            return InvertQuotient(e, z, index, 1);

        throw new InvalidOperationException("iztrans has no closed form for " + Print(e, 0) + ".");
    }

    private static E InvertQuotient(E quotient, string z, string index, double scale)
    {
        if (quotient.Kind == K.Div && TrySignal(quotient.Left!, z, out var along, out var coef) && along
            && TryShiftPower(quotient.Right!, z, out var point, out var power))
        {
            coef *= scale;
            if (power == 1)
                return Scaled(coef, Sequence(point, index, ramp: false));
            if (power == 2 && Math.Abs(point) > 1e-12)
                return Scaled(coef / point, Sequence(point, index, ramp: true));
        }

        throw new InvalidOperationException("iztrans has no closed form for " + Print(quotient, 0) + ".");
    }

    private static E Sequence(double point, string index, bool ramp)
    {
        var unit = Math.Abs(point - 1) < 1e-9;
        if (!ramp)
            return unit ? Num(1) : Bin(K.Pow, Literal(point), Name(index));
        return unit ? Name(index) : Bin(K.Mul, Name(index), Bin(K.Pow, Literal(point), Name(index)));
    }

    private static bool TryPolynomialSum(E body, string variable, E lower, E upper, out E sum)
    {
        sum = Num(0);
        var coef = new List<double>();
        try
        {
            Accumulate(body, variable, 1, coef);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        while (coef.Count > 1 && Math.Abs(coef[^1]) < 1e-12)
            coef.RemoveAt(coef.Count - 1);
        if (coef.Count == 0)
            return true;
        if (coef.Count > 5)
            throw new InvalidOperationException("symsum only sums powers through 4.");
        var previous = Bin(K.Add, lower, Neg(Num(1)));
        E? total = null;
        for (var power = 0; power < coef.Count; power++)
        {
            if (Math.Abs(coef[power]) < 1e-12)
                continue;
            var piece = Bin(K.Add, PowerSum(power, upper), Neg(PowerSum(power, previous)));
            piece = Scaled(coef[power], piece);
            total = total is null ? piece : Bin(K.Add, total, piece);
        }

        sum = total ?? Num(0);
        return true;
    }

    private static E PowerSum(int power, E n)
    {
        var next = Bin(K.Add, n, Num(1));
        var twice = Bin(K.Add, Bin(K.Mul, Num(2), n), Num(1));
        return power switch
        {
            0 => n,
            1 => Bin(K.Div, Bin(K.Mul, n, next), Num(2)),
            2 => Bin(K.Div, Bin(K.Mul, Bin(K.Mul, n, next), twice), Num(6)),
            3 => Bin(K.Pow, Bin(K.Div, Bin(K.Mul, n, next), Num(2)), Num(2)),
            4 => Bin(K.Div, Bin(K.Mul, Bin(K.Mul, Bin(K.Mul, n, next), twice), Bin(K.Add, Bin(K.Add, Bin(K.Mul, Num(3), Bin(K.Pow, n, Num(2))), Bin(K.Mul, Num(3), n)), Neg(Num(1)))), Num(30)),
            _ => throw new InvalidOperationException("symsum only sums powers through 4."),
        };
    }

    private static E InfiniteGeometric(E body, string variable, E lower)
    {
        if (!TryGeometric(body, variable, out var coef, out var ratio) || ratio.Kind != K.Num)
            throw new InvalidOperationException("symsum to inf only sums a numeric geometric ratio inside the unit disk.");
        var magnitude = Math.Abs((double)ratio.N / ratio.D);
        if (!(magnitude < 1))
            throw new InvalidOperationException("symsum to inf requires a ratio whose absolute value is below 1.");
        return Bin(K.Mul, coef, Bin(K.Div, Bin(K.Pow, ratio, lower), Bin(K.Add, Num(1), Neg(ratio))));
    }

    private static bool TryGeometric(E e, string variable, out E coef, out E ratio)
    {
        coef = Num(1);
        ratio = Num(1);
        if (e.Kind == K.Pow && e.Right is { Kind: K.Name } && e.Right.Text == variable && !Mentions(e.Left!, variable))
        {
            ratio = e.Left!;
            return true;
        }

        if (e.Kind == K.Mul && !Mentions(e.Left!, variable) && TryGeometric(e.Right!, variable, out coef, out ratio))
        {
            coef = Bin(K.Mul, e.Left!, coef);
            return true;
        }

        return false;
    }

    private static E FiniteGeometric(E coef, E ratio, E lower, E upper)
    {
        var count = Bin(K.Add, Bin(K.Add, upper, Neg(lower)), Num(1));
        if (ratio.Kind == K.Num && ratio.N == ratio.D)
            return Bin(K.Mul, coef, count);
        var numer = Bin(K.Add, Num(1), Neg(Bin(K.Pow, ratio, count)));
        var denom = Bin(K.Add, Num(1), Neg(ratio));
        return Bin(K.Mul, Bin(K.Mul, coef, Bin(K.Pow, ratio, lower)), Bin(K.Div, numer, denom));
    }

    private static bool IsInfinity(E e)
        => e.Kind == K.Name && e.Text.Equals("inf", StringComparison.OrdinalIgnoreCase);

    private static E ExpandNode(E e) => e.Kind switch
    {
        K.Add => Bin(K.Add, ExpandNode(e.Left!), ExpandNode(e.Right!)),
        K.Neg => Neg(ExpandNode(e.Left!)),
        K.Mul => Distribute(ExpandNode(e.Left!), ExpandNode(e.Right!)),
        K.Div => Bin(K.Div, ExpandNode(e.Left!), e.Right!),
        K.Pow when e.Right is { Kind: K.Num, D: 1 } && e.Right.N is >= 0 and <= 8 => ExpandPower(e.Left!, (int)e.Right.N),
        _ => e,
    };

    private static E ExpandPower(E left, int power)
    {
        if (power == 0)
            return Num(1);
        var body = ExpandNode(left);
        if (power == 1 || (body.Kind != K.Add && body.Kind != K.Neg))
            return power == 1 ? body : Bin(K.Pow, body, Num(power));
        var first = body.Kind == K.Neg ? Neg(body.Left!) : body.Left!;
        var rest = body.Kind == K.Neg ? Num(0) : body.Right!;
        E? sum = null;
        for (var k = 0; k <= power; k++)
        {
            var term = Scaled(Binomial(power, k), Bin(K.Mul, SmallPower(first, k), SmallPower(rest, power - k)));
            sum = sum is null ? term : Bin(K.Add, sum, term);
        }

        return sum ?? Num(0);
    }

    private static E SmallPower(E body, int power)
    {
        if (power == 0)
            return Num(1);
        if (power == 1)
            return body;
        if (body.Kind is K.Add or K.Neg)
            return ExpandPower(body, power);
        return Bin(K.Pow, body, Num(power));
    }

    private static E Distribute(E left, E right)
    {
        if (left.Kind == K.Add)
            return Bin(K.Add, Distribute(left.Left!, right), Distribute(left.Right!, right));
        if (right.Kind == K.Add)
            return Bin(K.Add, Distribute(left, right.Left!), Distribute(left, right.Right!));
        if (left.Kind == K.Neg)
            return Neg(Distribute(left.Left!, right));
        if (right.Kind == K.Neg)
            return Neg(Distribute(left, right.Left!));
        return Bin(K.Mul, left, right);
    }

    private static long Binomial(int n, int k)
    {
        long value = 1;
        for (var i = 1; i <= k; i++)
            value = value * (n - k + i) / i;
        return value;
    }

    private static bool TryMonic(E diff, string variable, out double[] monic)
    {
        monic = [];
        var coef = new List<double>();
        try
        {
            Accumulate(diff, variable, 1, coef);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        while (coef.Count > 1 && Math.Abs(coef[^1]) < 1e-10)
            coef.RemoveAt(coef.Count - 1);
        if (coef.Count <= 1 || Math.Abs(coef[^1]) < 1e-14)
            return false;
        monic = new double[coef.Count];
        for (var i = 0; i < coef.Count; i++)
            monic[i] = coef[i] / coef[^1];
        return true;
    }

    private static Complex[] MonicRoots(double[] monic)
    {
        if (monic.Length == 2)
            return [new Complex(-monic[0], 0)];
        if (monic.Length == 3)
            return QuadraticRoots(monic[1], monic[0]);
        return DurandKerner(monic);
    }

    private static double ValueOf(E e, string variable, double x) => e.Kind switch
    {
        K.Num => (double)e.N / e.D,
        K.Name when e.Text == variable => x,
        K.Name when e.Text == "pi" => Math.PI,
        K.Add => ValueOf(e.Left!, variable, x) + ValueOf(e.Right!, variable, x),
        K.Neg => -ValueOf(e.Left!, variable, x),
        K.Mul => ValueOf(e.Left!, variable, x) * ValueOf(e.Right!, variable, x),
        K.Div => ValueOf(e.Left!, variable, x) / ValueOf(e.Right!, variable, x),
        K.Pow => Math.Pow(ValueOf(e.Left!, variable, x), ValueOf(e.Right!, variable, x)),
        K.Call => CallValue(e, variable, x),
        _ => throw new InvalidOperationException("vpasolve cannot evaluate this expression."),
    };

    private static double CallValue(E e, string variable, double x)
    {
        if (e.Args.Length != 1)
            throw new InvalidOperationException("vpasolve cannot evaluate " + e.Text + ".");
        var arg = ValueOf(e.Args[0], variable, x);
        return e.Text switch
        {
            "sin" => Math.Sin(arg),
            "cos" => Math.Cos(arg),
            "tan" => Math.Tan(arg),
            "exp" => Math.Exp(arg),
            "log" => Math.Log(arg),
            "sqrt" => Math.Sqrt(arg),
            "abs" => Math.Abs(arg),
            "asin" => Math.Asin(arg),
            "acos" => Math.Acos(arg),
            "atan" => Math.Atan(arg),
            "sinh" => Math.Sinh(arg),
            "cosh" => Math.Cosh(arg),
            "tanh" => Math.Tanh(arg),
            _ => throw new InvalidOperationException("vpasolve cannot evaluate " + e.Text + "."),
        };
    }

    private static bool TrySignal(E e, string image, out bool along, out double coef)
    {
        along = false;
        coef = 0;
        if (e.Kind == K.Neg && TrySignal(e.Left!, image, out along, out coef))
        {
            coef = -coef;
            return true;
        }

        if (TryNumber(e, out coef))
            return true;
        if (TryPower(e, image, out var power, out coef) && power == 1)
        {
            along = true;
            return true;
        }

        return false;
    }

    private static bool TryPower(E e, string image, out int power, out double coef)
    {
        power = 0;
        coef = 1;
        if (e.Kind == K.Name && e.Text == image)
        {
            power = 1;
            return true;
        }

        if (e.Kind == K.Pow && e.Left is { Kind: K.Name } && e.Left.Text == image && e.Right is { Kind: K.Num, D: 1 } && e.Right.N >= 0)
        {
            power = (int)e.Right.N;
            return true;
        }

        if (e.Kind == K.Mul && TryNumber(e.Left!, out var scale) && TryPower(e.Right!, image, out power, out var inner))
        {
            coef = scale * inner;
            return true;
        }

        return false;
    }

    private static bool TryAffine(E e, string image, out double shift)
    {
        shift = 0;
        if (e.Kind == K.Name && e.Text == image)
            return true;
        if (e.Kind == K.Add && e.Left is { Kind: K.Name } && e.Left.Text == image && TryNumber(e.Right!, out shift))
            return true;
        if (e.Kind == K.Add && e.Right is { Kind: K.Name } && e.Right.Text == image && TryNumber(e.Left!, out shift))
            return true;
        return false;
    }

    private static bool TryQuadratic(E e, string image, out double constant)
    {
        constant = 0;
        if (e.Kind != K.Add)
            return false;
        if (IsSquare(e.Left, image) && TryNumber(e.Right!, out constant))
            return true;
        if (IsSquare(e.Right, image) && TryNumber(e.Left!, out constant))
            return true;
        return false;
    }

    private static bool TryShiftPower(E e, string image, out double point, out int power)
    {
        point = 0;
        power = 1;
        var core = e;
        if (e.Kind == K.Pow && e.Right is { Kind: K.Num, D: 1 } && e.Right.N > 0)
        {
            power = (int)e.Right.N;
            core = e.Left!;
        }

        if (!TryAffine(core, image, out var shift))
            return false;
        point = -shift;
        return true;
    }

    private static bool TryOffsetSquare(E e, string name, out double offset)
    {
        offset = 0;
        if (e.Kind != K.Add)
            return false;
        if (IsSquare(e.Left, name) && TryNumber(e.Right!, out offset))
            return true;
        if (IsSquare(e.Right, name) && TryNumber(e.Left!, out offset))
            return true;
        return false;
    }

    private static bool TryNamedSquare(E e, string name, out double coef)
    {
        coef = 1;
        if (e.Kind == K.Mul && TryNumber(e.Left!, out coef))
            e = e.Right!;
        if (!IsSquare(e, name))
            return false;
        return true;
    }

    private static bool IsSquare(E? e, string name)
        => e is { Kind: K.Pow, Right.Kind: K.Num, Right.N: 2, Right.D: 1 } && e.Left is { Kind: K.Name } && e.Left.Text == name;

    private static bool TryNumber(E e, out double value)
    {
        if (e.Kind == K.Num)
        {
            value = (double)e.N / e.D;
            return true;
        }

        if (e.Kind == K.Neg && TryNumber(e.Left!, out value))
        {
            value = -value;
            return true;
        }

        value = 0;
        return false;
    }

    private static E Literal(double value)
    {
        var snapped = Math.Round(value);
        if (Math.Abs(value - snapped) < 1e-9 && Math.Abs(snapped) < 1e12)
            return Num((long)snapped);
        return Num(value);
    }

    private static E Scaled(double factor, E body)
    {
        if (!double.IsFinite(factor))
            throw new InvalidOperationException("A transform coefficient is not finite.");
        if (Math.Abs(factor) < 1e-12)
            return Num(0);
        if (Math.Abs(factor - 1) < 1e-9)
            return body;
        if (Math.Abs(factor + 1) < 1e-9)
            return Neg(body);
        return Bin(K.Mul, Literal(factor), body);
    }

    private static E ZeroForm(string equation)
    {
        var cut = equation.IndexOf('=');
        if (cut < 0)
            return Rewrite(Parse(equation));
        return Rewrite(Bin(K.Add, Parse(equation[..cut]), Neg(Parse(equation[(cut + 1)..]))));
    }

    private static bool TryPolynomialRoots(E diff, string variable, out string[] roots)
    {
        roots = [];
        var coef = new List<double>();
        try
        {
            Accumulate(diff, variable, 1, coef);
        }
        catch (InvalidOperationException ex) when (ex.Message.StartsWith("solve only accepts", StringComparison.Ordinal))
        {
            return false;
        }

        while (coef.Count > 1 && Math.Abs(coef[^1]) < 1e-10)
            coef.RemoveAt(coef.Count - 1);
        if (coef.Count <= 1)
            return false;
        var lead = coef[^1];
        if (Math.Abs(lead) < 1e-14)
            return false;
        var monic = new double[coef.Count];
        for (var i = 0; i < coef.Count; i++)
            monic[i] = coef[i] / lead;
        if (monic.Length == 2)
        {
            roots = [FormatRoot(new System.Numerics.Complex(-monic[0], 0))];
            return true;
        }

        if (monic.Length == 3)
        {
            var pair = QuadraticRoots(monic[1], monic[0]);
            roots = [FormatRoot(pair[0]), FormatRoot(pair[1])];
            return true;
        }

        var solved = DurandKerner(monic);
        roots = new string[solved.Length];
        for (var i = 0; i < solved.Length; i++)
            roots[i] = FormatRoot(solved[i]);
        return true;
    }

    private static bool TryTranscendental(E diff, string variable, out string root)
    {
        if (TryLambert(diff, variable, out root))
            return true;
        root = "";
        if (!TryCallEquals(diff, out var call, out var rhs) || call.Args.Length != 1)
            return false;
        if (!TryAffineExpr(call.Args[0], variable, out var slope, out var intercept) || Math.Abs(slope) < 1e-14)
            return false;
        var target = InverseValue(call.Text, rhs);
        if (target is null)
            return false;
        var solved = Rewrite(Bin(K.Div, Bin(K.Add, target, Neg(Literal(intercept))), Literal(slope)));
        root = Print(solved, 0);
        return true;
    }

    private static E? InverseValue(string function, double rhs)
    {
        switch (function)
        {
            case "exp":
                return rhs > 0 ? Call("log", Literal(rhs)) : null;
            case "log":
                return Call("exp", Literal(rhs));
            case "sin" when Math.Abs(rhs) <= 1:
                if (Math.Abs(rhs) < 1e-14)
                    return Num(0);
                if (Math.Abs(rhs - 1) < 1e-14)
                    return Bin(K.Div, Name("pi"), Num(2));
                if (Math.Abs(rhs + 1) < 1e-14)
                    return Neg(Bin(K.Div, Name("pi"), Num(2)));
                return Call("asin", Literal(rhs));
            case "cos" when Math.Abs(rhs) <= 1:
                if (Math.Abs(rhs) < 1e-14)
                    return Bin(K.Div, Name("pi"), Num(2));
                if (Math.Abs(rhs - 1) < 1e-14)
                    return Num(0);
                if (Math.Abs(rhs + 1) < 1e-14)
                    return Name("pi");
                return Call("acos", Literal(rhs));
            default:
                return null;
        }
    }

    private static bool TryCallEquals(E e, out E call, out double rhs)
    {
        call = e;
        rhs = 0;
        if (e.Kind == K.Call)
            return true;
        if (e.Kind == K.Neg && e.Left is { Kind: K.Call })
        {
            call = e.Left;
            return true;
        }

        if (e.Kind == K.Add && e.Left is { Kind: K.Call } && TryNumber(e.Right!, out var right))
        {
            call = e.Left;
            rhs = -right;
            return true;
        }

        if (e.Kind == K.Add && e.Right is { Kind: K.Call } && TryNumber(e.Left!, out var left))
        {
            call = e.Right;
            rhs = -left;
            return true;
        }

        if (e.Kind == K.Add && e.Left is { Kind: K.Neg, Left: { Kind: K.Call } } && TryNumber(e.Right!, out var offset))
        {
            call = e.Left.Left!;
            rhs = offset;
            return true;
        }

        if (e.Kind == K.Add && e.Right is { Kind: K.Neg, Left: { Kind: K.Call } } && TryNumber(e.Left!, out var offsetLeft))
        {
            call = e.Right.Left!;
            rhs = offsetLeft;
            return true;
        }

        return false;
    }

    private static bool TryLambert(E e, string variable, out string root)
    {
        root = "";
        E product;
        double rhs;
        if (e.Kind == K.Mul)
        {
            product = e;
            rhs = 0;
        }
        else if (e.Kind == K.Add && e.Left is { Kind: K.Mul } && TryNumber(e.Right!, out var right))
        {
            product = e.Left;
            rhs = -right;
        }
        else if (e.Kind == K.Add && e.Right is { Kind: K.Mul } && TryNumber(e.Left!, out var left))
        {
            product = e.Right;
            rhs = -left;
        }
        else
            return false;
        if (!TryExpFactor(product, variable, out var slope, out var intercept, out var expSlope, out var expIntercept))
            return false;
        if (Math.Abs(expSlope) < 1e-14)
            return false;
        if (Math.Abs(slope) < 1e-14)
        {
            if (!(Math.Abs(intercept) > 1e-14) || rhs / intercept <= 0)
                return false;
            var logged = Call("log", Literal(rhs / intercept));
            root = Print(Rewrite(Bin(K.Div, Bin(K.Add, logged, Neg(Literal(expIntercept))), Literal(expSlope))), 0);
            return true;
        }

        var ratio = slope / expSlope;
        var shift = intercept - slope * expIntercept / expSlope;
        var argument = rhs / ratio * Math.Exp(shift / ratio);
        if (argument < -Math.Exp(-1) - 1e-12)
            return false;
        E width = Math.Abs(argument) < 1e-15 ? Num(0) : Call("lambertw", Literal(argument));
        var moved = shift / ratio + expIntercept;
        root = Print(Rewrite(Bin(K.Div, Bin(K.Add, width, Neg(Literal(moved))), Literal(expSlope))), 0);
        return true;
    }

    private static bool TryExpFactor(E product, string variable, out double slope, out double intercept, out double expSlope, out double expIntercept)
    {
        slope = intercept = expSlope = expIntercept = 0;
        E exponential;
        E other;
        if (product.Right is { Kind: K.Call, Text: "exp" })
        {
            exponential = product.Right;
            other = product.Left!;
        }
        else if (product.Left is { Kind: K.Call, Text: "exp" })
        {
            exponential = product.Left;
            other = product.Right!;
        }
        else
            return false;
        if (exponential.Args.Length != 1 || !TryAffineExpr(exponential.Args[0], variable, out expSlope, out expIntercept))
            return false;
        if (TryNumber(other, out intercept))
            return true;
        return TryAffineExpr(other, variable, out slope, out intercept);
    }

    private static bool TryAffineExpr(E e, string variable, out double slope, out double intercept)
    {
        slope = 0;
        intercept = 0;
        e = Rewrite(e);
        if (e.Kind == K.Name && e.Text == variable)
        {
            slope = 1;
            return true;
        }

        if (e.Kind == K.Mul && TryNumber(e.Left!, out slope) && e.Right is { Kind: K.Name } && e.Right.Text == variable)
            return Math.Abs(slope) > 0;
        if (e.Kind == K.Neg && TryAffineExpr(e.Left!, variable, out var innerSlope, out var innerIntercept))
        {
            slope = -innerSlope;
            intercept = -innerIntercept;
            return true;
        }

        if (e.Kind != K.Add)
            return false;
        if (TryAffineExpr(e.Left!, variable, out var leftSlope, out var leftIntercept) && TryNumber(e.Right!, out var right))
        {
            slope = leftSlope;
            intercept = leftIntercept + right;
            return Math.Abs(slope) > 0;
        }

        if (TryAffineExpr(e.Right!, variable, out var rightSlope, out var rightIntercept) && TryNumber(e.Left!, out var left))
        {
            slope = rightSlope;
            intercept = rightIntercept + left;
            return Math.Abs(slope) > 0;
        }

        return false;
    }

    private static void SolveLinear(IReadOnlyList<string> equations, out string[] names, out string[] values)
    {
        if (equations.Count is < 1 or > 6)
            throw new InvalidOperationException("solve accepts one to six linear equations.");
        var zeros = new E[equations.Count];
        var symbols = new SortedSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < equations.Count; i++)
        {
            zeros[i] = ZeroForm(equations[i]);
            Collect(zeros[i], symbols);
        }

        symbols.Remove("pi");
        if (symbols.Count != equations.Count)
            throw new InvalidOperationException("solve needs one equation for each unknown.");
        names = new string[symbols.Count];
        symbols.CopyTo(names);
        var n = names.Length;
        var num = new long[n * n];
        var den = new long[n * n];
        var rhsN = new long[n];
        var rhsD = new long[n];
        for (var row = 0; row < n; row++)
        {
            for (var col = 0; col < n; col++)
            {
                var coef = Rewrite(Differentiate(zeros[row], names[col]));
                if (!TryRational(coef, out var cn, out var cd))
                    throw new InvalidOperationException("solve only solves a linear system with numeric coefficients.");
                num[row * n + col] = cn;
                den[row * n + col] = cd;
            }

            var constant = zeros[row];
            foreach (var name in names)
                constant = ReplaceName(constant, name, Num(0));
            constant = Rewrite(constant);
            if (!TryRational(constant, out var kn, out var kd))
                throw new InvalidOperationException("solve only solves a linear system with numeric coefficients.");
            rhsN[row] = -kn;
            rhsD[row] = kd;
        }

        if (!RatEliminate(num, den, rhsN, rhsD, n))
            throw new InvalidOperationException("solve found no unique linear solution.");
        values = new string[n];
        for (var i = 0; i < n; i++)
            values[i] = Print(Num(rhsN[i], rhsD[i]), 0);
    }

    private static bool TryRational(E e, out long n, out long d)
    {
        if (e.Kind == K.Num)
        {
            n = e.N;
            d = e.D;
            return d != 0;
        }

        if (e.Kind == K.Neg && e.Left is { Kind: K.Num })
        {
            n = -e.Left.N;
            d = e.Left.D;
            return d != 0;
        }

        n = 0;
        d = 1;
        return false;
    }

    private static bool RatEliminate(long[] num, long[] den, long[] rhsN, long[] rhsD, int n)
    {
        for (var col = 0; col < n; col++)
        {
            var pivot = col;
            var best = 0.0;
            for (var row = col; row < n; row++)
            {
                var mag = Math.Abs((double)num[row * n + col] / den[row * n + col]);
                if (mag > best)
                {
                    best = mag;
                    pivot = row;
                }
            }

            if (best < 1e-14)
                return false;
            if (pivot != col)
            {
                for (var k = 0; k < n; k++)
                {
                    (num[col * n + k], num[pivot * n + k]) = (num[pivot * n + k], num[col * n + k]);
                    (den[col * n + k], den[pivot * n + k]) = (den[pivot * n + k], den[col * n + k]);
                }

                (rhsN[col], rhsN[pivot]) = (rhsN[pivot], rhsN[col]);
                (rhsD[col], rhsD[pivot]) = (rhsD[pivot], rhsD[col]);
            }

            for (var row = col + 1; row < n; row++)
            {
                var fn = num[row * n + col];
                var fd = den[row * n + col];
                var pn = num[col * n + col];
                var pd = den[col * n + col];
                for (var k = col; k < n; k++)
                {
                    RatMul(fn, fd, num[col * n + k], den[col * n + k], out var prodN, out var prodD);
                    RatDiv(prodN, prodD, pn, pd, out prodN, out prodD);
                    RatSub(num[row * n + k], den[row * n + k], prodN, prodD, out num[row * n + k], out den[row * n + k]);
                }

                RatMul(fn, fd, rhsN[col], rhsD[col], out var rhsProdN, out var rhsProdD);
                RatDiv(rhsProdN, rhsProdD, pn, pd, out rhsProdN, out rhsProdD);
                RatSub(rhsN[row], rhsD[row], rhsProdN, rhsProdD, out rhsN[row], out rhsD[row]);
            }
        }

        for (var row = n - 1; row >= 0; row--)
        {
            var accN = rhsN[row];
            var accD = rhsD[row];
            for (var col = row + 1; col < n; col++)
            {
                RatMul(num[row * n + col], den[row * n + col], rhsN[col], rhsD[col], out var prodN, out var prodD);
                RatSub(accN, accD, prodN, prodD, out accN, out accD);
            }

            if (num[row * n + row] == 0)
                return false;
            RatDiv(accN, accD, num[row * n + row], den[row * n + row], out rhsN[row], out rhsD[row]);
        }

        return true;
    }

    private static void RatMul(long an, long ad, long bn, long bd, out long n, out long d)
    {
        n = an * bn;
        d = ad * bd;
        Norm(ref n, ref d);
    }

    private static void RatDiv(long an, long ad, long bn, long bd, out long n, out long d)
    {
        n = an * bd;
        d = ad * bn;
        Norm(ref n, ref d);
    }

    private static void RatSub(long an, long ad, long bn, long bd, out long n, out long d)
    {
        n = an * bd - bn * ad;
        d = ad * bd;
        Norm(ref n, ref d);
    }

    private static bool FirstOrderVariable(
        E coefficient, E restoring, E rest, string dependent, string derivative,
        double at, bool haveY, double y0, bool haveDy, out E solution)
    {
        solution = Num(0);
        if (haveDy)
            return false;
        var second = "D2" + dependent;
        if (Mentions(coefficient, dependent) || Mentions(coefficient, derivative) || Mentions(coefficient, second)
            || Mentions(restoring, dependent) || Mentions(restoring, derivative) || Mentions(restoring, second)
            || Mentions(rest, dependent) || Mentions(rest, derivative) || Mentions(rest, second)
            || IsZero(coefficient))
            return false;
        var slope = Rewrite(Bin(K.Div, restoring, coefficient));
        var force = Rewrite(Neg(Bin(K.Div, rest, coefficient)));
        E integralSlope;
        E integralForce;
        try
        {
            integralSlope = Integrate(slope, "t");
            var factor = Call("exp", integralSlope);
            integralForce = Integrate(Rewrite(Bin(K.Mul, factor, force)), "t");
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException("dsolve could not integrate the first-order equation. " + ex.Message);
        }

        var kernel = Call("exp", Neg(integralSlope));
        var particular = Rewrite(Bin(K.Mul, kernel, integralForce));
        if (!haveY)
        {
            solution = Bin(K.Add, Bin(K.Mul, Name("C1"), kernel), particular);
            return true;
        }

        if (!TryAt(kernel, at, out var kernelAt) || Math.Abs(kernelAt) < 1e-14 || !TryAt(particular, at, out var particularAt))
            throw new InvalidOperationException("dsolve could not apply the initial condition.");
        solution = Bin(K.Add, Scaled((y0 - particularAt) / kernelAt, kernel), particular);
        return true;
    }

    private static bool TrySeparable(E node, string dependent, string derivative, double at, bool haveY, double y0, bool haveDy, out E solution)
    {
        solution = Num(0);
        if (haveDy)
            return false;
        var coefficient = Rewrite(Differentiate(node, derivative));
        if (Mentions(coefficient, derivative) || !TryRational(coefficient, out var scaleN, out var scaleD) || scaleN == 0 || scaleD == 0)
            return false;
        var without = Rewrite(Bin(K.Add, node, Neg(Bin(K.Mul, coefficient, Name(derivative)))));
        if (Mentions(without, derivative))
            return false;
        var positive = Rewrite(Neg(without));
        if (TryExpY(positive, dependent, out var expFactor))
            return SeparableExponential(expFactor, coefficient, at, haveY, y0, out solution);
        if (TryYPower(positive, dependent, out var power, out var factor))
        {
            if (power is < -4 or > 6 || power is 0 or 1 || Mentions(factor, dependent))
                return false;
            return SeparablePower(power, factor, coefficient, at, haveY, y0, out solution);
        }

        return TryLogisticSeparable(positive, coefficient, dependent, at, haveY, y0, out solution)
            || TrySquareSeparable(positive, coefficient, dependent, at, haveY, y0, out solution)
            || TryHyperbolicSeparable(positive, coefficient, dependent, at, haveY, y0, out solution)
            || TryAngleSeparable(positive, coefficient, dependent, at, haveY, y0, out solution);
    }

    /// <summary>Dy = f(t)*y*(1-y), with the initial value in (0, 1).</summary>
    private static bool TryLogisticSeparable(E positive, E coefficient, string dependent, double at, bool haveY, double y0, out E solution)
    {
        solution = Num(0);
        if (!TrySplitY(positive, dependent, out var factor, out var gy) || !IsLogistic(gy, dependent))
            return false;
        E integral;
        try
        {
            integral = Integrate(Bin(K.Div, factor, coefficient), "t");
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException("dsolve could not integrate the separable equation. " + ex.Message);
        }

        var growth = Call("exp", integral);
        if (!haveY)
        {
            var scaled = Bin(K.Mul, Name("C1"), growth);
            solution = Bin(K.Div, scaled, Bin(K.Add, Num(1), scaled));
            return true;
        }

        if (y0 <= 0 || y0 >= 1)
            throw new InvalidOperationException("dsolve logistic separable needs an initial value in (0, 1).");
        if (!TryAt(integral, at, out var atValue))
            throw new InvalidOperationException("dsolve could not apply the initial condition.");
        var gain = y0 / (1 - y0) * Math.Exp(-atValue);
        var body = Math.Abs(gain - 1) < 1e-9 ? growth : Bin(K.Mul, Literal(gain), growth);
        solution = Bin(K.Div, body, Bin(K.Add, Num(1), body));
        return true;
    }

    /// <summary>Dy = f(t)*(y^2-1). The initial value must not be 1 or -1.</summary>
    private static bool TrySquareSeparable(E positive, E coefficient, string dependent, double at, bool haveY, double y0, out E solution)
    {
        solution = Num(0);
        if (!TrySplitY(positive, dependent, out var factor, out var gy) || !IsSquareMinusOne(gy, dependent))
            return false;
        E integral;
        try
        {
            integral = Integrate(Bin(K.Div, factor, coefficient), "t");
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException("dsolve could not integrate the separable equation. " + ex.Message);
        }

        var doubled = Bin(K.Mul, Num(2), integral);
        var growth = Call("exp", doubled);
        if (!haveY)
        {
            var scaled = Bin(K.Mul, Name("C1"), growth);
            solution = Bin(K.Div, Bin(K.Add, Num(1), scaled), Bin(K.Add, Num(1), Neg(scaled)));
            return true;
        }

        if (Math.Abs(Math.Abs(y0) - 1) < 1e-9)
            throw new InvalidOperationException("dsolve separable y^2-1 needs an initial value other than 1 or -1.");
        if (!TryAt(integral, at, out var atValue))
            throw new InvalidOperationException("dsolve could not apply the initial condition.");
        var gain = (y0 - 1) / (y0 + 1) * Math.Exp(-2 * atValue);
        if (Math.Abs(gain + 1) < 1e-9)
        {
            solution = Neg(Call("tanh", integral));
            return true;
        }

        E body = Math.Abs(gain - 1) < 1e-9 ? growth : Bin(K.Mul, Literal(gain), growth);
        solution = Bin(K.Div, Bin(K.Add, Num(1), body), Bin(K.Add, Num(1), Neg(body)));
        return true;
    }

    private static bool IsSquareMinusOne(E e, string dependent)
    {
        if (e.Kind == K.Add && ((IsVarSquare(e.Left, dependent) && IsNegOne(e.Right)) || (IsVarSquare(e.Right, dependent) && IsNegOne(e.Left))))
            return true;
        if (e.Kind != K.Neg || e.Left is not { Kind: K.Add } sum)
            return false;
        return (IsOne(sum.Left) && IsNegSquare(sum.Right, dependent)) || (IsOne(sum.Right) && IsNegSquare(sum.Left, dependent));
    }

    private static bool IsLogistic(E e, string dependent)
    {
        if (e.Kind == K.Mul && IsBare(e.Left, dependent) && IsOneMinus(e.Right, dependent))
            return true;
        if (e.Kind == K.Mul && IsBare(e.Right, dependent) && IsOneMinus(e.Left, dependent))
            return true;
        return e.Kind == K.Add && ((IsBare(e.Left, dependent) && IsNegSquare(e.Right, dependent)) || (IsBare(e.Right, dependent) && IsNegSquare(e.Left, dependent)));
    }

    private static bool IsBare(E? e, string dependent)
        => e is { Kind: K.Name } && e.Text == dependent;

    private static bool IsOneMinus(E? e, string dependent)
    {
        if (e is not { Kind: K.Add })
            return false;
        return (IsOne(e.Left) && IsNegBare(e.Right, dependent)) || (IsOne(e.Right) && IsNegBare(e.Left, dependent));
    }

    private static bool IsNegBare(E? e, string dependent)
    {
        if (e is { Kind: K.Neg } && IsBare(e.Left, dependent))
            return true;
        return e is { Kind: K.Mul, Left.Kind: K.Num } && e.Left.N == -e.Left.D && IsBare(e.Right, dependent);
    }

    private static bool IsNegSquare(E? e, string dependent)
    {
        if (e is { Kind: K.Neg } && IsVarSquare(e.Left, dependent))
            return true;
        return e is { Kind: K.Mul, Left.Kind: K.Num } && e.Left.N == -e.Left.D && IsVarSquare(e.Right, dependent);
    }

    /// <summary>Dy = f(t)*(1-y^2). The initial value must lie in (-1, 1), and the solution is tanh.</summary>
    private static bool TryHyperbolicSeparable(E positive, E coefficient, string dependent, double at, bool haveY, double y0, out E solution)
    {
        solution = Num(0);
        if (!TrySplitY(positive, dependent, out var factor, out var gy) || !IsOneMinusSquareForm(gy, dependent))
            return false;
        E integral;
        try
        {
            integral = Integrate(Bin(K.Div, factor, coefficient), "t");
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException("dsolve could not integrate the separable equation. " + ex.Message);
        }

        var shift = integral;
        if (!haveY)
            shift = Bin(K.Add, integral, Name("C1"));
        else
        {
            if (y0 <= -1 || y0 >= 1)
                throw new InvalidOperationException("dsolve tanh separable needs an initial value in (-1, 1).");
            if (!TryAt(integral, at, out var atValue))
                throw new InvalidOperationException("dsolve could not apply the initial condition.");
            var constant = Math.Atanh(y0) - atValue;
            if (Math.Abs(constant) > 1e-12)
                shift = Bin(K.Add, integral, Literal(constant));
        }

        solution = Call("tanh", shift);
        return true;
    }

    private static bool IsOneMinusSquareForm(E e, string dependent)
    {
        if (e.Kind == K.Add && ((IsOne(e.Left) && IsNegSquare(e.Right, dependent)) || (IsOne(e.Right) && IsNegSquare(e.Left, dependent))))
            return true;
        return e.Kind == K.Neg && e.Left is not null && IsSquareMinusOne(e.Left, dependent);
    }

    /// <summary>
    /// Dy = f(t)*(1+y^2) and Dy = f(t)*sqrt(1-y^2). The left-hand integral is atan or asin.
    /// </summary>
    private static bool TryAngleSeparable(E positive, E coefficient, string dependent, double at, bool haveY, double y0, out E solution)
    {
        solution = Num(0);
        if (!TrySplitY(positive, dependent, out var factor, out var gy))
            return false;
        string inverse;
        if (IsOnePlusSquare(gy, dependent))
            inverse = "tan";
        else if (gy.Kind == K.Call && gy.Text == "sqrt" && gy.Args.Length == 1 && IsUnitCircle(gy.Args[0], dependent))
            inverse = "sin";
        else
            return false;
        E integral;
        try
        {
            integral = Integrate(Bin(K.Div, factor, coefficient), "t");
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException("dsolve could not integrate the separable equation. " + ex.Message);
        }

        var shift = integral;
        if (!haveY)
            shift = Bin(K.Add, integral, Name("C1"));
        else
        {
            if (inverse == "sin" && Math.Abs(y0) > 1)
                throw new InvalidOperationException("dsolve asin separable needs an initial value in [-1, 1].");
            if (!TryAt(integral, at, out var atValue))
                throw new InvalidOperationException("dsolve could not apply the initial condition.");
            var target = inverse == "tan" ? Math.Atan(y0) : Math.Asin(y0);
            var constant = target - atValue;
            if (Math.Abs(constant) > 1e-12)
                shift = Bin(K.Add, integral, Literal(constant));
        }

        solution = Call(inverse, shift);
        return true;
    }

    private static bool IsUnitCircle(E e, string dependent)
    {
        if (IsOneMinusSquare(e, dependent))
            return true;
        if (e.Kind != K.Add)
            return false;
        return (IsOne(e.Left) && IsNegativeSquare(e.Right, dependent)) || (IsOne(e.Right) && IsNegativeSquare(e.Left, dependent));
    }

    private static bool IsNegativeSquare(E? e, string dependent)
        => e is { Kind: K.Mul, Left.Kind: K.Num } && e.Left.N == -e.Left.D && IsVarSquare(e.Right, dependent);

    private static bool TrySplitY(E e, string dependent, out E factor, out E gy)
    {
        factor = Num(1);
        gy = e;
        if (!Mentions(e, dependent))
            return false;
        if (e.Kind == K.Mul)
        {
            if (!Mentions(e.Left!, dependent) && TrySplitY(e.Right!, dependent, out var inner, out gy))
            {
                factor = IsOne(inner) ? e.Left! : Bin(K.Mul, e.Left!, inner);
                return !Mentions(gy, "t");
            }

            if (!Mentions(e.Right!, dependent) && TrySplitY(e.Left!, dependent, out var other, out gy))
            {
                factor = IsOne(other) ? e.Right! : Bin(K.Mul, e.Right!, other);
                return !Mentions(gy, "t");
            }
        }

        if (Mentions(e, "t"))
            return false;
        factor = Num(1);
        gy = e;
        return true;
    }

    private static bool SeparablePower(int power, E factor, E coefficient, double at, bool haveY, double y0, out E solution)
    {
        solution = Num(0);
        E integral;
        try
        {
            integral = Integrate(Bin(K.Div, factor, coefficient), "t");
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException("dsolve could not integrate the separable equation. " + ex.Message);
        }

        if (power is -1 or 2 or 3)
        {
            if (!haveY)
            {
                solution = SeparableClosed(power, integral, Name("C1"), 1);
                return true;
            }

            if ((power != -1 && Math.Abs(y0) < 1e-14) || !TryAt(integral, at, out var integralAt))
                throw new InvalidOperationException("dsolve could not apply the initial condition.");
            var constant = power switch
            {
                2 => -1 / y0 - integralAt,
                -1 => y0 * y0 / 2 - integralAt,
                _ => -1 / (2 * y0 * y0) - integralAt,
            };
            solution = SeparableClosed(power, integral, Literal(constant), y0);
            return true;
        }

        var exponent = 1 - power;
        if (!haveY)
        {
            solution = Bin(K.Pow, Bin(K.Mul, Num(exponent), Bin(K.Add, integral, Name("C1"))), Num(1, exponent));
            return true;
        }

        if (y0 <= 1e-14 || !TryAt(integral, at, out var atValue))
            throw new InvalidOperationException("dsolve needs a positive initial value for this separable power.");
        if (!TryIntegerPower(y0, exponent, out var numerator, out var denominator))
            throw new InvalidOperationException("dsolve needs a small positive integer initial value for this separable power.");
        E variable = Bin(K.Mul, Num(exponent), integral);
        if (Math.Abs(atValue) > 1e-12)
            variable = Bin(K.Add, variable, Literal(-exponent * atValue));
        solution = Bin(K.Pow, Bin(K.Add, Num(numerator, denominator), variable), Num(1, exponent));
        return true;
    }

    private static bool TryIntegerPower(double value, int exponent, out long numerator, out long denominator)
    {
        numerator = 1;
        denominator = 1;
        var rounded = Math.Round(value);
        if (Math.Abs(value - rounded) > 1e-9 || rounded <= 0 || rounded > 12)
            return false;
        var magnitude = Math.Abs(exponent);
        long power = 1;
        var basis = (long)rounded;
        for (var i = 0; i < magnitude; i++)
        {
            if (basis != 0 && power > long.MaxValue / basis)
                return false;
            power *= basis;
        }

        if (exponent >= 0)
            numerator = power;
        else
            denominator = power;
        return true;
    }

    private static E SeparableClosed(int power, E integral, E constant, double sign)
    {
        var shifted = Bin(K.Add, integral, constant);
        if (power == 2)
            return Neg(Bin(K.Div, Num(1), shifted));
        if (power == -1)
        {
            var root = Call("sqrt", Bin(K.Mul, Num(2), shifted));
            return sign < 0 ? Neg(root) : root;
        }

        var value = Bin(K.Div, Num(1), Call("sqrt", Neg(Bin(K.Mul, Num(2), shifted))));
        return sign < 0 ? Neg(value) : value;
    }

    private static bool TryExpY(E e, string dependent, out E factor)
    {
        factor = Num(1);
        if (e.Kind == K.Call && e.Text == "exp" && e.Args.Length == 1 && e.Args[0] is { Kind: K.Name, Text: var name } && name == dependent)
            return true;
        if (e.Kind != K.Mul)
            return false;
        if (TryExpY(e.Right!, dependent, out _) && !Mentions(e.Left!, dependent))
        {
            factor = e.Left!;
            return true;
        }

        if (TryExpY(e.Left!, dependent, out _) && !Mentions(e.Right!, dependent))
        {
            factor = e.Right!;
            return true;
        }

        return false;
    }

    private static bool SeparableExponential(E factor, E coefficient, double at, bool haveY, double y0, out E solution)
    {
        solution = Num(0);
        E integral;
        try
        {
            integral = Integrate(Bin(K.Div, factor, coefficient), "t");
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException("dsolve could not integrate the separable equation. " + ex.Message);
        }

        var constant = haveY
            ? Literal(-Math.Exp(-y0) - (TryAt(integral, at, out var integralAt) ? integralAt : throw new InvalidOperationException("dsolve could not apply the initial condition.")))
            : Name("C1");
        solution = Neg(Call("log", Neg(Bin(K.Add, integral, constant))));
        return true;
    }

    private static bool TryYPower(E e, string dependent, out int power, out E factor)
    {
        power = 0;
        factor = Num(1);
        if (e.Kind == K.Name && e.Text == dependent)
        {
            power = 1;
            return true;
        }

        if (e.Kind == K.Pow && e.Left is { Kind: K.Name } && e.Left.Text == dependent && e.Right is { Kind: K.Num, D: 1 } && e.Right.N is >= -4 and <= 6)
        {
            power = (int)e.Right.N;
            return true;
        }

        if (e.Kind == K.Mul && e.Left is { Kind: K.Num })
        {
            if (!TryYPower(e.Right!, dependent, out power, out factor))
                return false;
            factor = Bin(K.Mul, e.Left, factor);
            return true;
        }

        if (e.Kind == K.Div && !Mentions(e.Left!, dependent) && TryYPower(e.Right!, dependent, out power, out factor) && factor.Kind == K.Num && factor.N != 0)
        {
            var inverse = -power;
            if (inverse is < -4 or > 6)
                return false;
            power = inverse;
            factor = Bin(K.Div, e.Left!, factor);
            return true;
        }

        return false;
    }

    private const int ForceDegree = 6;

    /// <summary>
    /// Constant-coefficient linear equation. The right-hand side may be a polynomial of degree at most 6,
    /// or that polynomial times an exponential, a sine, a cosine, or an exponential times a sine or cosine.
    /// A resonant factor is multiplied by t, or by t squared for a double root.
    /// </summary>
    private static bool TryConstantForcing(E second, E first, E restoring, E rest, double at, bool haveY, double y0, bool haveDy, double dy0, out E solution)
    {
        solution = Num(0);
        var aa = (double)second.N / second.D;
        var bb = (double)first.N / first.D;
        var cc = (double)restoring.N / restoring.D;
        if (Math.Abs(aa) < 1e-14 && Math.Abs(bb) < 1e-14)
            return false;
        if (!TryForceShape(rest, out var polynomial, out var degree, out var exponentials, out var waves, out var modulated))
            return false;
        var particular = Num(0);
        double shift = 0;
        double slope = 0;
        if (degree >= 0)
        {
            var multiplicity = ZeroRoot(aa, bb, cc);
            if (!TryPolynomialParticular(aa, bb, cc, polynomial, degree, multiplicity, out var amplitudes))
                return false;
            particular = Bin(K.Add, particular, PolynomialTerm(amplitudes, multiplicity));
            shift += PolynomialValue(at, amplitudes, multiplicity);
            slope += PolynomialSlope(at, amplitudes, multiplicity);
        }

        foreach (var term in exponentials)
        {
            var shiftedB = 2 * aa * term.Rate + bb;
            var shiftedC = aa * term.Rate * term.Rate + bb * term.Rate + cc;
            var multiplicity = ZeroRoot(aa, shiftedB, shiftedC);
            if (!TryPolynomialParticular(aa, shiftedB, shiftedC, term.Coef, term.Degree, multiplicity, out var amplitudes))
                return false;
            particular = Bin(K.Add, particular, ExpSeriesTerm(amplitudes, multiplicity, term.Rate));
            shift += ExpSeriesValue(at, amplitudes, multiplicity, term.Rate);
            slope += ExpSeriesSlope(at, amplitudes, multiplicity, term.Rate);
        }

        foreach (var wave in waves)
        {
            if (!TryTrigSeries(aa, bb, cc, wave.Frequency, wave.Sine, wave.Cosine, wave.Degree, out var sine, out var cosine, out var multiplicity))
                return false;
            particular = Bin(K.Add, particular, TrigSeriesTerm(sine, cosine, multiplicity, wave.Frequency));
            shift += TrigSeriesValue(at, sine, cosine, multiplicity, wave.Frequency);
            slope += TrigSeriesSlope(at, sine, cosine, multiplicity, wave.Frequency);
        }

        foreach (var term in modulated)
        {
            if (!TryModulatedSeries(aa, bb, cc, term.Rate, term.Frequency, term.Sine, term.Cosine, term.Degree, out var sine, out var cosine, out var multiplicity))
                return false;
            particular = Bin(K.Add, particular, ModulatedTerm(sine, cosine, multiplicity, term.Rate, term.Frequency));
            shift += ModulatedValue(at, sine, cosine, multiplicity, term.Rate, term.Frequency);
            slope += ModulatedSlope(at, sine, cosine, multiplicity, term.Rate, term.Frequency);
        }

        particular = Rewrite(particular);
        var adjustedY = y0 - shift;
        var adjustedDy = dy0 - slope;
        E homogeneous = Math.Abs(aa) < 1e-14
            ? FirstOrder(first, restoring, Num(0), at, haveY, adjustedY)
            : SecondOrder(second, first, restoring, Num(0), at, haveY, adjustedY, haveDy, adjustedDy);
        solution = WithForce(homogeneous, particular);
        return true;
    }

    private static int ZeroRoot(double aa, double bb, double cc)
    {
        if (Math.Abs(cc) > 1e-12)
            return 0;
        if (Math.Abs(aa) < 1e-14)
            return 1;
        return Math.Abs(bb) < 1e-12 ? 2 : 1;
    }

    private static bool TryForceShape(
        E rest,
        out double[] polynomial,
        out int degree,
        out List<(double Rate, double[] Coef, int Degree)> exponentials,
        out List<(double Frequency, double[] Sine, double[] Cosine, int Degree)> waves,
        out List<(double Rate, double Frequency, double[] Sine, double[] Cosine, int Degree)> modulated)
    {
        polynomial = new double[ForceDegree + 1];
        degree = -1;
        exponentials = [];
        waves = [];
        modulated = [];
        if (IsZero(rest))
            return false;
        var pieces = new List<E>();
        CollectAdd(rest, pieces, 1);
        var flat = new List<E>();
        foreach (var piece in pieces)
            FlattenTerm(piece, flat);
        foreach (var piece in flat)
        {
            if (IsZero(piece))
                continue;
            if (TryNumber(piece, out var number))
            {
                polynomial[0] += -number;
                degree = Math.Max(degree, 0);
                continue;
            }

            var matched = false;
            for (var k = 1; k <= ForceDegree; k++)
            {
                if (!TryTPower(piece, k, out var coef))
                    continue;
                polynomial[k] += -coef;
                degree = Math.Max(degree, k);
                matched = true;
                break;
            }

            if (matched)
                continue;
            if (!TryProductTerm(piece, out var hasExp, out var rate, out var trig, out var frequency, out var weights))
                return false;
            var sineSign = 1.0;
            if (trig.Length > 0 && frequency < 0)
            {
                frequency = -frequency;
                if (trig == "sin")
                    sineSign = -1;
            }

            if (hasExp && trig.Length > 0)
            {
                var sine = new double[ForceDegree + 1];
                var cosine = new double[ForceDegree + 1];
                for (var k = 0; k < ForceDegree + 1; k++)
                {
                    if (trig == "sin")
                        sine[k] = -sineSign * weights[k];
                    else
                        cosine[k] = -weights[k];
                }

                AddModulated(modulated, rate, frequency, sine, cosine);
                continue;
            }

            if (hasExp)
            {
                var contrib = new double[ForceDegree + 1];
                for (var k = 0; k < ForceDegree + 1; k++)
                    contrib[k] = -weights[k];
                AddExpSeries(exponentials, rate, contrib);
                continue;
            }

            var waveSine = new double[ForceDegree + 1];
            var waveCosine = new double[ForceDegree + 1];
            for (var k = 0; k < ForceDegree + 1; k++)
            {
                if (trig == "sin")
                    waveSine[k] = -sineSign * weights[k];
                else
                    waveCosine[k] = -weights[k];
            }

            AddWaveSeries(waves, frequency, waveSine, waveCosine);
        }

        return degree >= 0 || exponentials.Count > 0 || waves.Count > 0 || modulated.Count > 0;
    }

    private static void FlattenTerm(E e, List<E> into)
    {
        if (e.Kind == K.Neg)
        {
            var inner = new List<E>();
            FlattenTerm(e.Left!, inner);
            foreach (var part in inner)
                into.Add(Neg(part));
            return;
        }

        if (e.Kind == K.Mul && e.Left!.Kind == K.Add)
        {
            FlattenTerm(Bin(K.Mul, e.Left.Left!, e.Right!), into);
            FlattenTerm(Bin(K.Mul, e.Left.Right!, e.Right!), into);
            return;
        }

        if (e.Kind == K.Mul && e.Right!.Kind == K.Add)
        {
            FlattenTerm(Bin(K.Mul, e.Left!, e.Right.Left!), into);
            FlattenTerm(Bin(K.Mul, e.Left!, e.Right.Right!), into);
            return;
        }

        into.Add(e);
    }

    private static void AddExpSeries(List<(double Rate, double[] Coef, int Degree)> terms, double rate, double[] coef)
    {
        var incoming = SeriesDegree(coef);
        if (incoming < 0)
            return;
        for (var i = 0; i < terms.Count; i++)
        {
            if (Math.Abs(terms[i].Rate - rate) > 1e-9)
                continue;
            for (var k = 0; k < ForceDegree + 1; k++)
                terms[i].Coef[k] += coef[k];
            terms[i] = (rate, terms[i].Coef, SeriesDegree(terms[i].Coef));
            return;
        }

        var copy = new double[ForceDegree + 1];
        for (var k = 0; k < ForceDegree + 1; k++)
            copy[k] = coef[k];
        terms.Add((rate, copy, incoming));
    }

    private static void AddWaveSeries(List<(double Frequency, double[] Sine, double[] Cosine, int Degree)> waves, double frequency, double[] sine, double[] cosine)
    {
        var incoming = Math.Max(SeriesDegree(sine), SeriesDegree(cosine));
        if (incoming < 0)
            return;
        for (var i = 0; i < waves.Count; i++)
        {
            if (Math.Abs(waves[i].Frequency - frequency) > 1e-9)
                continue;
            for (var k = 0; k < ForceDegree + 1; k++)
            {
                waves[i].Sine[k] += sine[k];
                waves[i].Cosine[k] += cosine[k];
            }

            waves[i] = (frequency, waves[i].Sine, waves[i].Cosine, Math.Max(SeriesDegree(waves[i].Sine), SeriesDegree(waves[i].Cosine)));
            return;
        }

        var sineCopy = new double[ForceDegree + 1];
        var cosineCopy = new double[ForceDegree + 1];
        for (var k = 0; k < ForceDegree + 1; k++)
        {
            sineCopy[k] = sine[k];
            cosineCopy[k] = cosine[k];
        }

        waves.Add((frequency, sineCopy, cosineCopy, incoming));
    }

    private static int SeriesDegree(double[] coef)
    {
        var degree = -1;
        for (var k = 0; k < coef.Length; k++)
        {
            if (Math.Abs(coef[k]) > 1e-14)
                degree = k;
        }

        return degree;
    }

    private static void AddModulated(List<(double Rate, double Frequency, double[] Sine, double[] Cosine, int Degree)> terms, double rate, double frequency, double[] sine, double[] cosine)
    {
        var incoming = Math.Max(SeriesDegree(sine), SeriesDegree(cosine));
        if (incoming < 0)
            return;
        for (var i = 0; i < terms.Count; i++)
        {
            if (Math.Abs(terms[i].Rate - rate) > 1e-9 || Math.Abs(terms[i].Frequency - frequency) > 1e-9)
                continue;
            for (var k = 0; k < ForceDegree + 1; k++)
            {
                terms[i].Sine[k] += sine[k];
                terms[i].Cosine[k] += cosine[k];
            }

            terms[i] = (rate, frequency, terms[i].Sine, terms[i].Cosine, Math.Max(SeriesDegree(terms[i].Sine), SeriesDegree(terms[i].Cosine)));
            return;
        }

        var sineCopy = new double[ForceDegree + 1];
        var cosineCopy = new double[ForceDegree + 1];
        for (var k = 0; k < ForceDegree + 1; k++)
        {
            sineCopy[k] = sine[k];
            cosineCopy[k] = cosine[k];
        }

        terms.Add((rate, frequency, sineCopy, cosineCopy, incoming));
    }

    private static bool TryProductTerm(E e, out bool hasExp, out double rate, out string trig, out double frequency, out double[] powers)
    {
        hasExp = false;
        rate = 0;
        trig = "";
        frequency = 0;
        powers = new double[ForceDegree + 1];
        double scale = 1;
        var power = 0;
        var expSeen = 0;
        var trigSeen = 0;
        double foundRate = 0;
        double foundWave = 0;
        var foundTrig = "";
        if (!Walk(e) || power is < 0 or > ForceDegree || expSeen + trigSeen == 0 || expSeen > 1 || trigSeen > 1)
            return false;
        if (expSeen == 1 && Math.Abs(foundRate) <= 1e-14)
            return false;
        if (trigSeen == 1 && Math.Abs(foundWave) <= 1e-14)
            return false;
        powers[power] = scale;
        hasExp = expSeen == 1;
        rate = foundRate;
        trig = foundTrig;
        frequency = foundWave;
        return true;

        bool Walk(E node)
        {
            if (node.Kind == K.Neg)
            {
                scale = -scale;
                return Walk(node.Left!);
            }

            if (node.Kind == K.Mul)
                return Walk(node.Left!) && Walk(node.Right!);
            if (node.Kind == K.Div && TryNumber(node.Right!, out var denominator) && Math.Abs(denominator) > 1e-14)
            {
                scale /= denominator;
                return Walk(node.Left!);
            }

            if (TryNumber(node, out var number))
            {
                scale *= number;
                return true;
            }

            if (node.Kind == K.Name && node.Text == "t")
            {
                power++;
                return power <= ForceDegree;
            }

            if (node.Kind == K.Pow && node.Left is { Kind: K.Name, Text: "t" } && node.Right is { Kind: K.Num, D: 1, N: >= 1 and <= ForceDegree })
            {
                power += (int)node.Right.N;
                return power <= ForceDegree;
            }

            if (node.Kind != K.Call || node.Args.Length != 1 || !TryLinearT(node.Args[0], out var slope))
                return false;
            if (node.Text == "exp")
            {
                expSeen++;
                foundRate = slope;
                return true;
            }

            if (node.Text is not ("sin" or "cos"))
                return false;
            trigSeen++;
            foundTrig = node.Text;
            foundWave = slope;
            return true;
        }
    }

    private static bool TryLinearT(E e, out double coef)
    {
        coef = 0;
        if (e.Kind == K.Name && e.Text == "t")
        {
            coef = 1;
            return true;
        }

        if (e.Kind == K.Neg && TryLinearT(e.Left!, out coef))
        {
            coef = -coef;
            return true;
        }

        if (e.Kind == K.Mul && TryNumber(e.Left!, out coef) && TryLinearT(e.Right!, out var inner))
        {
            coef *= inner;
            return true;
        }

        if (e.Kind == K.Mul && TryNumber(e.Right!, out coef) && TryLinearT(e.Left!, out var swapped))
        {
            coef *= swapped;
            return true;
        }

        return false;
    }

    private static bool TryPolynomialParticular(double aa, double bb, double cc, double[] polynomial, int degree, int multiplicity, out double[] amplitudes)
    {
        var width = degree + 1;
        amplitudes = new double[width];
        var matrix = new double[width * width];
        var rhs = new double[width];
        for (var row = 0; row < width; row++)
        {
            rhs[row] = polynomial[row];
            for (var column = 0; column < width; column++)
            {
                var power = column + multiplicity;
                double entry = 0;
                if (power == row)
                    entry += cc;
                if (power - 1 == row)
                    entry += bb * power;
                if (power - 2 == row)
                    entry += aa * power * (power - 1);
                matrix[row * width + column] = entry;
            }
        }

        return SolveDense(matrix, rhs, width) && Copy(rhs, amplitudes);
    }

    private static bool Copy(double[] source, double[] target)
    {
        for (var i = 0; i < target.Length; i++)
            target[i] = SnapCoef(source[i]);
        return true;
    }

    private static bool SolveDense(double[] matrix, double[] rhs, int width)
    {
        for (var column = 0; column < width; column++)
        {
            var pivot = column;
            var best = Math.Abs(matrix[column * width + column]);
            for (var row = column + 1; row < width; row++)
            {
                var value = Math.Abs(matrix[row * width + column]);
                if (value <= best)
                    continue;
                best = value;
                pivot = row;
            }

            if (best <= 1e-12)
                return false;
            if (pivot != column)
            {
                for (var k = column; k < width; k++)
                    (matrix[column * width + k], matrix[pivot * width + k]) = (matrix[pivot * width + k], matrix[column * width + k]);
                (rhs[column], rhs[pivot]) = (rhs[pivot], rhs[column]);
            }

            var diag = matrix[column * width + column];
            for (var row = column + 1; row < width; row++)
            {
                var factor = matrix[row * width + column] / diag;
                for (var k = column; k < width; k++)
                    matrix[row * width + k] -= factor * matrix[column * width + k];
                rhs[row] -= factor * rhs[column];
            }
        }

        for (var row = width - 1; row >= 0; row--)
        {
            var sum = rhs[row];
            for (var column = row + 1; column < width; column++)
                sum -= matrix[row * width + column] * rhs[column];
            rhs[row] = sum / matrix[row * width + row];
        }

        return true;
    }

    private static bool TryTrigSeries(double aa, double bb, double cc, double frequency, double[] sineForce, double[] cosineForce, int degree, out double[] sine, out double[] cosine, out int multiplicity)
    {
        var count = degree + 1;
        sine = new double[count];
        cosine = new double[count];
        var real = cc - aa * frequency * frequency;
        var imag = bb * frequency;
        var resonant = real * real + imag * imag <= 1e-8;
        multiplicity = resonant ? 1 : 0;
        if (resonant && (Math.Abs(aa) <= 1e-14 || Math.Abs(frequency) <= 1e-14))
            return false;
        var width = 2 * count;
        var matrix = new double[width * width];
        var rhs = new double[width];
        for (var row = 0; row < count; row++)
        {
            rhs[2 * row] = sineForce[row];
            rhs[2 * row + 1] = cosineForce[row];
        }

        for (var k = 0; k < count; k++)
        {
            var q = k + multiplicity;
            var columnA = 2 * k;
            var columnB = 2 * k + 1;
            var quad = aa * q * (q - 1.0);
            AddEntry(q, columnA, real, imag);
            AddEntry(q, columnB, -imag, real);
            AddEntry(q - 1, columnA, bb * q, 2 * aa * frequency * q);
            AddEntry(q - 1, columnB, -2 * aa * frequency * q, bb * q);
            AddEntry(q - 2, columnA, quad, 0);
            AddEntry(q - 2, columnB, 0, quad);
        }

        if (!SolveDense(matrix, rhs, width))
            return false;
        for (var k = 0; k < count; k++)
        {
            sine[k] = SnapCoef(rhs[2 * k]);
            cosine[k] = SnapCoef(rhs[2 * k + 1]);
        }

        return true;

        void AddEntry(int power, int column, double sinePart, double cosinePart)
        {
            if (power < 0 || power >= count)
                return;
            matrix[(2 * power) * width + column] += sinePart;
            matrix[(2 * power + 1) * width + column] += cosinePart;
        }
    }

    private static bool TryModulatedSeries(double aa, double bb, double cc, double rate, double frequency, double[] sineForce, double[] cosineForce, int degree, out double[] sine, out double[] cosine, out int multiplicity)
    {
        var count = degree + 1;
        sine = new double[count];
        cosine = new double[count];
        multiplicity = 0;
        var s = new Complex(rate, frequency);
        var shiftedB = 2 * aa * s + bb;
        var shiftedC = aa * s * s + bb * s + cc;
        if (shiftedC.Magnitude > 1e-8)
            multiplicity = 0;
        else if (shiftedB.Magnitude > 1e-8)
            multiplicity = 1;
        else if (Math.Abs(aa) > 1e-14)
            multiplicity = 2;
        else
            return false;
        var matrix = new Complex[count * count];
        var rhs = new Complex[count];
        for (var row = 0; row < count; row++)
        {
            rhs[row] = new Complex(cosineForce[row], -sineForce[row]);
            for (var column = 0; column < count; column++)
            {
                var power = column + multiplicity;
                var entry = Complex.Zero;
                if (power == row)
                    entry += shiftedC;
                if (power - 1 == row)
                    entry += shiftedB * power;
                if (power - 2 == row)
                    entry += aa * power * (power - 1);
                matrix[row * count + column] = entry;
            }
        }

        if (!SolveComplex(matrix, rhs, count))
            return false;
        for (var k = 0; k < count; k++)
        {
            cosine[k] = SnapCoef(rhs[k].Real);
            sine[k] = SnapCoef(-rhs[k].Imaginary);
        }

        return true;
    }

    private static bool SolveComplex(Complex[] matrix, Complex[] rhs, int width)
    {
        for (var column = 0; column < width; column++)
        {
            var pivot = column;
            var best = matrix[column * width + column].Magnitude;
            for (var row = column + 1; row < width; row++)
            {
                var value = matrix[row * width + column].Magnitude;
                if (value <= best)
                    continue;
                best = value;
                pivot = row;
            }

            if (best <= 1e-12)
                return false;
            if (pivot != column)
            {
                for (var k = column; k < width; k++)
                    (matrix[column * width + k], matrix[pivot * width + k]) = (matrix[pivot * width + k], matrix[column * width + k]);
                (rhs[column], rhs[pivot]) = (rhs[pivot], rhs[column]);
            }

            var diag = matrix[column * width + column];
            for (var row = column + 1; row < width; row++)
            {
                var factor = matrix[row * width + column] / diag;
                for (var k = column; k < width; k++)
                    matrix[row * width + k] -= factor * matrix[column * width + k];
                rhs[row] -= factor * rhs[column];
            }
        }

        for (var row = width - 1; row >= 0; row--)
        {
            var sum = rhs[row];
            for (var column = row + 1; column < width; column++)
                sum -= matrix[row * width + column] * rhs[column];
            rhs[row] = sum / matrix[row * width + row];
        }

        return true;
    }

    private static E PolynomialTerm(double[] amplitudes, int multiplicity)
    {
        E sum = Num(0);
        for (var k = 0; k < amplitudes.Length; k++)
            sum = Bin(K.Add, sum, Scaled(amplitudes[k], TimePower(k + multiplicity)));
        return sum;
    }

    private static double PolynomialValue(double t, double[] amplitudes, int multiplicity)
    {
        double sum = 0;
        for (var k = 0; k < amplitudes.Length; k++)
            sum += amplitudes[k] * Math.Pow(t, k + multiplicity);
        return sum;
    }

    private static double PolynomialSlope(double t, double[] amplitudes, int multiplicity)
    {
        double sum = 0;
        for (var k = 0; k < amplitudes.Length; k++)
        {
            var power = k + multiplicity;
            if (power == 0)
                continue;
            sum += amplitudes[k] * power * Math.Pow(t, power - 1);
        }

        return sum;
    }

    private static E ExpSeriesTerm(double[] amplitudes, int multiplicity, double rate)
    {
        var exp = Call("exp", RateAngle(rate));
        E sum = Num(0);
        for (var k = 0; k < amplitudes.Length; k++)
            sum = Bin(K.Add, sum, Factor(amplitudes[k], Carrier(k + multiplicity, exp)));
        return sum;
    }

    private static E TrigSeriesTerm(double[] sine, double[] cosine, int multiplicity, double frequency)
    {
        var angle = Angle(frequency);
        E sum = Num(0);
        for (var k = 0; k < sine.Length; k++)
        {
            var carrier = Carrier(k + multiplicity, Call("sin", angle));
            var cosineCarrier = Carrier(k + multiplicity, Call("cos", angle));
            sum = Bin(K.Add, sum, Factor(sine[k], carrier));
            sum = Bin(K.Add, sum, Factor(cosine[k], cosineCarrier));
        }

        return sum;
    }

    private static E ModulatedTerm(double[] sine, double[] cosine, int multiplicity, double rate, double frequency)
    {
        var exp = Call("exp", RateAngle(rate));
        var angle = Angle(frequency);
        E sum = Num(0);
        for (var k = 0; k < sine.Length; k++)
        {
            var power = k + multiplicity;
            sum = Bin(K.Add, sum, Factor(cosine[k], Carrier(power, Bin(K.Mul, exp, Call("cos", angle)))));
            sum = Bin(K.Add, sum, Factor(sine[k], Carrier(power, Bin(K.Mul, exp, Call("sin", angle)))));
        }

        return sum;
    }

    private static double ModulatedValue(double t, double[] sine, double[] cosine, int multiplicity, double rate, double frequency)
    {
        var s = new Complex(rate, frequency);
        double sum = 0;
        for (var k = 0; k < sine.Length; k++)
        {
            var amplitude = new Complex(cosine[k], -sine[k]);
            sum += (amplitude * Math.Pow(t, k + multiplicity) * Complex.Exp(s * t)).Real;
        }

        return sum;
    }

    private static double ModulatedSlope(double t, double[] sine, double[] cosine, int multiplicity, double rate, double frequency)
    {
        var s = new Complex(rate, frequency);
        double sum = 0;
        for (var k = 0; k < sine.Length; k++)
        {
            var q = k + multiplicity;
            var amplitude = new Complex(cosine[k], -sine[k]);
            var power = Math.Pow(t, q);
            var dropped = q == 0 ? 0 : q * Math.Pow(t, q - 1);
            var factor = dropped + s * power;
            sum += (amplitude * factor * Complex.Exp(s * t)).Real;
        }

        return sum;
    }

    private static double ModulatedCurve(double t, double[] sine, double[] cosine, int multiplicity, double rate, double frequency)
    {
        var s = new Complex(rate, frequency);
        double sum = 0;
        for (var k = 0; k < sine.Length; k++)
        {
            var q = k + multiplicity;
            var amplitude = new Complex(cosine[k], -sine[k]);
            var power = Math.Pow(t, q);
            var first = q == 0 ? 0 : q * Math.Pow(t, q - 1);
            var second = q < 2 ? 0 : q * (q - 1) * Math.Pow(t, q - 2);
            var factor = second + 2 * s * first + s * s * power;
            sum += (amplitude * factor * Complex.Exp(s * t)).Real;
        }

        return sum;
    }

    private static E Carrier(int power, E wave)
        => power == 0 ? wave : Bin(K.Mul, TimePower(power), wave);

    private static E Factor(double value, E body)
    {
        var coef = RationalCoef(value);
        if (IsZero(coef))
            return Num(0);
        if (IsOne(coef))
            return body;
        if (IsNegOne(coef))
            return Neg(body);
        return Bin(K.Mul, coef, body);
    }

    private static E RationalCoef(double value)
    {
        if (!double.IsFinite(value))
            throw new InvalidOperationException("dsolve produced a non-finite coefficient.");
        if (Math.Abs(value) < 1e-12)
            return Num(0);
        var round = Math.Round(value);
        if (Math.Abs(value - round) < 1e-9 && Math.Abs(round) <= 12)
            return Num((long)round);
        for (long denominator = 2; denominator <= 12; denominator++)
        {
            var numerator = Math.Round(value * denominator);
            if (Math.Abs(numerator) > 48)
                continue;
            if (Math.Abs(value * denominator - numerator) < 1e-8)
                return Num((long)numerator, denominator);
        }

        return Literal(value);
    }

    private static E RateAngle(double rate)
    {
        if (Math.Abs(rate - 1) < 1e-9)
            return Name("t");
        if (Math.Abs(rate + 1) < 1e-9)
            return Neg(Name("t"));
        return Bin(K.Mul, Literal(rate), Name("t"));
    }

    private static double ExpSeriesValue(double t, double[] amplitudes, int multiplicity, double rate)
        => PolynomialValue(t, amplitudes, multiplicity) * Math.Exp(rate * t);

    private static double ExpSeriesSlope(double t, double[] amplitudes, int multiplicity, double rate)
    {
        var value = PolynomialValue(t, amplitudes, multiplicity);
        var slope = PolynomialSlope(t, amplitudes, multiplicity);
        return (slope + rate * value) * Math.Exp(rate * t);
    }

    private static double TrigSeriesValue(double t, double[] sine, double[] cosine, int multiplicity, double frequency)
    {
        double sinCoef = 0;
        double cosCoef = 0;
        for (var k = 0; k < sine.Length; k++)
        {
            var power = Math.Pow(t, k + multiplicity);
            sinCoef += sine[k] * power;
            cosCoef += cosine[k] * power;
        }

        return sinCoef * Math.Sin(frequency * t) + cosCoef * Math.Cos(frequency * t);
    }

    private static double TrigSeriesSlope(double t, double[] sine, double[] cosine, int multiplicity, double frequency)
    {
        double sinCoef = 0;
        double cosCoef = 0;
        double sinSlope = 0;
        double cosSlope = 0;
        for (var k = 0; k < sine.Length; k++)
        {
            var q = k + multiplicity;
            var power = Math.Pow(t, q);
            sinCoef += sine[k] * power;
            cosCoef += cosine[k] * power;
            if (q == 0)
                continue;
            var dropped = q * Math.Pow(t, q - 1);
            sinSlope += sine[k] * dropped;
            cosSlope += cosine[k] * dropped;
        }

        var sn = Math.Sin(frequency * t);
        var cs = Math.Cos(frequency * t);
        return sinSlope * sn + sinCoef * frequency * cs + cosSlope * cs - cosCoef * frequency * sn;
    }

    /// <summary>
    /// Constant-coefficient third-order equation. The right-hand side is a polynomial of degree at most 6,
    /// possibly multiplied by an exponential, a sine, a cosine, or an exponential times a sine or cosine.
    /// Initial conditions, when any are given, must include y, Dy, and D2y at the same t.
    /// </summary>
    private static bool TryThirdOrder(
        E third, E second, E first, E restoring, E rest,
        double at, bool haveY, double y0, bool haveDy, double dy0, bool haveD2, double d2y0,
        out E solution)
    {
        solution = Num(0);
        if (third.Kind != K.Num || second.Kind != K.Num || first.Kind != K.Num || restoring.Kind != K.Num)
            return false;
        var a3 = (double)third.N / third.D;
        var a2 = (double)second.N / second.D;
        var a1 = (double)first.N / first.D;
        var a0 = (double)restoring.N / restoring.D;
        if (Math.Abs(a3) < 1e-14)
            return false;
        var any = haveY || haveDy || haveD2;
        var all = haveY && haveDy && haveD2;
        if (any && !all)
            throw new InvalidOperationException("dsolve needs y, Dy, and D2y together for a third-order equation.");

        var polynomial = new double[ForceDegree + 1];
        var degree = -1;
        List<(double Rate, double[] Coef, int Degree)> exponentials = [];
        List<(double Frequency, double[] Sine, double[] Cosine, int Degree)> waves = [];
        List<(double Rate, double Frequency, double[] Sine, double[] Cosine, int Degree)> modulated = [];
        if (!IsZero(rest))
        {
            if (!TryForceShape(rest, out polynomial, out degree, out exponentials, out waves, out modulated))
                return false;
        }

        var particular = Num(0);
        double yp = 0, dyp = 0, d2yp = 0;
        if (degree >= 0)
            AddThirdPolynomial(a3, a2, a1, a0, polynomial, degree, at, ref particular, ref yp, ref dyp, ref d2yp);
        foreach (var term in exponentials)
            AddThirdExponential(a3, a2, a1, a0, term.Rate, term.Coef, term.Degree, at, ref particular, ref yp, ref dyp, ref d2yp);
        foreach (var wave in waves)
            AddThirdOscillation(a3, a2, a1, a0, 0, wave.Frequency, wave.Sine, wave.Cosine, wave.Degree, at, ref particular, ref yp, ref dyp, ref d2yp);
        foreach (var term in modulated)
            AddThirdOscillation(a3, a2, a1, a0, term.Rate, term.Frequency, term.Sine, term.Cosine, term.Degree, at, ref particular, ref yp, ref dyp, ref d2yp);

        if (!TryCubicModes(a3, a2, a1, a0, out var modes))
            throw new InvalidOperationException("dsolve could not solve the third-order characteristic equation.");

        E homo;
        if (!all)
        {
            homo = Num(0);
            for (var i = 0; i < modes.Count; i++)
                homo = Bin(K.Add, homo, Bin(K.Mul, Name("C" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)), ModeExpr(modes[i])));
        }
        else
        {
            var matrix = new double[9];
            var rhs = new[] { y0 - yp, dy0 - dyp, d2y0 - d2yp };
            for (var column = 0; column < 3; column++)
            {
                ModeJet(modes[column], at, out var value, out var slope, out var curve);
                matrix[column] = value;
                matrix[3 + column] = slope;
                matrix[6 + column] = curve;
            }

            if (!SolveDense(matrix, rhs, 3))
                throw new InvalidOperationException("dsolve could not fit the third-order initial conditions.");
            homo = Num(0);
            for (var i = 0; i < 3; i++)
                homo = Bin(K.Add, homo, Factor(SnapCoef(rhs[i]), ModeExpr(modes[i])));
        }

        solution = WithForce(homo, particular);
        return true;
    }

    private static void AddThirdPolynomial(
        double a3, double a2, double a1, double a0, double[] polynomial, int degree, double at,
        ref E particular, ref double value, ref double slope, ref double curve)
    {
        if (!TryCubicPolynomial(a3, a2, a1, a0, polynomial, degree, out var amplitudes, out var multiplicity))
            throw new InvalidOperationException("dsolve could not build a third-order particular solution.");
        particular = Bin(K.Add, particular, PolynomialTerm(amplitudes, multiplicity));
        value += PolynomialValue(at, amplitudes, multiplicity);
        slope += PolynomialSlope(at, amplitudes, multiplicity);
        curve += PolynomialCurve(at, amplitudes, multiplicity);
    }

    private static void AddThirdExponential(
        double a3, double a2, double a1, double a0, double rate, double[] coef, int degree, double at,
        ref E particular, ref double value, ref double slope, ref double curve)
    {
        var shiftedSecond = 3 * a3 * rate + a2;
        var shiftedFirst = 3 * a3 * rate * rate + 2 * a2 * rate + a1;
        var shiftedRest = ((a3 * rate + a2) * rate + a1) * rate + a0;
        if (!TryCubicPolynomial(a3, shiftedSecond, shiftedFirst, shiftedRest, coef, degree, out var amplitudes, out var multiplicity))
            throw new InvalidOperationException("dsolve could not build a third-order particular solution.");
        particular = Bin(K.Add, particular, ExpSeriesTerm(amplitudes, multiplicity, rate));
        value += ExpSeriesValue(at, amplitudes, multiplicity, rate);
        slope += ExpSeriesSlope(at, amplitudes, multiplicity, rate);
        curve += ExpSeriesCurve(at, amplitudes, multiplicity, rate);
    }

    private static void AddThirdOscillation(
        double a3, double a2, double a1, double a0, double rate, double frequency,
        double[] sineForce, double[] cosineForce, int degree, double at,
        ref E particular, ref double value, ref double slope, ref double curve)
    {
        var s = new Complex(rate, frequency);
        var shiftedSecond = 3 * a3 * s + a2;
        var shiftedFirst = 3 * a3 * s * s + 2 * a2 * s + a1;
        var shiftedRest = ((a3 * s + a2) * s + a1) * s + a0;
        var multiplicity = OscillationOrder(shiftedSecond, shiftedFirst, shiftedRest);
        var forcing = new Complex[degree + 1];
        for (var k = 0; k < forcing.Length; k++)
            forcing[k] = new Complex(cosineForce[k], -sineForce[k]);
        if (!TryCubicComplex(a3, shiftedSecond, shiftedFirst, shiftedRest, forcing, multiplicity, out var amplitudes))
            throw new InvalidOperationException("dsolve could not build a third-order particular solution.");
        var sine = new double[amplitudes.Length];
        var cosine = new double[amplitudes.Length];
        for (var k = 0; k < amplitudes.Length; k++)
        {
            cosine[k] = SnapCoef(amplitudes[k].Real);
            sine[k] = SnapCoef(-amplitudes[k].Imaginary);
        }

        var term = Math.Abs(rate) < 1e-9
            ? TrigSeriesTerm(sine, cosine, multiplicity, frequency)
            : ModulatedTerm(sine, cosine, multiplicity, rate, frequency);
        particular = Bin(K.Add, particular, term);
        value += ModulatedValue(at, sine, cosine, multiplicity, rate, frequency);
        slope += ModulatedSlope(at, sine, cosine, multiplicity, rate, frequency);
        curve += ModulatedCurve(at, sine, cosine, multiplicity, rate, frequency);
    }

    private static int OscillationOrder(Complex second, Complex first, Complex rest)
    {
        if (rest.Magnitude > 1e-8)
            return 0;
        if (first.Magnitude > 1e-8)
            return 1;
        if (second.Magnitude > 1e-8)
            return 2;
        return 3;
    }

    private static bool TryCubicComplex(double lead, Complex second, Complex first, Complex rest, Complex[] forcing, int multiplicity, out Complex[] amplitudes)
    {
        var width = forcing.Length;
        amplitudes = new Complex[width];
        var matrix = new Complex[width * width];
        var rhs = new Complex[width];
        for (var row = 0; row < width; row++)
        {
            rhs[row] = forcing[row];
            for (var column = 0; column < width; column++)
            {
                var power = column + multiplicity;
                var entry = Complex.Zero;
                if (power == row)
                    entry += rest;
                if (power - 1 == row)
                    entry += first * power;
                if (power - 2 == row)
                    entry += second * power * (power - 1);
                if (power - 3 == row)
                    entry += lead * power * (power - 1) * (power - 2);
                matrix[row * width + column] = entry;
            }
        }

        if (!SolveComplex(matrix, rhs, width))
            return false;
        for (var k = 0; k < width; k++)
            amplitudes[k] = rhs[k];
        return true;
    }

    private static double ExpSeriesCurve(double t, double[] amplitudes, int multiplicity, double rate)
    {
        var value = PolynomialValue(t, amplitudes, multiplicity);
        var slope = PolynomialSlope(t, amplitudes, multiplicity);
        var curve = PolynomialCurve(t, amplitudes, multiplicity);
        return (curve + 2 * rate * slope + rate * rate * value) * Math.Exp(rate * t);
    }

    private static bool TryCubicPolynomial(double a3, double a2, double a1, double a0, double[] poly, int degree, out double[] amplitudes, out int multiplicity)
    {
        amplitudes = [];
        multiplicity = 0;
        if (Math.Abs(a0) > 1e-10)
            multiplicity = 0;
        else if (Math.Abs(a1) > 1e-10)
            multiplicity = 1;
        else if (Math.Abs(a2) > 1e-10)
            multiplicity = 2;
        else if (Math.Abs(a3) > 1e-10)
            multiplicity = 3;
        else
            return false;
        var width = degree + 1;
        amplitudes = new double[width];
        var matrix = new double[width * width];
        var rhs = new double[width];
        for (var k = 0; k < width; k++)
            rhs[k] = poly[k];
        for (var row = 0; row < width; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var power = column + multiplicity;
                double entry = 0;
                if (power == row)
                    entry += a0;
                if (power - 1 == row)
                    entry += a1 * power;
                if (power - 2 == row)
                    entry += a2 * power * (power - 1);
                if (power - 3 == row)
                    entry += a3 * power * (power - 1) * (power - 2);
                matrix[row * width + column] = entry;
            }
        }

        return SolveDense(matrix, rhs, width) && Copy(rhs, amplitudes);
    }

    private static double PolynomialCurve(double t, double[] amplitudes, int multiplicity)
    {
        double sum = 0;
        for (var k = 0; k < amplitudes.Length; k++)
        {
            var power = k + multiplicity;
            if (power < 2)
                continue;
            sum += amplitudes[k] * power * (power - 1) * Math.Pow(t, power - 2);
        }

        return sum;
    }

    private static bool TryCubicModes(double a3, double a2, double a1, double a0, out List<(double Real, double Imag, int Power, bool Sine)> modes)
    {
        modes = [];
        var raw = CubicRoots(a3, a2, a1, a0);
        var real = new List<double>();
        var alpha = 0.0;
        var beta = 0.0;
        var pairs = 0;
        foreach (var root in raw)
        {
            var re = SnapRoot(root.Real);
            var im = SnapRoot(root.Imaginary);
            if (Math.Abs(im) < 1e-8)
            {
                real.Add(re);
                continue;
            }

            if (im < 0)
                continue;
            pairs++;
            alpha = re;
            beta = im;
        }

        if (pairs > 1 || pairs == 0 && real.Count != 3 || pairs == 1 && real.Count != 1)
            return false;
        real.Sort(static (left, right) => right.CompareTo(left));
        var index = 0;
        while (index < real.Count)
        {
            var root = real[index];
            var count = 1;
            while (index + count < real.Count && Math.Abs(real[index + count] - root) < 1e-5)
                count++;
            for (var power = 0; power < count; power++)
                modes.Add((root, 0, power, false));
            index += count;
        }

        if (pairs == 1)
        {
            modes.Add((alpha, beta, 0, false));
            modes.Add((alpha, beta, 0, true));
        }

        return modes.Count == 3;
    }

    private static Complex[] CubicRoots(double a3, double a2, double a1, double a0)
    {
        var lead = a2 / a3;
        var middle = a1 / a3;
        var constant = a0 / a3;
        var shift = lead / 3.0;
        var p = middle - lead * lead / 3.0;
        var q = constant + (2.0 * lead * lead * lead - 9.0 * lead * middle) / 27.0;
        var disc = q * q / 4.0 + p * p * p / 27.0;
        if (disc > 1e-12)
        {
            var rootDisc = Math.Sqrt(disc);
            var u = Math.Cbrt(-q / 2.0 + rootDisc);
            var v = Math.Cbrt(-q / 2.0 - rootDisc);
            var half = -(u + v) / 2.0;
            var imag = (u - v) * Math.Sqrt(3.0) / 2.0;
            return
            [
                new Complex(u + v - shift, 0),
                new Complex(half - shift, imag),
                new Complex(half - shift, -imag),
            ];
        }

        if (disc < -1e-12)
        {
            var radius = Math.Sqrt(-p / 3.0);
            var arg = Math.Acos(Math.Clamp((-q / 2.0) / (radius * radius * radius), -1, 1));
            var roots = new Complex[3];
            for (var k = 0; k < 3; k++)
            {
                var z = 2.0 * radius * Math.Cos((arg - 2.0 * Math.PI * k) / 3.0);
                roots[k] = new Complex(z - shift, 0);
            }

            return roots;
        }

        if (Math.Abs(p) < 1e-10)
        {
            var root = new Complex(-shift, 0);
            return [root, root, root];
        }

        var cube = Math.Cbrt(-q / 2.0);
        var simple = new Complex(2.0 * cube - shift, 0);
        var repeated = new Complex(-cube - shift, 0);
        return [simple, repeated, repeated];
    }

    private static double SnapRoot(double value)
    {
        if (Math.Abs(value) < 1e-8)
            return 0;
        var round = Math.Round(value);
        if (Math.Abs(value - round) < 1e-6 && Math.Abs(round) <= 12)
            return round;
        return value;
    }

    private static void ModeJet((double Real, double Imag, int Power, bool Sine) mode, double t, out double value, out double slope, out double curve)
    {
        if (mode.Imag == 0)
        {
            RealJet(mode.Real, mode.Power, t, out value, out slope, out curve);
            return;
        }

        OscJet(mode.Real, mode.Imag, mode.Sine, t, out value, out slope, out curve);
    }

    private static void RealJet(double root, int power, double t, out double value, out double slope, out double curve)
    {
        var exp = Math.Exp(root * t);
        var powerValue = Math.Pow(t, power);
        var first = power == 0 ? 0 : power * Math.Pow(t, power - 1);
        var second = power < 2 ? 0 : power * (power - 1) * Math.Pow(t, power - 2);
        value = powerValue * exp;
        slope = (first + root * powerValue) * exp;
        curve = (second + 2 * root * first + root * root * powerValue) * exp;
    }

    private static void OscJet(double alpha, double beta, bool sine, double t, out double value, out double slope, out double curve)
    {
        var exp = Math.Exp(alpha * t);
        var sn = Math.Sin(beta * t);
        var cs = Math.Cos(beta * t);
        if (!sine)
        {
            value = exp * cs;
            slope = exp * (alpha * cs - beta * sn);
            curve = exp * ((alpha * alpha - beta * beta) * cs - 2 * alpha * beta * sn);
            return;
        }

        value = exp * sn;
        slope = exp * (alpha * sn + beta * cs);
        curve = exp * ((alpha * alpha - beta * beta) * sn + 2 * alpha * beta * cs);
    }

    private static E ModeExpr((double Real, double Imag, int Power, bool Sine) mode)
    {
        if (mode.Imag == 0)
        {
            var exp = Math.Abs(mode.Real) < 1e-9 ? Num(1) : Call("exp", RateAngle(mode.Real));
            return Carrier(mode.Power, exp);
        }

        var wave = Call(mode.Sine ? "sin" : "cos", Angle(mode.Imag));
        var body = Math.Abs(mode.Real) < 1e-9 ? wave : Bin(K.Mul, Call("exp", RateAngle(mode.Real)), wave);
        return Carrier(mode.Power, body);
    }

    /// <summary>
    /// Two first-order linear equations with constant coefficients in t.
    /// Each right-hand side is an expression in t that the single-equation solver accepts.
    /// </summary>
    /// <param name="first">First equation text.</param>
    /// <param name="second">Second equation text.</param>
    /// <param name="conditions">Initial conditions for the two unknowns.</param>
    /// <param name="firstName">Name of the first unknown when the system is solved.</param>
    /// <param name="secondName">Name of the second unknown when the system is solved.</param>
    /// <param name="firstSolution">Solution text of the first unknown.</param>
    /// <param name="secondSolution">Solution text of the second unknown.</param>
    /// <returns>True when the system matches the supported form and a solution is produced.</returns>
    public static bool TryFirstOrderSystem(string first, string second, IReadOnlyList<string> conditions, out string firstName, out string secondName, out string firstSolution, out string secondSolution)
    {
        firstName = "";
        secondName = "";
        firstSolution = "";
        secondSolution = "";
        var left = ZeroForm(first);
        var right = ZeroForm(second);
        var names = new HashSet<string>(StringComparer.Ordinal);
        Collect(left, names);
        Collect(right, names);
        var derivatives = new List<string>();
        foreach (var name in names)
        {
            if (name.Length >= 3 && name[0] == 'D' && char.IsDigit(name[1]))
                return false;
            if (name.Length == 2 && name[0] == 'D' && char.IsLetter(name[1]) && name[1] != 't')
                derivatives.Add(name);
        }

        if (derivatives.Count != 2)
            return false;
        derivatives.Sort(StringComparer.Ordinal);
        var xName = derivatives[0][1].ToString();
        var yName = derivatives[1][1].ToString();
        var dx = derivatives[0];
        var dy = derivatives[1];
        if (!TrySystemRow(left, dx, dy, xName, yName, out var cDx1, out var cDy1, out var ax1, out var ay1, out var rest1)
            || !TrySystemRow(right, dx, dy, xName, yName, out var cDx2, out var cDy2, out var ax2, out var ay2, out var rest2))
            return false;
        var det = cDx1 * cDy2 - cDy1 * cDx2;
        if (Math.Abs(det) < 1e-12)
            throw new InvalidOperationException("dsolve could not separate the two first-order equations.");
        var alpha = (-ax1 * cDy2 + ax2 * cDy1) / det;
        var beta = (-ay1 * cDy2 + ay2 * cDy1) / det;
        var gamma = (-cDx1 * ax2 + cDx2 * ax1) / det;
        var delta = (-cDx1 * ay2 + cDx2 * ay1) / det;
        var forceX = CombineRest(-cDy2 / det, rest1, cDy1 / det, rest2);
        var forceY = CombineRest(cDx2 / det, rest1, -cDx1 / det, rest2);
        double at = 0, x0 = 0, y0 = 0;
        var haveX = false;
        var haveY = false;
        double? shared = null;
        foreach (var condition in conditions)
        {
            if (!TryCondition(condition, out var symbol, out var where, out var value))
                throw new InvalidOperationException("dsolve could not read the initial condition '" + condition + "'.");
            if (shared is double seen && Math.Abs(seen - where) > 1e-12)
                throw new InvalidOperationException("dsolve system conditions must use the same t.");
            shared = where;
            at = where;
            if (symbol == xName)
            {
                x0 = value;
                haveX = true;
            }
            else if (symbol == yName)
            {
                y0 = value;
                haveY = true;
            }
            else
                throw new InvalidOperationException("dsolve system conditions must constrain " + xName + " or " + yName + ".");
        }

        if (haveX != haveY)
            throw new InvalidOperationException("dsolve needs both initial values for a first-order system.");
        if (Math.Abs(beta) < 1e-12 && Math.Abs(gamma) < 1e-12)
        {
            firstSolution = SolveDriven(xName, alpha, forceX, at, haveX, x0);
            secondSolution = SolveDriven(yName, delta, forceY, at, haveY, y0);
        }
        else if (Math.Abs(beta) >= 1e-12)
        {
            firstSolution = SolveReduced(xName, alpha, beta, gamma, delta, forceX, forceY, at, haveX, x0, y0);
            secondSolution = RecoverPartner(firstSolution, xName, alpha, beta, forceX);
        }
        else
        {
            secondSolution = SolveReduced(yName, delta, gamma, beta, alpha, forceY, forceX, at, haveY, y0, x0);
            firstSolution = RecoverPartner(secondSolution, yName, delta, gamma, forceY);
        }

        firstName = xName;
        secondName = yName;
        return true;
    }

    private static bool TrySystemRow(E node, string dx, string dy, string x, string y, out double cDx, out double cDy, out double ax, out double ay, out E rest)
    {
        var cx = Rewrite(Differentiate(node, dx));
        var cy = Rewrite(Differentiate(node, dy));
        var vx = Rewrite(Differentiate(node, x));
        var vy = Rewrite(Differentiate(node, y));
        if (cx.Kind != K.Num || cy.Kind != K.Num || vx.Kind != K.Num || vy.Kind != K.Num)
            throw new InvalidOperationException("dsolve systems need constant coefficients.");
        cDx = (double)cx.N / cx.D;
        cDy = (double)cy.N / cy.D;
        ax = (double)vx.N / vx.D;
        ay = (double)vy.N / vy.D;
        rest = Rewrite(Bin(K.Add,
            Bin(K.Add, Bin(K.Add, node, Neg(Bin(K.Mul, cx, Name(dx)))), Neg(Bin(K.Mul, cy, Name(dy)))),
            Bin(K.Add, Neg(Bin(K.Mul, vx, Name(x))), Neg(Bin(K.Mul, vy, Name(y))))));
        return !Mentions(rest, dx) && !Mentions(rest, dy) && !Mentions(rest, x) && !Mentions(rest, y);
    }

    private static E CombineRest(double leftScale, E left, double rightScale, E right)
        => Rewrite(Bin(K.Add, Scaled(leftScale, left), Scaled(rightScale, right)));

    private static string SolveDriven(string name, double rate, E force, double at, bool have, double value)
    {
        var equation = Bin(K.Add, Name("D" + name), Neg(Scaled(rate, Name(name))));
        equation = Bin(K.Add, equation, Neg(force));
        var text = Print(Rewrite(equation), 0) + " = 0";
        var applied = have
            ? new[] { name + "(" + FormatPlain(at) + ") = " + FormatPlain(value) }
            : Array.Empty<string>();
        return DSolve(text, applied);
    }

    private static string SolveReduced(string primary, double self, double coupling, double back, double partnerRate, E force, E partnerForce, double at, bool have, double primary0, double partner0)
    {
        var slope = Rewrite(Differentiate(force, "t"));
        var h = Rewrite(Bin(K.Add, slope, Bin(K.Add, Scaled(-partnerRate, force), Scaled(coupling, partnerForce))));
        var equation = Name("D2" + primary);
        equation = Bin(K.Add, equation, Scaled(-(self + partnerRate), Name("D" + primary)));
        equation = Bin(K.Add, equation, Scaled(self * partnerRate - coupling * back, Name(primary)));
        equation = Bin(K.Add, equation, Neg(h));
        var text = Print(Rewrite(equation), 0) + " = 0";
        if (!have)
            return DSolve(text, Array.Empty<string>());
        if (!TryAt(force, at, out var forceAt))
            throw new InvalidOperationException("dsolve could not evaluate the system forcing at the initial time.");
        var initialSlope = self * primary0 + coupling * partner0 + forceAt;
        return DSolve(text, [primary + "(" + FormatPlain(at) + ") = " + FormatPlain(primary0), "D" + primary + "(" + FormatPlain(at) + ") = " + FormatPlain(initialSlope)]);
    }

    private static string RecoverPartner(string solution, string primary, double self, double coupling, E force)
    {
        var value = Parse(solution);
        var deriv = Rewrite(Differentiate(value, "t"));
        var body = Bin(K.Add, Bin(K.Add, deriv, Neg(Scaled(self, value))), Neg(force));
        return Print(CancelNumeric(Bin(K.Div, body, Literal(coupling))), 0);
    }

    private static E CancelNumeric(E e)
    {
        e = Rewrite(e);
        if (e.Kind == K.Div && e.Right is { Kind: K.Num } denominator && denominator.N != 0)
            e = Absorb(e.Left!, Num(denominator.D, denominator.N));
        return Rewrite(PullScale(e));
    }

    private static E PullScale(E e)
    {
        if (e.Kind == K.Mul && e.Left is { Kind: K.Num } coef && e.Right is { Kind: K.Mul, Left.Kind: K.Num } inner)
            return PullScale(Bin(K.Mul, Num(coef.N * inner.Left!.N, coef.D * inner.Left.D), inner.Right!));
        if (e.Kind == K.Neg)
            return Neg(PullScale(e.Left!));
        if (e.Kind == K.Add)
            return Bin(K.Add, PullScale(e.Left!), PullScale(e.Right!));
        return e;
    }

    private static E Absorb(E e, E scale)
    {
        if (scale.Kind == K.Num && IsOne(scale))
            return e;
        if (e.Kind == K.Num && scale.Kind == K.Num)
            return Num(e.N * scale.N, e.D * scale.D);
        if (e.Kind == K.Mul && e.Left is { Kind: K.Num } coef && scale.Kind == K.Num)
            return Absorb(e.Right!, Num(coef.N * scale.N, coef.D * scale.D));
        if (e.Kind == K.Neg)
            return Neg(Absorb(e.Left!, scale));
        return Bin(K.Mul, scale, e);
    }

    private static string FormatPlain(double value)
        => value.ToString("G15", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Three first-order linear equations with constant coefficients in t.
    /// Each equation defines one derivative. A coupled triple is reduced to one equation of order at most 3.
    /// </summary>
    /// <param name="first">First equation text.</param>
    /// <param name="second">Second equation text.</param>
    /// <param name="third">Third equation text.</param>
    /// <param name="conditions">Initial conditions for the three unknowns.</param>
    /// <param name="name0">Name of the first unknown when the system is solved.</param>
    /// <param name="name1">Name of the second unknown when the system is solved.</param>
    /// <param name="name2">Name of the third unknown when the system is solved.</param>
    /// <param name="solution0">Solution text of the first unknown.</param>
    /// <param name="solution1">Solution text of the second unknown.</param>
    /// <param name="solution2">Solution text of the third unknown.</param>
    /// <returns>True when the system matches the supported form and a solution is produced.</returns>
    public static bool TryFirstOrderTriple(
        string first, string second, string third, IReadOnlyList<string> conditions,
        out string name0, out string name1, out string name2,
        out string solution0, out string solution1, out string solution2)
    {
        name0 = name1 = name2 = "";
        solution0 = solution1 = solution2 = "";
        var nodes = new[] { ZeroForm(first), ZeroForm(second), ZeroForm(third) };
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in nodes)
            Collect(node, seen);
        var derivatives = new List<string>();
        foreach (var name in seen)
        {
            if (name.Length >= 3 && name[0] == 'D' && char.IsDigit(name[1]))
                return false;
            if (name.Length == 2 && name[0] == 'D' && char.IsLetter(name[1]) && name[1] != 't')
                derivatives.Add(name);
        }

        if (derivatives.Count != 3)
            return false;
        derivatives.Sort(StringComparer.Ordinal);
        var names = new string[3];
        for (var i = 0; i < 3; i++)
            names[i] = derivatives[i][1].ToString();
        var dCoef = new double[3, 3];
        var vCoef = new double[3, 3];
        var rest = new E[3];
        for (var eq = 0; eq < 3; eq++)
        {
            for (var k = 0; k < 3; k++)
            {
                var derivativeCoef = Rewrite(Differentiate(nodes[eq], derivatives[k]));
                var valueCoef = Rewrite(Differentiate(nodes[eq], names[k]));
                if (derivativeCoef.Kind != K.Num || valueCoef.Kind != K.Num)
                    throw new InvalidOperationException("dsolve systems need constant coefficients.");
                dCoef[eq, k] = (double)derivativeCoef.N / derivativeCoef.D;
                vCoef[eq, k] = (double)valueCoef.N / valueCoef.D;
            }

            var leftover = nodes[eq];
            for (var k = 0; k < 3; k++)
            {
                leftover = Bin(K.Add, leftover, Neg(Scaled(dCoef[eq, k], Name(derivatives[k]))));
                leftover = Bin(K.Add, leftover, Neg(Scaled(vCoef[eq, k], Name(names[k]))));
            }

            leftover = Rewrite(leftover);
            for (var k = 0; k < 3; k++)
            {
                if (Mentions(leftover, derivatives[k]) || Mentions(leftover, names[k]))
                    return false;
            }

            rest[eq] = leftover;
        }

        var owner = new int[3];
        Array.Fill(owner, -1);
        for (var eq = 0; eq < 3; eq++)
        {
            var hit = -1;
            for (var k = 0; k < 3; k++)
            {
                if (Math.Abs(dCoef[eq, k]) < 1e-12)
                    continue;
                if (hit >= 0 || owner[k] >= 0)
                    throw new InvalidOperationException("dsolve needs each first-order equation to define one derivative.");
                hit = k;
                owner[k] = eq;
            }

            if (hit < 0)
                throw new InvalidOperationException("dsolve needs each first-order equation to define one derivative.");
        }

        var matrix = new double[3, 3];
        var forces = new E[3];
        for (var k = 0; k < 3; k++)
        {
            var eq = owner[k];
            var scale = -1.0 / dCoef[eq, k];
            for (var j = 0; j < 3; j++)
            {
                var entry = scale * vCoef[eq, j];
                matrix[k, j] = Math.Abs(entry) < 1e-12 ? 0 : entry;
            }

            forces[k] = Rewrite(Scaled(scale, rest[eq]));
        }

        double at = 0;
        var initial = new double[3];
        var given = new bool[3];
        double? shared = null;
        foreach (var condition in conditions)
        {
            if (!TryCondition(condition, out var symbol, out var where, out var value))
                throw new InvalidOperationException("dsolve could not read the initial condition '" + condition + "'.");
            if (shared is double seenAt && Math.Abs(seenAt - where) > 1e-12)
                throw new InvalidOperationException("dsolve system conditions must use the same t.");
            shared = where;
            at = where;
            var matched = false;
            for (var k = 0; k < 3; k++)
            {
                if (symbol != names[k])
                    continue;
                initial[k] = value;
                given[k] = true;
                matched = true;
            }

            if (!matched)
                throw new InvalidOperationException("dsolve system conditions must constrain " + names[0] + ", " + names[1] + ", or " + names[2] + ".");
        }

        var have = given[0] || given[1] || given[2];
        if (have && !(given[0] && given[1] && given[2]))
            throw new InvalidOperationException("dsolve needs all three initial values for a first-order system.");
        var solutions = new[] { "", "", "" };
        var coupled = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            var alone = true;
            for (var j = 0; j < 3; j++)
            {
                if (i != j && (Math.Abs(matrix[i, j]) > 1e-12 || Math.Abs(matrix[j, i]) > 1e-12))
                    alone = false;
            }

            if (alone)
                solutions[i] = SolveDriven(names[i], matrix[i, i], forces[i], at, have, initial[i]);
            else
                coupled.Add(i);
        }

        if (coupled.Count == 2)
        {
            var pair = new List<string>();
            if (have)
            {
                pair.Add(names[coupled[0]] + "(" + FormatPlain(at) + ") = " + FormatPlain(initial[coupled[0]]));
                pair.Add(names[coupled[1]] + "(" + FormatPlain(at) + ") = " + FormatPlain(initial[coupled[1]]));
            }

            if (!TryFirstOrderSystem(NormalEquation(coupled[0]), NormalEquation(coupled[1]), pair, out var leftName, out var rightName, out var leftSolution, out var rightSolution))
                throw new InvalidOperationException("dsolve could not separate the three first-order equations.");
            solutions[NameIndex(leftName)] = leftSolution;
            solutions[NameIndex(rightName)] = rightSolution;
        }
        else if (coupled.Count == 3 && !TryReduceTriple(names, matrix, forces, at, have, initial, solutions))
            throw new InvalidOperationException("dsolve could not separate the three first-order equations.");
        else if (coupled.Count is not 0 and not 2 and not 3)
            throw new InvalidOperationException("dsolve could not separate the three first-order equations.");

        name0 = names[0];
        name1 = names[1];
        name2 = names[2];
        solution0 = solutions[0];
        solution1 = solutions[1];
        solution2 = solutions[2];
        return true;

        string NormalEquation(int index)
        {
            var equation = Name("D" + names[index]);
            for (var j = 0; j < 3; j++)
                equation = Bin(K.Add, equation, Neg(Scaled(matrix[index, j], Name(names[j]))));
            equation = Bin(K.Add, equation, Neg(forces[index]));
            return Print(Rewrite(equation), 0) + " = 0";
        }

        int NameIndex(string name)
        {
            for (var i = 0; i < 3; i++)
            {
                if (names[i] == name)
                    return i;
            }

            throw new InvalidOperationException("dsolve could not separate the three first-order equations.");
        }
    }

    private static bool TryReduceTriple(string[] names, double[,] matrix, E[] forces, double at, bool have, double[] initial, string[] solutions)
    {
        for (var primary = 0; primary < 3; primary++)
        {
            var coef = new double[4, 3];
            var jetForce = new E[4];
            coef[0, primary] = 1;
            jetForce[0] = Num(0);
            for (var k = 0; k < 3; k++)
            {
                var next = new double[3];
                var carry = Rewrite(Differentiate(jetForce[k], "t"));
                for (var i = 0; i < 3; i++)
                {
                    if (Math.Abs(coef[k, i]) < 1e-12)
                        continue;
                    for (var j = 0; j < 3; j++)
                        next[j] += coef[k, i] * matrix[i, j];
                    carry = Rewrite(Bin(K.Add, carry, Scaled(coef[k, i], forces[i])));
                }

                for (var j = 0; j < 3; j++)
                    coef[k + 1, j] = Math.Abs(next[j]) < 1e-10 ? 0 : next[j];
                jetForce[k + 1] = carry;
            }

            if (!TryHighestRelation(coef, out var lambda, out var order))
                continue;
            E equation = Num(0);
            for (var k = 0; k <= order; k++)
            {
                if (Math.Abs(lambda[k]) < 1e-8)
                    continue;
                var symbol = k == 0 ? names[primary] : k == 1 ? "D" + names[primary] : "D" + k + names[primary];
                equation = Bin(K.Add, equation, Scaled(lambda[k], Name(symbol)));
            }

            E combined = Num(0);
            for (var k = 1; k <= order; k++)
            {
                if (Math.Abs(lambda[k]) < 1e-8)
                    continue;
                combined = Bin(K.Add, combined, Scaled(lambda[k], jetForce[k]));
            }

            var text = Print(Rewrite(Bin(K.Add, equation, Neg(combined))), 0) + " = 0";
            var conds = new List<string>();
            if (have)
            {
                for (var k = 0; k < order; k++)
                {
                    var atValue = 0.0;
                    for (var j = 0; j < 3; j++)
                        atValue += coef[k, j] * initial[j];
                    if (!TryAt(jetForce[k], at, out var forceAt))
                        throw new InvalidOperationException("dsolve could not evaluate the system forcing at the initial time.");
                    atValue += forceAt;
                    var symbol = k == 0 ? names[primary] : k == 1 ? "D" + names[primary] : "D" + k + names[primary];
                    conds.Add(symbol + "(" + FormatPlain(at) + ") = " + FormatPlain(atValue));
                }
            }

            try
            {
                var solved = DSolve(text, conds);
                if (TryRecoverPartners(primary, coef, jetForce, solved, names, solutions))
                    return true;
            }
            catch (InvalidOperationException)
            {
            }
        }

        return false;
    }

    private static bool TryHighestRelation(double[,] coef, out double[] lambda, out int order)
    {
        lambda = new double[4];
        order = 0;
        var rows = new double[3, 4];
        for (var jet = 0; jet < 4; jet++)
        {
            for (var variable = 0; variable < 3; variable++)
                rows[variable, jet] = coef[jet, variable];
        }

        var pivotCol = new int[3];
        Array.Fill(pivotCol, -1);
        var row = 0;
        for (var col = 0; col < 4 && row < 3; col++)
        {
            var pivot = row;
            var best = Math.Abs(rows[row, col]);
            for (var i = row + 1; i < 3; i++)
            {
                var value = Math.Abs(rows[i, col]);
                if (value <= best)
                    continue;
                best = value;
                pivot = i;
            }

            if (best < 1e-10)
                continue;
            if (pivot != row)
            {
                for (var k = col; k < 4; k++)
                    (rows[row, k], rows[pivot, k]) = (rows[pivot, k], rows[row, k]);
            }

            var diag = rows[row, col];
            for (var k = col; k < 4; k++)
                rows[row, k] /= diag;
            for (var i = 0; i < 3; i++)
            {
                if (i == row || Math.Abs(rows[i, col]) < 1e-14)
                    continue;
                var factor = rows[i, col];
                for (var k = col; k < 4; k++)
                    rows[i, k] -= factor * rows[row, k];
            }

            pivotCol[row] = col;
            row++;
        }

        var isPivot = new bool[4];
        for (var i = 0; i < row; i++)
        {
            if (pivotCol[i] >= 0)
                isPivot[pivotCol[i]] = true;
        }

        double[]? chosen = null;
        var chosenOrder = -1;
        for (var free = 0; free < 4; free++)
        {
            if (isPivot[free])
                continue;
            var candidate = new double[4];
            candidate[free] = 1;
            for (var i = row - 1; i >= 0; i--)
            {
                var column = pivotCol[i];
                if (column < 0)
                    continue;
                var sum = 0.0;
                for (var k = column + 1; k < 4; k++)
                    sum += rows[i, k] * candidate[k];
                candidate[column] = -sum;
            }

            var high = -1;
            for (var k = 3; k >= 0; k--)
            {
                if (Math.Abs(candidate[k]) > 1e-8)
                {
                    high = k;
                    break;
                }
            }

            if (high <= chosenOrder)
                continue;
            chosenOrder = high;
            chosen = candidate;
        }

        if (chosen is null || chosenOrder <= 0)
            return false;
        var scale = chosen[chosenOrder];
        for (var k = 0; k < 4; k++)
            lambda[k] = Math.Abs(chosen[k] / scale) < 1e-8 ? 0 : chosen[k] / scale;
        order = chosenOrder;
        return true;
    }

    private static bool TryRecoverPartners(int primary, double[,] coef, E[] jetForce, string solution, string[] names, string[] solutions)
    {
        var parsed = Parse(solution);
        var deriv = new E[4];
        deriv[0] = parsed;
        for (var k = 1; k < 4; k++)
            deriv[k] = Rewrite(Differentiate(deriv[k - 1], "t"));
        var others = new int[2];
        var count = 0;
        for (var j = 0; j < 3; j++)
        {
            if (j != primary)
                others[count++] = j;
        }

        var best = 0.0;
        var r1 = 1;
        var r2 = 2;
        for (var i = 1; i <= 3; i++)
        {
            for (var j = i + 1; j <= 3; j++)
            {
                var det = coef[i, others[0]] * coef[j, others[1]] - coef[i, others[1]] * coef[j, others[0]];
                if (Math.Abs(det) <= Math.Abs(best))
                    continue;
                best = det;
                r1 = i;
                r2 = j;
            }
        }

        if (Math.Abs(best) < 1e-8)
            return false;
        var row1 = PartnerRow(r1);
        var row2 = PartnerRow(r2);
        var o1 = others[0];
        var o2 = others[1];
        solutions[primary] = solution;
        solutions[o1] = Print(CancelNumeric(Bin(K.Div, Bin(K.Add, Scaled(coef[r2, o2], row1), Neg(Scaled(coef[r1, o2], row2))), Literal(best))), 0);
        solutions[o2] = Print(CancelNumeric(Bin(K.Div, Bin(K.Add, Scaled(coef[r1, o1], row2), Neg(Scaled(coef[r2, o1], row1))), Literal(best))), 0);
        return true;

        E PartnerRow(int index) => Rewrite(Bin(K.Add, Bin(K.Add, deriv[index], Neg(Scaled(coef[index, primary], parsed))), Neg(jetForce[index])));
    }

    private static bool TryEuler(E second, E first, E restoring, E rest, double at, bool haveY, double y0, bool haveDy, double dy0, out E solution)
    {
        solution = Num(0);
        if (!TryTPower(second, 2, out var lead) || !TryTPower(first, 1, out var middle) || !TryRational(restoring, out var constantN, out var constantD))
            return false;
        if (!TryEulerSeries(rest, lead, out var series, out var harmonics))
            return false;
        if (!(at > 0))
            throw new InvalidOperationException("dsolve Cauchy-Euler conditions must be at a positive t.");
        if (!(haveY && haveDy))
            throw new InvalidOperationException("dsolve Cauchy-Euler needs both y and Dy.");
        var a = middle / lead;
        var b = (double)constantN / constantD / lead;
        var particular = Num(0);
        foreach (var (forcePower, forceRhs) in series)
        {
            if (Math.Abs(forceRhs) <= 1e-14)
                continue;
            var characteristic = forcePower * (forcePower - 1) + a * forcePower + b;
            var characteristicSlope = 2 * forcePower + a - 1;
            double amplitude;
            int logs;
            if (Math.Abs(characteristic) > 1e-8)
            {
                amplitude = forceRhs / characteristic;
                logs = 0;
            }
            else if (Math.Abs(characteristicSlope) > 1e-8)
            {
                amplitude = forceRhs / characteristicSlope;
                logs = 1;
            }
            else
            {
                amplitude = forceRhs / 2;
                logs = 2;
            }

            particular = Bin(K.Add, particular, EulerTerm(amplitude, forcePower, logs));
            y0 -= EulerValue(at, amplitude, forcePower, logs);
            dy0 -= EulerSlope(at, amplitude, forcePower, logs);
        }

        foreach (var harmonic in harmonics)
        {
            if (Math.Abs(harmonic.Sine) <= 1e-14 && Math.Abs(harmonic.Cosine) <= 1e-14)
                continue;
            var shift = a - 1;
            var level = b - harmonic.Frequency * harmonic.Frequency;
            var coupling = shift * harmonic.Frequency;
            var resonance = level * level + coupling * coupling;
            double sine;
            double cosine;
            var trigLogs = 0;
            if (resonance > 1e-10)
            {
                sine = (level * harmonic.Sine + coupling * harmonic.Cosine) / resonance;
                cosine = (level * harmonic.Cosine - coupling * harmonic.Sine) / resonance;
            }
            else
            {
                sine = harmonic.Cosine / (2 * harmonic.Frequency);
                cosine = -harmonic.Sine / (2 * harmonic.Frequency);
                trigLogs = 1;
            }

            particular = Bin(K.Add, particular, LogOscillator(sine, cosine, trigLogs, harmonic.Frequency));
            y0 -= LogValue(at, sine, cosine, trigLogs, harmonic.Frequency);
            dy0 -= LogSlope(at, sine, cosine, trigLogs, harmonic.Frequency);
        }

        particular = Rewrite(particular);

        var disc = (a - 1) * (a - 1) - 4 * b;
        if (Math.Abs(disc) <= 1e-9)
        {
            var root = (1 - a) / 2;
            var pow = Math.Pow(at, root);
            var log = Math.Log(at);
            var slope = root * Math.Pow(at, root - 1);
            var slopeLog = slope * log + Math.Pow(at, root - 1);
            var repeated = pow * slopeLog - pow * log * slope;
            if (Math.Abs(repeated) < 1e-12)
                return false;
            var repeat1 = (y0 * slopeLog - dy0 * pow * log) / repeated;
            var repeat2 = (dy0 * pow - y0 * slope) / repeated;
            var bracket = Bin(K.Add, Literal(repeat1), Bin(K.Mul, Literal(repeat2), Call("log", Name("t"))));
            solution = WithForce(Bin(K.Mul, bracket, TimePower(root)), particular);
            return true;
        }

        if (disc < 0)
        {
            var alpha = (1 - a) / 2;
            var beta = Math.Sqrt(-disc) / 2;
            var log = Math.Log(at);
            var y1 = Math.Pow(at, alpha) * Math.Cos(beta * log);
            var y2 = Math.Pow(at, alpha) * Math.Sin(beta * log);
            var d1 = alpha * Math.Pow(at, alpha - 1) * Math.Cos(beta * log) - Math.Pow(at, alpha) * beta / at * Math.Sin(beta * log);
            var d2 = alpha * Math.Pow(at, alpha - 1) * Math.Sin(beta * log) + Math.Pow(at, alpha) * beta / at * Math.Cos(beta * log);
            var complex = y1 * d2 - y2 * d1;
            if (Math.Abs(complex) < 1e-12)
                return false;
            var osc1 = (y0 * d2 - dy0 * y2) / complex;
            var osc2 = (dy0 * y1 - y0 * d1) / complex;
            var angle = Bin(K.Mul, Literal(beta), Call("log", Name("t")));
            var osc = Bin(K.Add, Bin(K.Mul, Literal(osc1), Call("cos", angle)), Bin(K.Mul, Literal(osc2), Call("sin", angle)));
            solution = WithForce(Bin(K.Mul, TimePower(alpha), osc), particular);
            return true;
        }

        var root1 = (1 - a + Math.Sqrt(disc)) / 2;
        var root2 = (1 - a - Math.Sqrt(disc)) / 2;
        var scale = Math.Pow(at, root1);
        var other = Math.Pow(at, root2);
        var slope1 = root1 * Math.Pow(at, root1 - 1);
        var slope2 = root2 * Math.Pow(at, root2 - 1);
        var det = scale * slope2 - other * slope1;
        if (Math.Abs(det) < 1e-12)
            return false;
        var c1 = (y0 * slope2 - dy0 * other) / det;
        var c2 = (dy0 * scale - y0 * slope1) / det;
        solution = WithForce(Bin(K.Add, Scaled(c1, TimePower(root1)), Scaled(c2, TimePower(root2))), particular);
        return true;
    }

    private static bool TryEulerSeries(E rest, double lead, out List<(int Power, double Rhs)> series, out List<(int Frequency, double Sine, double Cosine)> harmonics)
    {
        series = [];
        harmonics = [];
        if (Math.Abs(lead) < 1e-14)
            return false;
        if (IsZero(rest))
            return true;
        var pieces = new List<E>();
        CollectAdd(rest, pieces, 1);
        foreach (var piece in pieces)
        {
            if (IsZero(piece))
                continue;
            if (TryNumber(piece, out var number))
            {
                series.Add((0, -number / lead));
                continue;
            }

            var matched = false;
            for (var k = -2; k <= 6; k++)
            {
                if (k == 0 || !TryTPower(piece, k, out var coef))
                    continue;
                series.Add((k, -coef / lead));
                matched = true;
                break;
            }

            if (matched)
                continue;
            if (!TryLogHarmonic(piece, out var frequency, out var sinCoef, out var cosCoef))
                return false;
            AddHarmonic(harmonics, frequency, -sinCoef / lead, -cosCoef / lead);
        }

        return true;
    }

    private static void AddHarmonic(List<(int Frequency, double Sine, double Cosine)> terms, int frequency, double sine, double cosine)
    {
        for (var i = 0; i < terms.Count; i++)
        {
            if (terms[i].Frequency != frequency)
                continue;
            terms[i] = (frequency, terms[i].Sine + sine, terms[i].Cosine + cosine);
            return;
        }

        terms.Add((frequency, sine, cosine));
    }

    private static bool TryLogHarmonic(E e, out int frequency, out double sinCoef, out double cosCoef)
    {
        frequency = 0;
        sinCoef = 0;
        cosCoef = 0;
        var sine = 0.0;
        var cosine = 0.0;
        var wave = 0.0;
        var matched = Match(e, 1);
        if (!matched || wave < 0)
        {
            if (matched && wave < 0)
            {
                wave = -wave;
                sine = -sine;
            }
            else if (!matched)
                return false;
        }

        if (wave < 1 || wave > 4 || Math.Abs(wave - Math.Round(wave)) > 1e-9)
            return false;
        frequency = (int)Math.Round(wave);
        sinCoef = sine;
        cosCoef = cosine;
        return true;

        bool Match(E node, double scale)
        {
            if (node.Kind == K.Neg)
                return Match(node.Left!, -scale);
            if (node.Kind == K.Mul && TryNumber(node.Left!, out var left))
                return Match(node.Right!, scale * left);
            if (node.Kind == K.Mul && TryNumber(node.Right!, out var right))
                return Match(node.Left!, scale * right);
            if (node.Kind != K.Call || node.Args.Length != 1 || node.Text is not ("sin" or "cos") || !TryLogFrequency(node.Args[0], out var found))
                return false;
            wave = found;
            if (node.Text == "sin")
                sine = scale;
            else
                cosine = scale;
            return true;
        }
    }

    private static bool TryLogFrequency(E e, out double frequency)
    {
        frequency = 0;
        if (IsLogT(e))
        {
            frequency = 1;
            return true;
        }

        if (e.Kind == K.Neg && TryLogFrequency(e.Left!, out frequency))
        {
            frequency = -frequency;
            return true;
        }

        if (e.Kind == K.Mul && TryNumber(e.Left!, out frequency) && IsLogT(e.Right!))
            return Math.Abs(frequency) > 1e-9;
        if (e.Kind == K.Mul && TryNumber(e.Right!, out frequency) && IsLogT(e.Left!))
            return Math.Abs(frequency) > 1e-9;
        return false;
    }

    private static bool IsLogT(E e)
        => e.Kind == K.Call && e.Text == "log" && e.Args.Length == 1 && e.Args[0].Kind == K.Name && e.Args[0].Text == "t";

    private static E LogOscillator(double sine, double cosine, int logs, int frequency)
    {
        var angle = LogAngle(frequency);
        var wave = Bin(K.Add, Scaled(sine, Call("sin", angle)), Scaled(cosine, Call("cos", angle)));
        return logs == 0 ? wave : Bin(K.Mul, wave, Call("log", Name("t")));
    }

    private static E LogAngle(int frequency)
        => frequency == 1 ? Call("log", Name("t")) : Bin(K.Mul, Num(frequency), Call("log", Name("t")));

    private static double LogValue(double t, double sine, double cosine, int logs, int frequency)
    {
        var angle = frequency * Math.Log(t);
        var wave = sine * Math.Sin(angle) + cosine * Math.Cos(angle);
        return logs == 0 ? wave : wave * Math.Log(t);
    }

    private static double LogSlope(double t, double sine, double cosine, int logs, int frequency)
    {
        var log = Math.Log(t);
        var angle = frequency * log;
        var wave = sine * Math.Sin(angle) + cosine * Math.Cos(angle);
        var slope = frequency * (sine * Math.Cos(angle) - cosine * Math.Sin(angle));
        var along = logs == 0 ? slope : wave + log * slope;
        return along / t;
    }

    private static E EulerTerm(double amplitude, int power, int logs)
    {
        E term = Scaled(amplitude, TimePower(power));
        for (var i = 0; i < logs; i++)
            term = Bin(K.Mul, term, Call("log", Name("t")));
        return term;
    }

    private static double EulerValue(double t, double amplitude, int power, int logs)
    {
        var value = amplitude * Math.Pow(t, power);
        var log = Math.Log(t);
        for (var i = 0; i < logs; i++)
            value *= log;
        return value;
    }

    private static double EulerSlope(double t, double amplitude, int power, int logs)
    {
        var log = Math.Log(t);
        var basePower = amplitude * Math.Pow(t, power - 1);
        if (logs == 0)
            return power * basePower;
        if (logs == 1)
            return basePower * (power * log + 1);
        return basePower * (power * log * log + 2 * log);
    }

    private static E WithForce(E homogeneous, E particular)
        => IsZero(particular) ? homogeneous : Bin(K.Add, homogeneous, particular);

    private static bool TryTPower(E e, int power, out double coef)
    {
        coef = 0;
        if (power == 0)
            return TryNumber(e, out coef);
        if (e.Kind == K.Pow && e.Left is { Kind: K.Name, Text: "t" } && e.Right is { Kind: K.Num, N: var n, D: 1 } && n == power)
        {
            coef = 1;
            return true;
        }

        if (e.Kind == K.Neg && TryTPower(e.Left!, power, out coef))
        {
            coef = -coef;
            return true;
        }

        if (e.Kind == K.Mul && TryNumber(e.Left!, out coef) && TryTPower(e.Right!, power, out var inner))
        {
            coef *= inner;
            return true;
        }

        if (e.Kind == K.Mul && TryNumber(e.Right!, out coef) && TryTPower(e.Left!, power, out var swapped))
        {
            coef *= swapped;
            return true;
        }

        if (power == 1 && e.Kind == K.Name && e.Text == "t")
        {
            coef = 1;
            return true;
        }

        return false;
    }

    private static E TimePower(double root)
    {
        if (Math.Abs(root - 1) < 1e-9)
            return Name("t");
        if (Math.Abs(root) < 1e-9)
            return Num(1);
        if (Math.Abs(root + 1) < 1e-9)
            return Bin(K.Div, Num(1), Name("t"));
        return Bin(K.Pow, Name("t"), Literal(root));
    }

    private static bool TryAt(E e, double at, out double value)
    {
        var substituted = Rewrite(ReplaceName(e, "t", Literal(at)));
        return TryNumber(substituted, out value);
    }

    /// <summary>
    /// Two to six equations. Linear unknowns are eliminated until one equation remains,
    /// and that equation uses <see cref="SymbolicAlgebra.Solve"/>.
    /// </summary>
    /// <param name="equations">Equation texts.</param>
    /// <param name="names">Unknown names when the system is solved.</param>
    /// <param name="rows">Solution rows. Each row holds one value per name.</param>
    /// <returns>True when the system matches the supported form and solutions are produced.</returns>
    public static bool TryTriangular(IReadOnlyList<string> equations, out string[] names, out string[][] rows)
    {
        names = [];
        rows = [];
        if (equations.Count is < 2 or > 6)
            return false;
        var pending = new List<E>(equations.Count);
        var symbols = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var equation in equations)
        {
            var zero = ZeroForm(equation);
            pending.Add(zero);
            Collect(zero, symbols);
        }

        symbols.Remove("pi");
        if (symbols.Count != equations.Count)
            return false;
        names = new string[symbols.Count];
        symbols.CopyTo(names);
        var left = new List<string>(names);
        var steps = new List<(string Variable, E Expr)>();
        while (left.Count > 1)
        {
            var found = false;
            for (var i = 0; i < pending.Count && !found; i++)
            {
                foreach (var variable in left.ToArray())
                {
                    if (!TrySolveFor(pending[i], variable, out var expr) || Mentions(expr, variable) || !OnlyThese(expr, left, variable))
                        continue;
                    steps.Add((variable, expr));
                    left.Remove(variable);
                    pending.RemoveAt(i);
                    for (var j = 0; j < pending.Count; j++)
                        pending[j] = Rewrite(ReplaceName(pending[j], variable, expr));
                    found = true;
                    break;
                }
            }

            if (!found)
                return false;
        }

        string[] roots;
        try
        {
            roots = Solve(Print(pending[0], 0), left[0]);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        var solved = new List<string[]>();
        foreach (var root in roots)
        {
            var map = new Dictionary<string, E>(StringComparer.Ordinal) { [left[0]] = Parse(root) };
            var ok = true;
            for (var s = steps.Count - 1; s >= 0; s--)
            {
                var body = steps[s].Expr;
                foreach (var pair in map)
                    body = ReplaceName(body, pair.Key, pair.Value);
                body = Rewrite(body);
                if (!OnlyThese(body, [left[0]], left[0]))
                {
                    ok = false;
                    break;
                }

                map[steps[s].Variable] = body;
            }

            if (!ok || map.Count != names.Length)
                continue;
            var row = new string[names.Length];
            for (var i = 0; i < names.Length; i++)
                row[i] = Print(Rewrite(map[names[i]]), 0);
            solved.Add(row);
        }

        if (solved.Count == 0)
            return false;
        rows = solved.ToArray();
        return true;
    }

    private static bool OnlyThese(E e, List<string> allowed, string excluded)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Collect(e, seen);
        seen.Remove("pi");
        seen.Remove(excluded);
        foreach (var name in seen)
        {
            if (!allowed.Contains(name))
                return false;
        }

        return true;
    }

    private static bool TrySolveFor(E node, string variable, out E value)
    {
        value = Num(0);
        var coefficient = Rewrite(Differentiate(node, variable));
        if (Mentions(coefficient, variable) || IsZero(coefficient))
            return false;
        var rest = Rewrite(Bin(K.Add, node, Neg(Bin(K.Mul, coefficient, Name(variable)))));
        if (Mentions(rest, variable))
            return false;
        if (TryRational(coefficient, out var numerator, out var denominator) && numerator != 0)
            value = Rewrite(Scaled(-(double)denominator / numerator, rest));
        else
            value = Rewrite(Neg(Bin(K.Div, rest, coefficient)));
        return true;
    }

    /// <summary>
    /// Two polynomial equations in two variables, each of total degree at most 3.
    /// The resultant in the second variable is solved numerically, then each root is substituted back.
    /// </summary>
    /// <param name="equations">Two equation texts.</param>
    /// <param name="xName">Name of the first unknown when the system is solved.</param>
    /// <param name="yName">Name of the second unknown when the system is solved.</param>
    /// <param name="xValues">Numerical values of the first unknown, as text.</param>
    /// <param name="yValues">Numerical values of the second unknown, as text, paired with <paramref name="xValues"/>.</param>
    /// <returns>True when the system matches the supported form and solutions are produced.</returns>
    public static bool TryBivariate(IReadOnlyList<string> equations, out string xName, out string yName, out string[] xValues, out string[] yValues)
    {
        xName = yName = "";
        xValues = yValues = [];
        if (equations.Count != 2)
            return false;
        var zeros = new[] { ZeroForm(equations[0]), ZeroForm(equations[1]) };
        var symbols = new SortedSet<string>(StringComparer.Ordinal);
        Collect(zeros[0], symbols);
        Collect(zeros[1], symbols);
        symbols.Remove("pi");
        if (symbols.Count != 2)
            return false;
        var names = new string[2];
        symbols.CopyTo(names);
        xName = names[0];
        yName = names[1];
        if (!TryMonomials(zeros[0], xName, yName, out var first) || !TryMonomials(zeros[1], xName, yName, out var second))
            return false;
        var fx = DegreeIn(first, 0);
        var gx = DegreeIn(second, 0);
        if (fx < 1 && gx < 1)
            return false;
        if (fx < gx)
            (first, second, fx, gx) = (second, first, gx, fx);
        if (fx is < 1 or > 3 || gx > 3 || fx + gx > 6)
            return false;
        var matrix = Sylvester(first, second, fx, gx);
        var resultant = Determinant(matrix);
        var lead = 0;
        for (var i = resultant.Length - 1; i >= 0; i--)
        {
            if (Math.Abs(resultant[i]) > 1e-10)
            {
                lead = i;
                break;
            }
        }

        if (lead < 1)
            return false;
        var monic = new double[lead + 1];
        for (var i = 0; i <= lead; i++)
            monic[i] = resultant[i] / resultant[lead];
        var yRoots = MonicRoots(monic);
        var pairs = new List<(Complex X, Complex Y)>();
        foreach (var yRoot in yRoots)
        {
            var reduced = EvaluateY(first, yRoot);
            var reducedLead = 0;
            for (var i = reduced.Length - 1; i >= 0; i--)
            {
                if (reduced[i].Magnitude > 1e-8)
                {
                    reducedLead = i;
                    break;
                }
            }

            if (reducedLead < 1)
                continue;
            var xMonic = new Complex[reducedLead + 1];
            for (var i = 0; i <= reducedLead; i++)
                xMonic[i] = reduced[i] / reduced[reducedLead];
            foreach (var xRoot in ComplexRoots(xMonic))
            {
                if (Eval2(zeros[0], xName, xRoot, yName, yRoot).Magnitude > 1e-6)
                    continue;
                if (Eval2(zeros[1], xName, xRoot, yName, yRoot).Magnitude > 1e-6)
                    continue;
                var duplicate = false;
                foreach (var pair in pairs)
                {
                    if ((pair.X - xRoot).Magnitude < 1e-6 && (pair.Y - yRoot).Magnitude < 1e-6)
                        duplicate = true;
                }

                if (!duplicate)
                    pairs.Add((xRoot, yRoot));
            }
        }

        if (pairs.Count == 0)
            throw new InvalidOperationException("solve found no bivariate polynomial solution.");
        pairs.Sort((left, right) =>
        {
            var real = left.X.Real.CompareTo(right.X.Real);
            return real != 0 ? real : left.Y.Real.CompareTo(right.Y.Real);
        });
        xValues = new string[pairs.Count];
        yValues = new string[pairs.Count];
        for (var i = 0; i < pairs.Count; i++)
        {
            xValues[i] = FormatRoot(pairs[i].X);
            yValues[i] = FormatRoot(pairs[i].Y);
        }

        return true;
    }

    /// <summary>Multivariate Newton for one to four scalar equations. The start is in sorted variable order.</summary>
    /// <param name="equations">Equation texts. The count must be between 1 and 4.</param>
    /// <param name="start">Starting values in sorted variable order. Null starts from zero.</param>
    /// <returns>Numerical solution in sorted variable order.</returns>
    public static double[] VpaSolve(IReadOnlyList<string> equations, double[]? start)
    {
        if (equations.Count is < 1 or > 4)
            throw new InvalidOperationException("vpasolve accepts one to four equations.");
        var zeros = new E[equations.Count];
        var symbols = new SortedSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < equations.Count; i++)
        {
            zeros[i] = ZeroForm(equations[i]);
            Collect(zeros[i], symbols);
        }

        symbols.Remove("pi");
        if (symbols.Count != equations.Count)
            throw new InvalidOperationException("vpasolve needs one equation for each unknown.");
        var names = new string[symbols.Count];
        symbols.CopyTo(names);
        var x = start is null ? new double[names.Length] : (double[])start.Clone();
        if (x.Length != names.Length)
            throw new InvalidOperationException("vpasolve start must have one value per unknown.");
        var residual = new double[names.Length];
        var matrix = new double[names.Length * names.Length];
        for (var iter = 0; iter < 40; iter++)
        {
            for (var row = 0; row < names.Length; row++)
                residual[row] = EvalNames(zeros[row], names, x);
            var norm = 0.0;
            for (var row = 0; row < residual.Length; row++)
                norm += residual[row] * residual[row];
            if (Math.Sqrt(norm) < 1e-10)
                return x;
            for (var col = 0; col < names.Length; col++)
            {
                var step = 1e-6 * (1 + Math.Abs(x[col]));
                x[col] += step;
                for (var row = 0; row < names.Length; row++)
                    matrix[row * names.Length + col] = (EvalNames(zeros[row], names, x) - residual[row]) / step;
                x[col] -= step;
            }

            for (var row = 0; row < residual.Length; row++)
                residual[row] = -residual[row];
            if (!SymbolicSolve.Solve(matrix, residual, names.Length))
                break;
            for (var i = 0; i < x.Length; i++)
                x[i] += residual[i];
        }

        throw new InvalidOperationException("vpasolve did not converge from the starting value.");
    }

    private static bool TryMonomials(E e, string x, string y, out Dictionary<(int X, int Y), double> coef)
    {
        coef = new Dictionary<(int X, int Y), double>();
        try
        {
            AddMonomial(e, 1, x, y, coef);
            foreach (var pair in coef)
            {
                if (pair.Key.X < 0 || pair.Key.Y < 0 || pair.Key.X + pair.Key.Y > 3)
                    return false;
            }

            return coef.Count > 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static void AddMonomial(E e, double scale, string x, string y, Dictionary<(int X, int Y), double> coef)
    {
        switch (e.Kind)
        {
            case K.Add:
                AddMonomial(e.Left!, scale, x, y, coef);
                AddMonomial(e.Right!, scale, x, y, coef);
                return;
            case K.Neg:
                AddMonomial(e.Left!, -scale, x, y, coef);
                return;
            case K.Num:
                Store(coef, 0, 0, scale * e.N / e.D);
                return;
            case K.Mul when e.Left is { Kind: K.Num }:
                AddMonomial(e.Right!, scale * e.Left.N / e.Left.D, x, y, coef);
                return;
            case K.Mul when TryOneTerm(e.Left!, x, y, out var lx, out var ly, out var lc) && TryOneTerm(e.Right!, x, y, out var rx, out var ry, out var rc):
                Store(coef, lx + rx, ly + ry, scale * lc * rc);
                return;
            default:
                if (!TryOneTerm(e, x, y, out var px, out var py, out var pc))
                    throw new InvalidOperationException("solve bivariate polynomials only.");
                Store(coef, px, py, scale * pc);
                return;
        }
    }

    private static bool TryOneTerm(E e, string x, string y, out int px, out int py, out double coef)
    {
        px = py = 0;
        coef = 1;
        if (e.Kind == K.Num)
        {
            coef = (double)e.N / e.D;
            return true;
        }

        if (e.Kind == K.Name && (e.Text == x || e.Text == y))
        {
            if (e.Text == x)
                px = 1;
            else
                py = 1;
            return true;
        }

        if (e.Kind == K.Pow && e.Left is { Kind: K.Name } && e.Right is { Kind: K.Num, D: 1 } && e.Right.N is >= 0 and <= 3 && (e.Left.Text == x || e.Left.Text == y))
        {
            if (e.Left.Text == x)
                px = (int)e.Right.N;
            else
                py = (int)e.Right.N;
            return true;
        }

        if (e.Kind == K.Mul && e.Left is { Kind: K.Num } && TryOneTerm(e.Right!, x, y, out px, out py, out coef))
        {
            coef *= (double)e.Left.N / e.Left.D;
            return true;
        }

        return false;
    }

    private static void Store(Dictionary<(int X, int Y), double> coef, int x, int y, double value)
    {
        coef.TryGetValue((x, y), out var current);
        coef[(x, y)] = current + value;
    }

    private static int DegreeIn(Dictionary<(int X, int Y), double> coef, int axis)
    {
        var degree = 0;
        foreach (var pair in coef)
        {
            var power = axis == 0 ? pair.Key.X : pair.Key.Y;
            if (Math.Abs(pair.Value) > 1e-12 && power > degree)
                degree = power;
        }

        return degree;
    }

    private static double[][][] Sylvester(Dictionary<(int X, int Y), double> f, Dictionary<(int X, int Y), double> g, int fx, int gx)
    {
        var size = fx + gx;
        var matrix = new double[size][][];
        for (var row = 0; row < size; row++)
        {
            matrix[row] = new double[size][];
            for (var col = 0; col < size; col++)
                matrix[row][col] = [0];
        }

        void Place(Dictionary<(int X, int Y), double> poly, int row, int shift, int degree)
        {
            foreach (var term in poly)
            {
                var col = shift + degree - term.Key.X;
                if (row < 0 || row >= size || col < 0 || col >= size)
                    continue;
                var coef = matrix[row][col];
                var next = new double[Math.Max(coef.Length, term.Key.Y + 1)];
                Array.Copy(coef, next, coef.Length);
                next[term.Key.Y] += term.Value;
                matrix[row][col] = next;
            }
        }

        for (var i = 0; i < gx; i++)
            Place(f, i, i, fx);
        for (var i = 0; i < fx; i++)
            Place(g, gx + i, i, gx);
        return matrix;
    }

    private static double[] Determinant(double[][][] matrix)
    {
        var n = matrix.Length;
        if (n == 1)
            return matrix[0][0];
        double[] det = [0];
        for (var col = 0; col < n; col++)
        {
            var minor = new double[n - 1][][];
            for (var row = 1; row < n; row++)
            {
                minor[row - 1] = new double[n - 1][];
                var into = 0;
                for (var other = 0; other < n; other++)
                {
                    if (other == col)
                        continue;
                    minor[row - 1][into++] = matrix[row][other];
                }
            }

            var sign = col % 2 == 0 ? 1 : -1;
            det = PolyAdd(det, PolyScale(PolyMul(matrix[0][col], Determinant(minor)), sign));
        }

        return det;
    }

    private static double[] PolyAdd(double[] left, double[] right)
    {
        var sum = new double[Math.Max(left.Length, right.Length)];
        for (var i = 0; i < left.Length; i++)
            sum[i] += left[i];
        for (var i = 0; i < right.Length; i++)
            sum[i] += right[i];
        return sum;
    }

    private static double[] PolyScale(double[] poly, double scale)
    {
        var scaled = new double[poly.Length];
        for (var i = 0; i < poly.Length; i++)
            scaled[i] = poly[i] * scale;
        return scaled;
    }

    private static double[] PolyMul(double[] left, double[] right)
    {
        var product = new double[left.Length + right.Length - 1];
        for (var i = 0; i < left.Length; i++)
        {
            for (var j = 0; j < right.Length; j++)
                product[i + j] += left[i] * right[j];
        }

        return product.Length == 0 ? [0] : product;
    }

    private static Complex[] EvaluateY(Dictionary<(int X, int Y), double> poly, Complex y)
    {
        var degree = DegreeIn(poly, 0);
        var values = new Complex[degree + 1];
        foreach (var term in poly)
        {
            Complex power = Complex.One;
            for (var i = 0; i < term.Key.Y; i++)
                power *= y;
            values[term.Key.X] += term.Value * power;
        }

        return values;
    }

    private static Complex[] ComplexRoots(Complex[] monic)
    {
        if (monic.Length == 2)
            return [-monic[0]];
        var real = new double[monic.Length];
        for (var i = 0; i < monic.Length; i++)
        {
            if (Math.Abs(monic[i].Imaginary) > 1e-8)
                return DurandKernerComplex(monic);
            real[i] = monic[i].Real;
        }

        return MonicRoots(real);
    }

    private static Complex[] DurandKernerComplex(Complex[] monic)
    {
        var degree = monic.Length - 1;
        var roots = new Complex[degree];
        for (var i = 0; i < degree; i++)
            roots[i] = Complex.FromPolarCoordinates(0.4, 2 * Math.PI * i / degree);
        for (var iter = 0; iter < 40; iter++)
        {
            var next = new Complex[degree];
            for (var i = 0; i < degree; i++)
            {
                var value = monic[degree];
                for (var p = degree - 1; p >= 0; p--)
                    value = value * roots[i] + monic[p];
                Complex denom = Complex.One;
                for (var j = 0; j < degree; j++)
                {
                    if (j != i)
                        denom *= roots[i] - roots[j];
                }

                next[i] = denom.Magnitude < 1e-14 ? roots[i] : roots[i] - value / denom;
            }

            roots = next;
        }

        return roots;
    }

    private static Complex Eval2(E e, string xName, Complex x, string yName, Complex y) => e.Kind switch
    {
        K.Num => new Complex((double)e.N / e.D, 0),
        K.Name when e.Text == xName => x,
        K.Name when e.Text == yName => y,
        K.Name when e.Text == "pi" => new Complex(Math.PI, 0),
        K.Add => Eval2(e.Left!, xName, x, yName, y) + Eval2(e.Right!, xName, x, yName, y),
        K.Neg => -Eval2(e.Left!, xName, x, yName, y),
        K.Mul => Eval2(e.Left!, xName, x, yName, y) * Eval2(e.Right!, xName, x, yName, y),
        K.Div => Eval2(e.Left!, xName, x, yName, y) / Eval2(e.Right!, xName, x, yName, y),
        K.Pow => Complex.Pow(Eval2(e.Left!, xName, x, yName, y), Eval2(e.Right!, xName, x, yName, y)),
        _ => throw new InvalidOperationException("solve could not evaluate a bivariate term."),
    };

    private static double EvalNames(E e, string[] names, double[] values) => e.Kind switch
    {
        K.Num => (double)e.N / e.D,
        K.Name when e.Text == "pi" => Math.PI,
        K.Name => values[Array.IndexOf(names, e.Text)],
        K.Add => EvalNames(e.Left!, names, values) + EvalNames(e.Right!, names, values),
        K.Neg => -EvalNames(e.Left!, names, values),
        K.Mul => EvalNames(e.Left!, names, values) * EvalNames(e.Right!, names, values),
        K.Div => EvalNames(e.Left!, names, values) / EvalNames(e.Right!, names, values),
        K.Pow => Math.Pow(EvalNames(e.Left!, names, values), EvalNames(e.Right!, names, values)),
        _ => throw new InvalidOperationException("vpasolve cannot evaluate this expression."),
    };
}
