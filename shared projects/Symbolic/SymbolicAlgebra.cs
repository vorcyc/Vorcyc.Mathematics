using System.Globalization;
using System.Numerics;

namespace Vorcyc.Mathematics.Symbolic;

/// <summary>
/// A bounded computer-algebra subset: rational arithmetic, the elementary functions,
/// polynomial calculus, a few transform rows, constant-coefficient ODEs, and decimal evaluation.
/// Expressions that do not match these forms throw. This is not a general CAS.
/// </summary>
public static partial class SymbolicAlgebra
{
    private enum K { Num, Name, Add, Mul, Div, Pow, Neg, Call }

    private sealed class E
    {
        public K Kind;
        public long N;
        public long D = 1;
        public string Text = "";
        public E? Left;
        public E? Right;
        public E[] Args = [];
    }

    /// <summary>Algebraic simplification, including <c>sin(u)^2+cos(u)^2 = 1</c>.</summary>
    /// <param name="expr">Expression text to simplify.</param>
    /// <param name="assumptions">Optional assumptions applied after rewriting. Null skips assumption rewriting.</param>
    /// <returns>Simplified expression text.</returns>
    public static string Simplify(string expr, IReadOnlyDictionary<string, string>? assumptions = null)
    {
        var node = Rewrite(Parse(expr));
        if (assumptions is { Count: > 0 })
            node = ApplyAssumptions(node, assumptions);
        return Print(node, 0);
    }

    /// <summary>
    /// One closed form. A polynomial uses the quadratic formula or Durand–Kerner.
    /// A few transcendental equations return one principal root: exp, log, sin, cos of an affine,
    /// and <c>(a*x+b)*exp(c*x+d)</c> written with <c>lambertw</c>.
    /// </summary>
    /// <param name="equation">Equation text. An expression without an equals sign is treated as equal to zero.</param>
    /// <param name="variable">Name of the unknown.</param>
    /// <returns>Closed-form roots, as expression text.</returns>
    public static string[] Solve(string equation, string variable)
    {
        var diff = ZeroForm(equation);
        if (TryPolynomialRoots(diff, variable, out var roots))
            return roots;
        if (TryTranscendental(diff, variable, out var closed))
            return [closed];
        throw new InvalidOperationException("solve has no closed form for " + Print(diff, 0) + ".");
    }

    /// <summary>
    /// Unique solution of a square linear system with numeric coefficients.
    /// Names are sorted. Each value is an exact rational when the arithmetic stays rational.
    /// </summary>
    /// <param name="equations">Linear equations, one text per equation.</param>
    /// <param name="names">Unknown names, in sorted order.</param>
    /// <param name="values">Solution values, in the same order as <paramref name="names"/>.</param>
    public static void LinearSolve(IReadOnlyList<string> equations, out string[] names, out string[] values)
        => SolveLinear(equations, out names, out values);

    /// <summary>Wrap one elementary call around an expression.</summary>
    /// <param name="function">Function name. <c>ln</c> is treated as <c>log</c>, and <c>log10</c> is rewritten with the natural logarithm.</param>
    /// <param name="arg">Argument expression text.</param>
    /// <returns>Expression text of the applied function.</returns>
    public static string Apply(string function, string arg)
    {
        var name = function.Trim().ToLowerInvariant();
        var body = Parse(arg);
        E node = name switch
        {
            "log10" => Bin(K.Div, Call("log", body), Call("log", Num(10))),
            "ln" => Call("log", body),
            _ => Call(name, body),
        };
        return Print(Rewrite(node), 0);
    }

    /// <summary>Add, subtract, multiply, divide, or power two expression texts.</summary>
    /// <param name="op">Operator text: <c>+</c>, <c>-</c>, <c>*</c>, <c>/</c>, or <c>^</c>.</param>
    /// <param name="left">Left operand expression text.</param>
    /// <param name="right">Right operand expression text.</param>
    /// <returns>Combined and simplified expression text.</returns>
    public static string Combine(string op, string left, string right)
    {
        var node = op switch
        {
            "+" => Bin(K.Add, Parse(left), Parse(right)),
            "-" => Bin(K.Add, Parse(left), Neg(Parse(right))),
            "*" => Bin(K.Mul, Parse(left), Parse(right)),
            "/" => Bin(K.Div, Parse(left), Parse(right)),
            "^" => Bin(K.Pow, Parse(left), Parse(right)),
            _ => throw new InvalidOperationException("Unsupported symbolic operator."),
        };
        return Print(Rewrite(node), 0);
    }

    /// <summary>Negate an expression.</summary>
    /// <param name="expr">Expression text to negate.</param>
    /// <returns>Negated and simplified expression text.</returns>
    public static string Negate(string expr) => Print(Rewrite(Neg(Parse(expr))), 0);

    /// <summary>Differentiate with respect to <paramref name="variable"/>, <paramref name="order"/> times.</summary>
    /// <param name="expr">Expression text to differentiate.</param>
    /// <param name="variable">Differentiation variable.</param>
    /// <param name="order">Differentiation order. The value must be positive.</param>
    /// <returns>Derivative expression text.</returns>
    public static string Differentiate(string expr, string variable, int order = 1)
    {
        if (order < 1)
            throw new InvalidOperationException("diff order must be positive.");
        var node = Parse(expr);
        for (var k = 0; k < order; k++)
            node = Differentiate(node, variable);
        return Print(Rewrite(node), 0);
    }

    /// <summary>Indefinite integral. Affine elementary functions, Fresnel, erf, and erfi forms of a rational multiple of the variable squared, expint for exp(k*x)/x, atanh or log for 1/sin, 1/cos, and 1/tan, and partial fractions through denominator degree 8. Throws when no closed form is implemented.</summary>
    /// <param name="expr">Integrand expression text.</param>
    /// <param name="variable">Integration variable.</param>
    /// <returns>Antiderivative expression text.</returns>
    public static string Integrate(string expr, string variable)
        => Print(Rewrite(Integrate(Parse(expr), variable)), 0);

    /// <summary>
    /// Limit at a finite point, or at inf by the substitution <c>1/u</c>.
    /// Indeterminate <c>0/0</c> forms use repeated differentiation.
    /// </summary>
    /// <param name="expr">Expression text.</param>
    /// <param name="variable">Variable that approaches the limit point.</param>
    /// <param name="point">Limit point. A finite point must be a number. Infinity may be written as <c>inf</c>, <c>+inf</c>, or <c>-inf</c>.</param>
    /// <returns>Limit value as expression text.</returns>
    public static string Limit(string expr, string variable, string point)
    {
        var target = point.Trim();
        if (target is "inf" or "+inf" or "Inf" or "+Inf")
            return Limit(Substitute(expr, variable, "1/u"), "u", "0");
        if (target is "-inf" or "-Inf")
            return Limit(Substitute(expr, variable, "-1/u"), "u", "0");
        var at = Rewrite(Parse(target));
        if (at.Kind != K.Num)
            throw new InvalidOperationException("limit point must be a number or inf.");
        var node = Parse(expr);
        for (var k = 0; k < 8; k++)
        {
            var sub = Rewrite(ReplaceName(node, variable, at));
            if (sub.Kind == K.Num)
                return Print(sub, 0);
            if (sub.Kind == K.Div && IsZero(sub.Left) && IsZero(sub.Right) && node.Kind == K.Div)
            {
                node = Bin(K.Div, Differentiate(node.Left!, variable), Differentiate(node.Right!, variable));
                node = Rewrite(node);
                continue;
            }

            break;
        }

        throw new InvalidOperationException("limit has no closed form for " + expr + ".");
    }

    /// <summary>Taylor polynomial of degree <paramref name="order"/> about <paramref name="at"/>.</summary>
    /// <param name="expr">Expression text to expand.</param>
    /// <param name="variable">Expansion variable.</param>
    /// <param name="at">Expansion point. The value must be a number.</param>
    /// <param name="order">Expansion order. The value must be positive. The polynomial includes terms below this order.</param>
    /// <returns>Taylor polynomial as expression text.</returns>
    public static string Taylor(string expr, string variable, string at, int order)
    {
        if (order < 1)
            throw new InvalidOperationException("taylor order must be positive.");
        var point = Rewrite(Parse(at));
        if (point.Kind != K.Num)
            throw new InvalidOperationException("taylor expansion point must be a number.");
        var deriv = Parse(expr);
        E sum = Num(0);
        long fact = 1;
        var axis = Name(variable);
        for (var k = 0; k < order; k++)
        {
            var coef = Rewrite(ReplaceName(deriv, variable, point));
            if (coef.Kind != K.Num)
                throw new InvalidOperationException("taylor could not evaluate a derivative at the expansion point.");
            E term = Num(coef.N, coef.D * fact);
            if (k > 0)
            {
                var power = Bin(K.Pow, Bin(K.Add, axis, Neg(point)), Num(k));
                term = Bin(K.Mul, term, power);
            }

            sum = Bin(K.Add, sum, term);
            deriv = Differentiate(deriv, variable);
            fact = checked(fact * (k + 1));
        }

        return Print(Rewrite(sum), 0);
    }

    /// <summary>Laplace transform from <paramref name="time"/> to <paramref name="s"/> for a short table.</summary>
    /// <param name="expr">Time-domain expression text.</param>
    /// <param name="time">Time variable name.</param>
    /// <param name="s">Transform variable name.</param>
    /// <returns>Laplace transform as expression text.</returns>
    public static string Laplace(string expr, string time, string s)
        => Print(Rewrite(Laplace(Parse(expr), time, s)), 0);

    /// <summary>
    /// Fourier transform in the angular convention <c>∫ f(t) exp(-i w t) dt</c>.
    /// Only <c>exp(-a*abs(t))</c> and <c>exp(-a*t^2)</c> are implemented.
    /// </summary>
    /// <param name="expr">Time-domain expression text.</param>
    /// <param name="time">Time variable name.</param>
    /// <param name="omega">Angular-frequency variable name.</param>
    /// <returns>Fourier transform as expression text.</returns>
    public static string Fourier(string expr, string time, string omega)
        => Print(Rewrite(Fourier(Parse(expr), time, omega)), 0);

    /// <summary>
    /// Linear ODE in the independent variable <c>t</c>.
    /// Constant coefficients use the characteristic polynomial, through order 3 when the right-hand side is a polynomial.
    /// A first-order equation may have coefficients that depend on <c>t</c> when the
    /// integrating factor is one the existing integrator can build.
    /// <paramref name="conditions"/> use the form <c>y(0)=1</c>, <c>Dy(0)=0</c>, or <c>D2y(0)=0</c> for a third-order equation.
    /// </summary>
    /// <param name="equation">Differential equation text. The equation must contain <c>=</c>.</param>
    /// <param name="conditions">Initial conditions. An empty list leaves the constants of integration in the solution.</param>
    /// <returns>Solution expression text.</returns>
    public static string DSolve(string equation, IReadOnlyList<string> conditions)
    {
        var eq = equation.Replace("==", "=", StringComparison.Ordinal);
        var cut = eq.IndexOf('=');
        if (cut <= 0)
            throw new InvalidOperationException("dsolve expects an equation containing '='.");
        var node = Bin(K.Add, Parse(eq[..cut]), Neg(Parse(eq[(cut + 1)..])));
        node = Rewrite(node);
        var dep = Dependent(node);
        var d3 = "D3" + dep;
        var d2 = "D2" + dep;
        var d1 = "D" + dep;
        var y = dep.ToString();
        var c3 = Rewrite(Differentiate(node, d3));
        var thirdOrder = Mentions(node, d3);
        if (!Mentions(node, d1) && !Mentions(node, d2) && !thirdOrder)
            throw new InvalidOperationException("dsolve expects Dy, D2y, or D3y (the independent variable is t).");
        var c2 = Rewrite(Differentiate(node, d2));
        var c1 = Rewrite(Differentiate(node, d1));
        var c0 = Rewrite(Differentiate(node, y));
        var rest = node;
        rest = Bin(K.Add, rest, Neg(Bin(K.Mul, c3, Name(d3))));
        rest = Bin(K.Add, rest, Neg(Bin(K.Mul, c2, Name(d2))));
        rest = Bin(K.Add, rest, Neg(Bin(K.Mul, c1, Name(d1))));
        rest = Bin(K.Add, rest, Neg(Bin(K.Mul, c0, Name(y))));
        rest = Rewrite(rest);
        double at = 0, y0 = double.NaN, dy0 = double.NaN, d2y0 = double.NaN;
        var haveY = false;
        var haveDy = false;
        var haveD2 = false;
        foreach (var condition in conditions)
        {
            if (!TryCondition(condition, out var symbol, out var where, out var value))
                throw new InvalidOperationException("dsolve could not read the initial condition '" + condition + "'.");
            at = where;
            if (symbol == y)
            {
                y0 = value;
                haveY = true;
            }
            else if (symbol == d1)
            {
                dy0 = value;
                haveDy = true;
            }
            else if (thirdOrder && symbol == d2)
            {
                d2y0 = value;
                haveD2 = true;
            }
            else
                throw new InvalidOperationException(thirdOrder
                    ? "dsolve initial condition must constrain y, Dy, or D2y."
                    : "dsolve initial condition must constrain y or Dy.");
        }

        if (thirdOrder)
        {
            if (c3.Kind == K.Num && c3.N != 0 && c2.Kind == K.Num && c1.Kind == K.Num && c0.Kind == K.Num
                && TryThirdOrder(c3, c2, c1, c0, rest, at, haveY, y0, haveDy, dy0, haveD2, d2y0, out var thirdSolution))
                return Print(Rewrite(thirdSolution), 0);
            throw new InvalidOperationException("dsolve third-order equations need constant coefficients and a right-hand side that is a polynomial of degree at most 6, possibly multiplied by an exponential, a sine, a cosine, or an exponential times a sine or cosine.");
        }

        if (c2.Kind == K.Num && c1.Kind == K.Num && c0.Kind == K.Num && rest.Kind == K.Num)
        {
            var constantResonance = c2.N != 0 && c0.N == 0 && rest.N != 0;
            if (!constantResonance)
            {
                if (c2.N != 0)
                    return Print(Rewrite(SecondOrder(c2, c1, c0, rest, at, haveY, y0, haveDy, dy0)), 0);
                return Print(Rewrite(FirstOrder(c1, c0, rest, at, haveY, y0)), 0);
            }
        }

        if (c2.Kind == K.Num && c1.Kind == K.Num && c0.Kind == K.Num
            && TryConstantForcing(c2, c1, c0, rest, at, haveY, y0, haveDy, dy0, out var forced))
            return Print(Rewrite(forced), 0);

        if (c2.Kind == K.Num && c2.N == 0 && FirstOrderVariable(c1, c0, rest, y, d1, at, haveY, y0, haveDy, out var variable))
            return Print(Rewrite(variable), 0);
        if (c2.Kind == K.Num && c2.N == 0 && TrySeparable(node, y, d1, at, haveY, y0, haveDy, out var separable))
            return Print(Rewrite(separable), 0);
        var cleared = Rewrite(ReplaceName(ReplaceName(node, d2, Num(0)), d1, Num(0)));
        var eulerRest = Rewrite(Bin(K.Add, cleared, Neg(Bin(K.Mul, c0, Name(y)))));
        if (TryEuler(c2, c1, c0, eulerRest, at, haveY, y0, haveDy, dy0, out var euler))
            return Print(Rewrite(euler), 0);
        throw new InvalidOperationException("dsolve only solves constant-coefficient linear equations whose right-hand side is a polynomial of degree at most 6, possibly multiplied by an exponential, a sine, a cosine, or an exponential times a sine or cosine, through order 3, a Cauchy-Euler equation with a polynomial in t or sin(k*log(t)) or cos(k*log(t)) for an integer k from 1 to 4 on the right, Dy = f(t)*exp(y), Dy = f(t)*y^n for an integer n from -4 to 6 other than 1, Dy = f(t)*(1+y^2), Dy = f(t)*sqrt(1-y^2), Dy = f(t)*y*(1-y), Dy = f(t)*(y^2-1), Dy = f(t)*(1-y^2), two or three first-order linear equations with constant coefficients, or a first-order linear equation in t.");
    }

    /// <summary>Replace <paramref name="oldExpr"/> (a name, or an identical subexpression) and simplify.</summary>
    /// <param name="expr">Expression text in which the replacement is made.</param>
    /// <param name="oldExpr">Name or subexpression to replace.</param>
    /// <param name="newExpr">Replacement expression text.</param>
    /// <returns>Expression text after substitution and simplification.</returns>
    public static string Substitute(string expr, string oldExpr, string newExpr)
    {
        var old = Parse(oldExpr);
        var neu = Parse(newExpr);
        var node = old.Kind == K.Name
            ? ReplaceName(Parse(expr), old.Text, neu)
            : ReplacePrint(Parse(expr), Print(old, 0), neu);
        return Print(Rewrite(node), 0);
    }

    /// <summary>Decimal value of a constant expression, to <paramref name="digits"/> significant digits. <c>pi</c> is exact.</summary>
    /// <param name="expr">Constant expression text.</param>
    /// <param name="digits">Significant digits. The value must be between 1 and 50.</param>
    /// <returns>Decimal text of the evaluated expression.</returns>
    public static string Vpa(string expr, int digits)
    {
        if (digits < 1 || digits > 50)
            throw new InvalidOperationException("digits must be between 1 and 50.");
        var scale = digits + 10;
        var value = EvalDec(Rewrite(Parse(expr)), scale);
        return Format(value, digits);
    }

    /// <summary>Names other than the constant <c>pi</c>.</summary>
    /// <param name="expr">Expression text.</param>
    /// <returns>Symbol names, in sorted order.</returns>
    public static string[] Symbols(string expr)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        Collect(Parse(expr), names);
        names.Remove("pi");
        return names.ToArray();
    }

    private static E FirstOrder(E a, E b, E rest, double at, bool haveY, double y0)
    {
        if (a.N == 0)
            throw new InvalidOperationException("dsolve equation does not determine a derivative.");
        // a y' + b y + rest = 0, so y' = -(b/a) y - rest/a.
        var lambdaN = -b.N;
        var lambdaD = b.D;
        var scaleD = a.N;
        var scaleN = a.D;
        Norm(ref lambdaN, ref lambdaD);
        var ln = lambdaN * scaleN;
        var ld = lambdaD * scaleD;
        Norm(ref ln, ref ld);
        var gOverA_N = -rest.N * a.D;
        var gOverA_D = rest.D * a.N;
        Norm(ref gOverA_N, ref gOverA_D);
        E particular;
        E homo;
        if (b.N == 0)
        {
            particular = Num(0);
            var slope = Num(gOverA_N, gOverA_D);
            homo = Bin(K.Mul, slope, Name("t"));
            if (haveY)
            {
                var c = y0 - (double)gOverA_N / gOverA_D * at;
                homo = Bin(K.Add, Num(c), homo);
            }
            else
                homo = Bin(K.Add, Name("C1"), homo);
            return homo;
        }

        var partN = -rest.N * b.D;
        var partD = rest.D * b.N;
        Norm(ref partN, ref partD);
        particular = Num(partN, partD);
        var expArg = ln == -ld && ld != 0
            ? Neg(Name("t"))
            : Bin(K.Mul, Num(ln, ld), Name("t"));
        var kernel = Call("exp", expArg);
        if (!haveY)
            return Bin(K.Add, Bin(K.Mul, Name("C1"), kernel), particular);
        var kernelAt = Math.Exp((double)ln / ld * at);
        var c0 = (y0 - (double)partN / partD) / kernelAt;
        if (Math.Abs(c0 - 1) < 1e-12)
            return Bin(K.Add, kernel, particular);
        if (Math.Abs(c0) < 1e-12)
            return particular;
        return Bin(K.Add, Bin(K.Mul, Num(c0), kernel), particular);
    }

    private static E SecondOrder(E a, E b, E c, E rest, double at, bool haveY, double y0, bool haveDy, double dy0)
    {
        var aa = (double)a.N / a.D;
        var bb = (double)b.N / b.D;
        var cc = (double)c.N / c.D;
        var gg = -(double)rest.N / rest.D;
        var disc = bb * bb - 4 * aa * cc;
        E particular = Math.Abs(cc) < 1e-14
            ? (Math.Abs(gg) < 1e-14 ? Num(0) : throw new InvalidOperationException("dsolve resonance is not implemented."))
            : Num(gg / cc);
        E homo;
        if (disc < 0)
        {
            var alpha = -bb / (2 * aa);
            var beta = Math.Sqrt(-disc) / (2 * Math.Abs(aa));
            var osc = Bin(K.Add,
                Bin(K.Mul, Name("C1"), Call("cos", Angle(beta))),
                Bin(K.Mul, Name("C2"), Call("sin", Angle(beta))));
            homo = Math.Abs(alpha) < 1e-12
                ? osc
                : Bin(K.Mul, Call("exp", Bin(K.Mul, Num(alpha), Name("t"))), osc);
        }
        else if (Math.Abs(disc) < 1e-14)
        {
            var root = -bb / (2 * aa);
            var kernel = Math.Abs(root) < 1e-12 ? Num(1) : Call("exp", Bin(K.Mul, Num(root), Name("t")));
            homo = Bin(K.Add, Bin(K.Mul, Name("C1"), kernel), Bin(K.Mul, Bin(K.Mul, Name("C2"), Name("t")), kernel));
        }
        else
        {
            var r1 = (-bb + Math.Sqrt(disc)) / (2 * aa);
            var r2 = (-bb - Math.Sqrt(disc)) / (2 * aa);
            homo = Bin(K.Add,
                Bin(K.Mul, Name("C1"), Call("exp", Bin(K.Mul, Num(r1), Name("t")))),
                Bin(K.Mul, Name("C2"), Call("exp", Bin(K.Mul, Num(r2), Name("t")))));
        }

        if (!haveY && !haveDy)
            return Bin(K.Add, homo, particular);
        if (haveY && haveDy)
            return ApplySecondConditions(homo, particular, disc, aa, bb, at, y0, dy0);
        if (Math.Abs(at) > 1e-14)
            throw new InvalidOperationException("dsolve needs both y and Dy when the condition is not at t = 0.");
        if (haveY)
            homo = ReplaceName(homo, "C1", Num(y0 - (particular.Kind == K.Num ? (double)particular.N / particular.D : 0)));
        if (haveDy && disc < 0)
        {
            var beta = Math.Sqrt(-disc) / (2 * Math.Abs(aa));
            var alpha = -bb / (2 * aa);
            var c1 = haveY ? y0 : 0;
            var c2 = Math.Abs(beta) < 1e-14 ? 0 : (dy0 - alpha * c1) / beta;
            homo = ReplaceName(homo, "C2", Num(SnapCoef(c2)));
        }

        return Bin(K.Add, homo, particular);
    }

    private static E ApplySecondConditions(
        E homo, E particular, double disc, double aa, double bb, double at, double y0, double dy0)
    {
        var p = particular.Kind == K.Num ? (double)particular.N / particular.D : 0.0;
        double c1;
        double c2;
        if (disc < 0)
        {
            var alpha = -bb / (2 * aa);
            var beta = Math.Sqrt(-disc) / (2 * Math.Abs(aa));
            var scale = Math.Exp(alpha * at);
            var cosine = Math.Cos(beta * at);
            var sine = Math.Sin(beta * at);
            var u = (y0 - p) / scale;
            var w = Math.Abs(beta) < 1e-14 ? 0 : (dy0 - alpha * (y0 - p)) / (scale * beta);
            c1 = u * cosine - w * sine;
            c2 = u * sine + w * cosine;
        }
        else if (Math.Abs(disc) < 1e-14)
        {
            var root = -bb / (2 * aa);
            var scale = Math.Exp(root * at);
            var u = (y0 - p) / scale;
            c2 = dy0 / scale - root * u;
            c1 = u - c2 * at;
        }
        else
        {
            var r1 = (-bb + Math.Sqrt(disc)) / (2 * aa);
            var r2 = (-bb - Math.Sqrt(disc)) / (2 * aa);
            var gap = r2 - r1;
            var e1 = Math.Exp(r1 * at);
            var e2 = Math.Exp(r2 * at);
            c1 = ((y0 - p) * r2 - dy0) / (e1 * gap);
            c2 = (dy0 - (y0 - p) * r1) / (e2 * gap);
        }

        homo = ReplaceName(homo, "C1", Num(SnapCoef(c1)));
        homo = ReplaceName(homo, "C2", Num(SnapCoef(c2)));
        return Bin(K.Add, homo, particular);
    }

    private static double SnapCoef(double value)
    {
        if (!double.IsFinite(value))
            return value;
        if (Math.Abs(value) < 1e-9)
            return 0;
        var round = Math.Round(value);
        if (Math.Abs(value - round) < 1e-9 && Math.Abs(round) <= 12)
            return round;
        return value;
    }

    private static E Angle(double beta)
    {
        if (Math.Abs(beta - 1) < 1e-12)
            return Name("t");
        return Bin(K.Mul, Num(beta), Name("t"));
    }

    private static E Laplace(E e, string time, string s)
    {
        e = Rewrite(e);
        if (e.Kind == K.Add)
            return Bin(K.Add, Laplace(e.Left!, time, s), Laplace(e.Right!, time, s));
        if (e.Kind == K.Neg)
            return Neg(Laplace(e.Left!, time, s));
        if (e.Kind == K.Mul && e.Left!.Kind == K.Num)
            return Bin(K.Mul, e.Left, Laplace(e.Right!, time, s));
        if (e.Kind == K.Num)
            return Bin(K.Div, e, Name(s));
        if (e.Kind == K.Name && e.Text == time)
            return Bin(K.Div, Num(1), Bin(K.Pow, Name(s), Num(2)));
        if (e.Kind == K.Pow && e.Left!.Kind == K.Name && e.Left.Text == time && e.Right!.Kind == K.Num && e.Right.D == 1 && e.Right.N >= 0)
        {
            long fact = 1;
            for (long k = 2; k <= e.Right.N; k++)
                fact *= k;
            return Bin(K.Div, Num(fact), Bin(K.Pow, Name(s), Num(e.Right.N + 1)));
        }

        if (TryLinearExp(e, time, out var coef) && coef.Kind == K.Num)
            return Bin(K.Div, Num(1), Bin(K.Add, Name(s), Neg(coef)));
        if (e.Kind == K.Call && e.Args.Length == 1 && e.Text is "sin" or "cos" && TryScale(e.Args[0], time, out var w) && w.Kind == K.Num)
        {
            var den = Bin(K.Add, Bin(K.Pow, Name(s), Num(2)), Bin(K.Pow, w, Num(2)));
            return e.Text == "sin"
                ? Bin(K.Div, w, den)
                : Bin(K.Div, Name(s), den);
        }

        if (e.Kind == K.Call && e.Text is "sinh" or "cosh" && e.Args.Length == 1 && TryScale(e.Args[0], time, out var hyperbolic) && hyperbolic.Kind == K.Num)
        {
            var denH = Bin(K.Add, Bin(K.Pow, Name(s), Num(2)), Neg(Bin(K.Pow, hyperbolic, Num(2))));
            return e.Text == "sinh"
                ? Bin(K.Div, hyperbolic, denH)
                : Bin(K.Div, Name(s), denH);
        }

        if (e.Kind == K.Call && e.Text == "heaviside" && e.Args.Length == 1 && e.Args[0].Kind == K.Name && e.Args[0].Text == time)
            return Bin(K.Div, Num(1), Name(s));

        throw new InvalidOperationException("laplace has no closed form for " + Print(e, 0) + ".");
    }

    private static E Fourier(E e, string time, string omega)
    {
        e = Rewrite(e);
        if (e.Kind == K.Add)
            return Bin(K.Add, Fourier(e.Left!, time, omega), Fourier(e.Right!, time, omega));
        if (e.Kind == K.Mul && e.Left!.Kind == K.Num)
            return Bin(K.Mul, e.Left, Fourier(e.Right!, time, omega));
        if (TryExpAbs(e, time, out var a) && a.Kind == K.Num && a.N > 0)
        {
            var w2 = Bin(K.Pow, Name(omega), Num(2));
            var a2 = Bin(K.Pow, a, Num(2));
            return Bin(K.Div, Bin(K.Mul, Num(2), a), Bin(K.Add, a2, w2));
        }

        if (TryGaussian(e, time, out var g) && g.Kind == K.Num && g.N > 0)
        {
            var amp = Bin(K.Mul, Call("sqrt", Bin(K.Div, Name("pi"), g)), Num(1));
            var decay = Call("exp", Neg(Bin(K.Div, Bin(K.Pow, Name(omega), Num(2)), Bin(K.Mul, Num(4), g))));
            return Bin(K.Mul, amp, decay);
        }

        throw new InvalidOperationException("fourier has no closed form for " + Print(e, 0) + ".");
    }

    private static bool TryLinearExp(E e, string time, out E coef)
    {
        coef = Num(0);
        if (e.Kind != K.Call || e.Text != "exp" || e.Args.Length != 1)
            return false;
        return TryScale(e.Args[0], time, out coef);
    }

    private static bool TryScale(E e, string time, out E coef)
    {
        e = Rewrite(e);
        if (e.Kind == K.Name && e.Text == time)
        {
            coef = Num(1);
            return true;
        }

        if (e.Kind == K.Neg && e.Left!.Kind == K.Name && e.Left.Text == time)
        {
            coef = Num(-1);
            return true;
        }

        if (e.Kind == K.Mul && e.Left!.Kind == K.Num && e.Right!.Kind == K.Name && e.Right.Text == time)
        {
            coef = e.Left;
            return true;
        }

        coef = Num(0);
        return false;
    }

    private static bool TryExpAbs(E e, string time, out E coef)
    {
        coef = Num(0);
        if (e.Kind != K.Call || e.Text != "exp")
            return false;
        var arg = e.Args[0];
        if (arg.Kind == K.Neg)
            arg = arg.Left!;
        else if (arg.Kind == K.Mul && IsNegOne(arg.Left))
            arg = arg.Right!;
        else
            return false;
        if (arg.Kind == K.Call && arg.Text == "abs" && arg.Args.Length == 1 && arg.Args[0].Kind == K.Name && arg.Args[0].Text == time)
        {
            coef = Num(1);
            return true;
        }

        if (arg.Kind == K.Mul && arg.Left!.Kind == K.Num && arg.Right!.Kind == K.Call && arg.Right.Text == "abs"
            && arg.Right.Args[0].Kind == K.Name && arg.Right.Args[0].Text == time)
        {
            coef = arg.Left;
            return true;
        }

        return false;
    }

    private static bool TryGaussian(E e, string time, out E coef)
    {
        coef = Num(0);
        if (e.Kind != K.Call || e.Text != "exp")
            return false;
        var arg = Rewrite(e.Args[0]);
        var sign = 1;
        if (arg.Kind == K.Neg)
            arg = arg.Left!;
        else if (arg.Kind == K.Mul && IsNegOne(arg.Left))
            arg = arg.Right!;
        else if (arg.Kind == K.Mul && arg.Left is { Kind: K.Num } && arg.Left.N < 0)
        {
            sign = -1;
            arg = Bin(K.Mul, Num(-arg.Left.N, arg.Left.D), arg.Right!);
        }
        else
            return false;
        if (arg.Kind == K.Pow && arg.Right!.Kind == K.Num && arg.Right.N == 2 && arg.Left!.Kind == K.Name && arg.Left.Text == time)
        {
            coef = Num(sign);
            return sign > 0;
        }

        if (arg.Kind == K.Mul && arg.Left!.Kind == K.Num && arg.Right!.Kind == K.Pow && arg.Right.Right!.Kind == K.Num && arg.Right.Right.N == 2
            && arg.Right.Left!.Kind == K.Name && arg.Right.Left.Text == time)
        {
            coef = arg.Left;
            return coef.N > 0;
        }

        return false;
    }

    private static bool TryCondition(string text, out string symbol, out double at, out double value)
    {
        symbol = "";
        at = value = 0;
        var eq = text.IndexOf('=');
        if (eq <= 0)
            return false;
        var left = text[..eq].Trim();
        var right = text[(eq + 1)..].Trim();
        var open = left.IndexOf('(');
        var close = left.LastIndexOf(')');
        if (open <= 0 || close <= open)
            return false;
        symbol = left[..open].Trim();
        var where = left[(open + 1)..close].Trim();
        return double.TryParse(where, NumberStyles.Float, CultureInfo.InvariantCulture, out at)
            && double.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static char Dependent(E e)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        Collect(e, names);
        if (names.Contains("D3y") || names.Contains("D2y") || names.Contains("Dy"))
            return 'y';
        if (names.Contains("D3x") || names.Contains("D2x") || names.Contains("Dx"))
            return 'x';
        foreach (var name in names)
        {
            if (name.Length == 2 && name[0] == 'D' && char.IsLetter(name[1]))
                return name[1];
            if (name.Length == 3 && name[0] == 'D' && name[1] is '2' or '3' && char.IsLetter(name[2]))
                return name[2];
        }

        return 'y';
    }

    private static E Differentiate(E e, string v) => e.Kind switch
    {
        K.Num => Num(0),
        K.Name => e.Text == v ? Num(1) : Num(0),
        K.Add => Bin(K.Add, Differentiate(e.Left!, v), Differentiate(e.Right!, v)),
        K.Neg => Neg(Differentiate(e.Left!, v)),
        K.Mul => Bin(K.Add,
            Bin(K.Mul, Differentiate(e.Left!, v), e.Right!),
            Bin(K.Mul, e.Left!, Differentiate(e.Right!, v))),
        K.Div => Bin(K.Div,
            Bin(K.Add,
                Bin(K.Mul, Differentiate(e.Left!, v), e.Right!),
                Neg(Bin(K.Mul, e.Left!, Differentiate(e.Right!, v)))),
            Bin(K.Pow, e.Right!, Num(2))),
        K.Pow => DifferentiatePow(e, v),
        K.Call => DifferentiateCall(e, v),
        _ => throw new InvalidOperationException("diff has no rule for this expression."),
    };

    private static E DifferentiatePow(E e, string v)
    {
        var basis = e.Left!;
        var exp = e.Right!;
        if (exp.Kind == K.Num)
        {
            var next = exp.N == exp.D ? basis : Bin(K.Pow, basis, Num(exp.N - exp.D, exp.D));
            if (exp.D == 1)
                next = Bin(K.Pow, basis, Num(exp.N - 1));
            return Bin(K.Mul, Bin(K.Mul, exp, next), Differentiate(basis, v));
        }

        var log = Call("log", basis);
        var left = Bin(K.Mul, Differentiate(exp, v), log);
        var right = Bin(K.Mul, exp, Bin(K.Div, Differentiate(basis, v), basis));
        return Bin(K.Mul, e, Bin(K.Add, left, right));
    }

    private static E DifferentiateCall(E e, string v)
    {
        if (e.Text == "dirac")
        {
            if (e.Args.Length == 1)
                return Bin(K.Mul, Call("dirac", Num(1), e.Args[0]), Differentiate(e.Args[0], v));
            if (e.Args.Length == 2 && e.Args[0].Kind == K.Num)
                return Bin(K.Mul, Call("dirac", Num(e.Args[0].N + e.Args[0].D, e.Args[0].D), e.Args[1]), Differentiate(e.Args[1], v));
        }

        if (e.Args.Length != 1)
            throw new InvalidOperationException("diff has no rule for " + e.Text + ".");
        var arg = e.Args[0];
        var chain = Differentiate(arg, v);
        E inner = e.Text switch
        {
            "sin" => Call("cos", arg),
            "cos" => Neg(Call("sin", arg)),
            "tan" => Bin(K.Div, Num(1), Bin(K.Pow, Call("cos", arg), Num(2))),
            "exp" => e,
            "log" => Bin(K.Div, Num(1), arg),
            "sqrt" => Bin(K.Div, Num(1), Bin(K.Mul, Num(2), e)),
            "abs" => Bin(K.Div, arg, e),
            "asin" => Bin(K.Div, Num(1), Call("sqrt", Bin(K.Add, Num(1), Neg(Bin(K.Pow, arg, Num(2)))))),
            "acos" => Neg(Bin(K.Div, Num(1), Call("sqrt", Bin(K.Add, Num(1), Neg(Bin(K.Pow, arg, Num(2))))))),
            "atan" => Bin(K.Div, Num(1), Bin(K.Add, Num(1), Bin(K.Pow, arg, Num(2)))),
            "atanh" => Bin(K.Div, Num(1), Bin(K.Add, Num(1), Neg(Bin(K.Pow, arg, Num(2))))),
            "sinh" => Call("cosh", arg),
            "cosh" => Call("sinh", arg),
            "tanh" => Bin(K.Add, Num(1), Neg(Bin(K.Pow, e, Num(2)))),
            "heaviside" => Call("dirac", arg),
            "erf" => Bin(K.Mul, Bin(K.Div, Num(2), Call("sqrt", Name("pi"))), Call("exp", Neg(Bin(K.Pow, arg, Num(2))))),
            "erfi" => Bin(K.Mul, Bin(K.Div, Num(2), Call("sqrt", Name("pi"))), Call("exp", Bin(K.Pow, arg, Num(2)))),
            "expint" => Neg(Bin(K.Div, Call("exp", Neg(arg)), arg)),
            "fresnels" => Call("sin", Bin(K.Mul, Bin(K.Div, Name("pi"), Num(2)), Bin(K.Pow, arg, Num(2)))),
            "fresnelc" => Call("cos", Bin(K.Mul, Bin(K.Div, Name("pi"), Num(2)), Bin(K.Pow, arg, Num(2)))),
            _ => throw new InvalidOperationException("diff has no rule for " + e.Text + "."),
        };
        return Bin(K.Mul, inner, chain);
    }

    private static E Integrate(E e, string v)
    {
        e = Rewrite(e);
        if (e.Kind == K.Add)
            return Bin(K.Add, Integrate(e.Left!, v), Integrate(e.Right!, v));
        if (e.Kind == K.Neg)
            return Neg(Integrate(e.Left!, v));
        if (e.Kind == K.Mul && e.Left!.Kind == K.Num)
            return Bin(K.Mul, e.Left, Integrate(e.Right!, v));
        if (!Mentions(e, v))
            return Bin(K.Mul, e, Name(v));
        if (e.Kind == K.Name && e.Text == v)
            return Bin(K.Mul, Num(1, 2), Bin(K.Pow, Name(v), Num(2)));
        if (e.Kind == K.Pow && e.Left!.Kind == K.Name && e.Left.Text == v && e.Right!.Kind == K.Num)
        {
            var n = e.Right.N;
            var d = e.Right.D;
            var nn = n + d;
            var nd = d;
            Norm(ref nn, ref nd);
            if (nn == 0)
                return Call("log", Name(v));
            long cn = d;
            long cd = n + d;
            Norm(ref cn, ref cd);
            return Bin(K.Mul, Num(cn, cd), Bin(K.Pow, Name(v), Num(nn, nd)));
        }

        if (e.Kind == K.Call && e.Args.Length == 1)
        {
            if (e.Text == "heaviside" && e.Args[0].Kind == K.Name && e.Args[0].Text == v)
                return Bin(K.Mul, e, Name(v));
            if (TryAffineElementary(e.Text, e.Args[0], v, out var elementary))
                return elementary;
            if (TrySquareElementary(e.Text, e.Args[0], v, out var square))
                return square;
        }

        if (TryExpintQuotient(e, v, out var exponential))
            return exponential;
        if (TryReciprocalTrig(e, v, out var reciprocal))
            return reciprocal;
        if (TryExtraIntegral(e, v, out var extra))
            return extra;
        if (TryRationalIntegral(e, v, out var rational))
            return rational;
        throw new InvalidOperationException("int has no closed form for " + Print(e, 0) + ".");
    }

    /// <summary>
    /// Antiderivative of sin, cos, exp, log, tan, and the hyperbolic functions along a*x+b.
    /// The slope is a nonzero rational. A constant term may mention other names.
    /// </summary>
    private static bool TryAffineElementary(string name, E argument, string v, out E anti)
    {
        anti = argument;
        if (!SplitAffine(argument, v, out var slope) || slope.Zero)
            return false;
        var scale = Frac.Of(1).Over(slope);
        switch (name)
        {
            case "sin":
                anti = MulCoef(scale.Opposite(), Call("cos", argument));
                return true;
            case "cos":
                anti = MulCoef(scale, Call("sin", argument));
                return true;
            case "exp":
                anti = MulCoef(scale, Call("exp", argument));
                return true;
            case "sinh":
                anti = MulCoef(scale, Call("cosh", argument));
                return true;
            case "cosh":
                anti = MulCoef(scale, Call("sinh", argument));
                return true;
            case "tanh":
                anti = MulCoef(scale, Call("log", Call("cosh", argument)));
                return true;
            case "tan":
                anti = MulCoef(scale.Opposite(), Call("log", Call("cos", argument)));
                return true;
            case "log":
                anti = Bin(K.Add, MulCoef(scale, Bin(K.Mul, argument, Call("log", argument))), Neg(Name(v)));
                return true;
            default:
                return false;
        }
    }

    /// <summary>True when <paramref name="e"/> is a rational multiple of <paramref name="v"/> plus a term that does not use <paramref name="v"/>.</summary>
    private static bool SplitAffine(E e, string v, out Frac slope)
    {
        slope = Frac.Of(0);
        return AccumulateAffine(e, v, ref slope);
    }

    private static bool AccumulateAffine(E e, string v, ref Frac slope)
    {
        if (!Mentions(e, v))
            return true;
        if (e.Kind == K.Name && e.Text == v)
        {
            slope = slope.Plus(Frac.Of(1));
            return true;
        }

        if (e.Kind == K.Neg)
        {
            var inner = Frac.Of(0);
            if (!AccumulateAffine(e.Left!, v, ref inner))
                return false;
            slope = slope.Plus(inner.Opposite());
            return true;
        }

        if (e.Kind == K.Add)
            return AccumulateAffine(e.Left!, v, ref slope) && AccumulateAffine(e.Right!, v, ref slope);

        if (e.Kind == K.Mul && e.Left!.Kind == K.Num)
        {
            var inner = Frac.Of(0);
            if (!AccumulateAffine(e.Right!, v, ref inner))
                return false;
            slope = slope.Plus(inner.Times(Frac.Of(e.Left.N, e.Left.D)));
            return true;
        }

        if (e.Kind == K.Mul && e.Right!.Kind == K.Num)
        {
            var inner = Frac.Of(0);
            if (!AccumulateAffine(e.Left!, v, ref inner))
                return false;
            slope = slope.Plus(inner.Times(Frac.Of(e.Right.N, e.Right.D)));
            return true;
        }

        if (e.Kind == K.Div && e.Right!.Kind == K.Num && e.Right.N != 0)
        {
            var inner = Frac.Of(0);
            if (!AccumulateAffine(e.Left!, v, ref inner))
                return false;
            slope = slope.Plus(inner.Times(Frac.Of(e.Right.D, e.Right.N)));
            return true;
        }

        return false;
    }

    /// <summary>
    /// Antiderivative of sin(c*x^2), cos(c*x^2), and exp(c*x^2) for a nonzero rational c.
    /// Sine and cosine use the Fresnel S and C functions whose integrands contain pi/2.
    /// A negative square uses erf. A positive square uses erfi.
    /// </summary>
    private static bool TrySquareElementary(string name, E argument, string v, out E anti)
    {
        anti = argument;
        if (name is not ("sin" or "cos" or "exp"))
            return false;
        if (!TryMonomialSquare(argument, v, out var coef) || coef.Zero)
            return false;
        if (name == "exp")
        {
            var positive = coef.N > 0;
            var rate = positive ? coef : coef.Opposite();
            var width = rate.N == rate.D ? Name(v) : Bin(K.Mul, Name(v), SqrtRational(rate));
            anti = Bin(K.Mul, Num(1, 2), Bin(K.Mul, SqrtPiOver(rate), Call(positive ? "erfi" : "erf", width)));
            return true;
        }

        var abs = coef.N < 0 ? coef.Opposite() : coef;
        var twice = Frac.Of(2).Times(abs);
        var fresnel = Bin(K.Mul, SqrtPiOver(twice), Call(name == "sin" ? "fresnels" : "fresnelc", Bin(K.Mul, Name(v), SqrtOverPi(twice))));
        anti = name == "sin" && coef.N < 0 ? Neg(fresnel) : fresnel;
        return true;
    }

    /// <summary>True when <paramref name="e"/> is a rational multiple of <paramref name="v"/> squared, including an even power of a negated variable.</summary>
    private static bool TryMonomialSquare(E e, string v, out Frac coef)
    {
        coef = Frac.Of(0);
        if (e.Kind == K.Pow && e.Right is { Kind: K.Num, N: 2, D: 1 })
        {
            if (e.Left is { Kind: K.Name } && e.Left.Text == v)
            {
                coef = Frac.Of(1);
                return true;
            }

            if (e.Left is { Kind: K.Neg, Left.Kind: K.Name } && e.Left.Left!.Text == v)
            {
                coef = Frac.Of(1);
                return true;
            }
        }

        if (e.Kind == K.Neg && TryMonomialSquare(e.Left!, v, out coef))
        {
            coef = coef.Opposite();
            return true;
        }

        if (e.Kind == K.Mul && e.Left!.Kind == K.Num && TryMonomialSquare(e.Right!, v, out var right))
        {
            coef = right.Times(Frac.Of(e.Left.N, e.Left.D));
            return true;
        }

        if (e.Kind == K.Mul && e.Right!.Kind == K.Num && TryMonomialSquare(e.Left!, v, out var left))
        {
            coef = left.Times(Frac.Of(e.Right.N, e.Right.D));
            return true;
        }

        if (e.Kind == K.Div && e.Right!.Kind == K.Num && e.Right.N != 0 && TryMonomialSquare(e.Left!, v, out var numer))
        {
            coef = numer.Times(Frac.Of(e.Right.D, e.Right.N));
            return true;
        }

        return false;
    }

    /// <summary>sqrt(pi / positive).</summary>
    private static E SqrtPiOver(Frac positive)
    {
        if (positive.N == 1 && positive.D == 1)
            return Call("sqrt", Name("pi"));
        if (positive.D == 1)
            return Call("sqrt", Bin(K.Div, Name("pi"), Num(positive.N)));
        if (positive.N == 1)
            return Call("sqrt", Bin(K.Mul, Num(positive.D), Name("pi")));
        return Call("sqrt", Bin(K.Div, Bin(K.Mul, Num(positive.D), Name("pi")), Num(positive.N)));
    }

    /// <summary>sqrt(positive / pi).</summary>
    private static E SqrtOverPi(Frac positive)
    {
        if (positive.D == 1)
            return Call("sqrt", Bin(K.Div, Num(positive.N), Name("pi")));
        if (positive.N == 1)
            return Call("sqrt", Bin(K.Div, Num(1), Bin(K.Mul, Num(positive.D), Name("pi"))));
        return Call("sqrt", Bin(K.Div, Num(positive.N, positive.D), Name("pi")));
    }

    /// <summary>sqrt of a positive rational.</summary>
    private static E SqrtRational(Frac positive)
    {
        if (positive.D == 1)
            return Call("sqrt", Num(positive.N));
        return Call("sqrt", Num(positive.N, positive.D));
    }

    /// <summary>Antiderivative of exp(k*x)/(c*x). The result is -expint(-k*x)/c.</summary>
    private static bool TryExpintQuotient(E e, string v, out E anti)
    {
        anti = e;
        if (e.Kind != K.Div || e.Left is not { Kind: K.Call, Text: "exp", Args.Length: 1 })
            return false;
        if (!TryPureScale(e.Left.Args[0], v, out var slope) || slope.Zero)
            return false;
        if (!TryPureScale(e.Right!, v, out var denom) || denom.Zero)
            return false;
        anti = MulCoef(Frac.Of(-1).Over(denom), Call("expint", MulCoef(slope.Opposite(), Name(v))));
        return true;
    }

    /// <summary>Antiderivative of 1/sin, 1/cos, and 1/tan along an affine argument.</summary>
    private static bool TryReciprocalTrig(E e, string v, out E anti)
    {
        anti = e;
        if (e.Kind != K.Div || !IsOne(e.Left) || e.Right is not { Kind: K.Call, Args.Length: 1 })
            return false;
        if (e.Right.Text is not ("sin" or "cos" or "tan"))
            return false;
        if (!SplitAffine(e.Right.Args[0], v, out var slope) || slope.Zero)
            return false;
        var scale = Frac.Of(1).Over(slope);
        var arg = e.Right.Args[0];
        anti = e.Right.Text switch
        {
            "sin" => MulCoef(scale.Opposite(), Call("atanh", Call("cos", arg))),
            "cos" => MulCoef(scale, Call("atanh", Call("sin", arg))),
            _ => MulCoef(scale, Call("log", Call("sin", arg))),
        };
        return true;
    }

    /// <summary>True when the expression is a nonzero rational times the variable, with no added constant.</summary>
    private static bool TryPureScale(E e, string v, out Frac coef)
    {
        coef = Frac.Of(0);
        if (e.Kind == K.Name && e.Text == v)
        {
            coef = Frac.Of(1);
            return true;
        }

        if (e.Kind == K.Neg && TryPureScale(e.Left!, v, out coef))
        {
            coef = coef.Opposite();
            return true;
        }

        if (e.Kind == K.Mul && e.Left!.Kind == K.Num && TryPureScale(e.Right!, v, out var right))
        {
            coef = right.Times(Frac.Of(e.Left.N, e.Left.D));
            return true;
        }

        if (e.Kind == K.Mul && e.Right!.Kind == K.Num && TryPureScale(e.Left!, v, out var left))
        {
            coef = left.Times(Frac.Of(e.Right.N, e.Right.D));
            return true;
        }

        if (e.Kind == K.Div && e.Right!.Kind == K.Num && e.Right.N != 0 && TryPureScale(e.Left!, v, out var numer))
        {
            coef = numer.Times(Frac.Of(e.Right.D, e.Right.N));
            return true;
        }

        return false;
    }

    private static bool TryExtraIntegral(E e, string v, out E anti)
    {
        anti = e;
        if (e.Kind == K.Div && IsOne(e.Left) && IsOnePlusSquare(e.Right, v))
        {
            anti = Call("atan", Name(v));
            return true;
        }

        if (e.Kind == K.Div && IsOne(e.Left) && e.Right is { Kind: K.Call, Text: "sqrt" } && IsOneMinusSquare(e.Right.Args[0], v))
        {
            anti = Call("asin", Name(v));
            return true;
        }

        if (e.Kind == K.Pow && e.Left is { Kind: K.Num } && e.Right is { Kind: K.Name } && e.Right.Text == v)
        {
            var basis = (double)e.Left.N / e.Left.D;
            if (basis <= 0 || Math.Abs(basis - 1) < 1e-15)
                return false;
            anti = Bin(K.Div, e, Call("log", e.Left));
            return true;
        }

        return false;
    }

    /// <summary>Indefinite integral of a rational function whose denominator has degree at most 8.</summary>
    private static bool TryRationalIntegral(E e, string v, out E anti)
    {
        anti = e;
        if (e.Kind != K.Div || !TryPolynomial(e.Left!, v, out var numerator) || !TryPolynomial(e.Right!, v, out var denominator))
            return false;
        numerator = TrimPoly(numerator);
        denominator = TrimPoly(denominator);
        if (denominator.Count == 0 || denominator[^1].Zero)
            return false;
        if (denominator.Count == 1)
        {
            anti = Integrate(PolynomialExpr(ScalePoly(numerator, Frac.Of(1).Over(denominator[0])), v), v);
            return true;
        }

        var denDegree = denominator.Count - 1;
        var numDegree = numerator.Count - 1;
        if (denDegree > 8 || numDegree > 10)
            throw new InvalidOperationException("int partial fractions stop at denominator degree 8 and numerator degree 10.");
        var lead = denominator[^1];
        numerator = ScalePoly(numerator, Frac.Of(1).Over(lead));
        denominator = ScalePoly(denominator, Frac.Of(1).Over(lead));
        DividePoly(numerator, denominator, out var quotient, out var remainder);
        E polynomial = Num(0);
        if (!(quotient.Count == 1 && quotient[0].Zero))
            polynomial = Integrate(PolynomialExpr(quotient, v), v);
        if (remainder.Count == 1 && remainder[0].Zero)
        {
            anti = polynomial;
            return true;
        }

        if (TryAtanhQuotient(remainder, denominator, v, out var hyperbolic))
        {
            anti = IsZero(polynomial) ? hyperbolic : Bin(K.Add, polynomial, hyperbolic);
            return true;
        }

        if (!TryFactorRational(denominator, out var linears, out var quadratics))
            throw new InvalidOperationException("int partial fractions need rational linear factors and at most two irreducible quadratics, each repeated at most twice.");
        anti = Bin(K.Add, polynomial, PartialFraction(v, denominator, remainder, linears, quadratics));
        return true;
    }

    /// <summary>Constant over x^2 - a^2, written as MATLAB does: a signed atanh.</summary>
    private static bool TryAtanhQuotient(List<Frac> numerator, List<Frac> denominator, string v, out E anti)
    {
        anti = Num(0);
        if (denominator.Count != 3 || numerator.Count != 1 || numerator[0].Zero || !denominator[1].Zero)
            return false;
        var gap = denominator[0].Over(denominator[2]).Opposite();
        if (gap.N <= 0 || !TryFracSqrt(gap, out var width))
            return false;
        var coef = numerator[0].Over(denominator[2].Times(width)).Opposite();
        E arg = width.N == width.D ? Name(v) : Bin(K.Div, Name(v), Num(width.N, width.D));
        anti = MulCoef(coef, Call("atanh", arg));
        return true;
    }

    private readonly record struct Frac(long N, long D)
    {
        public static Frac Of(long n, long d = 1)
        {
            Norm(ref n, ref d);
            return new Frac(n, d);
        }

        public bool Zero => N == 0;

        public double Approx => (double)N / D;

        public Frac Plus(Frac other) => Of(N * other.D + other.N * D, D * other.D);

        public Frac Times(Frac other) => Of(N * other.N, D * other.D);

        public Frac Over(Frac other)
        {
            if (other.N == 0)
                throw new InvalidOperationException("int hit a zero denominator.");
            return Of(N * other.D, D * other.N);
        }

        public Frac Opposite() => Of(-N, D);
    }

    private static bool TryPolynomial(E e, string v, out List<Frac> coef)
    {
        coef = [];
        if (e.Kind == K.Num)
        {
            coef = [Frac.Of(e.N, e.D)];
            return true;
        }

        if (e.Kind == K.Name)
        {
            if (e.Text != v)
                return false;
            coef = [Frac.Of(0), Frac.Of(1)];
            return true;
        }

        if (e.Kind == K.Neg && TryPolynomial(e.Left!, v, out coef))
        {
            for (var i = 0; i < coef.Count; i++)
                coef[i] = coef[i].Opposite();
            return true;
        }

        if (e.Kind == K.Add && TryPolynomial(e.Left!, v, out var left) && TryPolynomial(e.Right!, v, out var right))
        {
            coef = AddPoly(left, right);
            return true;
        }

        if (e.Kind == K.Mul && TryPolynomial(e.Left!, v, out var leftMul) && TryPolynomial(e.Right!, v, out var rightMul))
        {
            coef = MulPoly(leftMul, rightMul);
            return coef.Count - 1 <= 10;
        }

        if (e.Kind == K.Div && e.Right!.Kind == K.Num && TryPolynomial(e.Left!, v, out coef))
        {
            var scale = Frac.Of(1).Over(Frac.Of(e.Right.N, e.Right.D));
            coef = ScalePoly(coef, scale);
            return true;
        }

        if (e.Kind == K.Pow && e.Right is { Kind: K.Num, D: 1, N: >= 0 and <= 10 } && TryPolynomial(e.Left!, v, out var basis))
        {
            coef = [Frac.Of(1)];
            for (var k = 0; k < e.Right.N; k++)
                coef = MulPoly(coef, basis);
            return coef.Count - 1 <= 10;
        }

        return false;
    }

    private static List<Frac> AddPoly(List<Frac> left, List<Frac> right)
    {
        var count = Math.Max(left.Count, right.Count);
        var sum = new List<Frac>(count);
        for (var i = 0; i < count; i++)
        {
            var a = i < left.Count ? left[i] : Frac.Of(0);
            var b = i < right.Count ? right[i] : Frac.Of(0);
            sum.Add(a.Plus(b));
        }

        return TrimPoly(sum);
    }

    private static List<Frac> MulPoly(List<Frac> left, List<Frac> right)
    {
        var product = new List<Frac>();
        for (var i = 0; i < left.Count + right.Count - 1; i++)
            product.Add(Frac.Of(0));
        for (var i = 0; i < left.Count; i++)
        {
            if (left[i].Zero)
                continue;
            for (var j = 0; j < right.Count; j++)
                product[i + j] = product[i + j].Plus(left[i].Times(right[j]));
        }

        return TrimPoly(product);
    }

    private static List<Frac> ScalePoly(List<Frac> coef, Frac scale)
    {
        var scaled = new List<Frac>(coef.Count);
        foreach (var term in coef)
            scaled.Add(term.Times(scale));
        return TrimPoly(scaled);
    }

    private static List<Frac> TrimPoly(List<Frac> coef)
    {
        var end = coef.Count;
        while (end > 1 && coef[end - 1].Zero)
            end--;
        if (end == 0)
            return [Frac.Of(0)];
        return end == coef.Count ? coef : coef.GetRange(0, end);
    }

    private static void DividePoly(List<Frac> numerator, List<Frac> denominator, out List<Frac> quotient, out List<Frac> remainder)
    {
        remainder = [.. numerator];
        var denDegree = denominator.Count - 1;
        if (remainder.Count - 1 < denDegree)
        {
            quotient = [Frac.Of(0)];
            return;
        }

        quotient = [];
        for (var i = 0; i < remainder.Count - denDegree; i++)
            quotient.Add(Frac.Of(0));
        while (remainder.Count - 1 >= denDegree && !(remainder.Count == 1 && remainder[0].Zero))
        {
            var degree = remainder.Count - 1;
            var power = degree - denDegree;
            var lead = remainder[degree].Over(denominator[denDegree]);
            quotient[power] = quotient[power].Plus(lead);
            for (var k = 0; k < denominator.Count; k++)
                remainder[k + power] = remainder[k + power].Plus(denominator[k].Times(lead).Opposite());
            remainder = TrimPoly(remainder);
        }

        quotient = TrimPoly(quotient);
    }

    private readonly record struct QuadFactor(Frac B, Frac C, int Mult);

    private static bool TryFactorRational(List<Frac> denominator, out List<(Frac Root, int Mult)> linears, out List<QuadFactor> quadratics)
    {
        linears = [];
        quadratics = [];
        var poly = denominator;
        while (poly.Count - 1 > 2 && TryRationalRoot(poly, out var root))
        {
            var mult = 0;
            while (poly.Count > 1 && SyntheticRemainder(poly, root).Zero)
            {
                poly = Deflate(poly, root);
                mult++;
            }

            AddLinear(linears, root, mult);
        }

        while (poly.Count - 1 > 4 && TryPeelQuadratic(poly, out var peeled, out var quotient))
        {
            if (!AbsorbQuadratic(peeled, linears, quadratics))
                return false;
            poly = quotient;
        }

        var degree = poly.Count - 1;
        if (degree <= 0)
            return linears.Count > 0;
        if (degree == 1)
        {
            AddLinear(linears, poly[0].Opposite().Over(poly[1]), 1);
            return true;
        }

        if (degree == 2)
            return AbsorbQuadratic(poly, linears, quadratics);
        return degree == 4 && TrySplitQuartic(poly, out var left, out var right)
            && AbsorbQuadratic(left, linears, quadratics)
            && AbsorbQuadratic(right, linears, quadratics);
    }

    private static bool AbsorbQuadratic(List<Frac> poly, List<(Frac Root, int Mult)> linears, List<QuadFactor> quadratics)
    {
        if (poly.Count != 3)
            return false;
        var b = poly[1];
        var c = poly[0];
        var disc = b.Times(b).Plus(c.Times(Frac.Of(-4)));
        if (disc.Zero)
        {
            AddLinear(linears, b.Opposite().Over(Frac.Of(2)), 2);
            return true;
        }

        if (disc.N < 0)
            return AddQuad(quadratics, b, c);
        if (!TryFracSqrt(disc, out var rootDisc))
            return false;
        var half = Frac.Of(1, 2);
        AddLinear(linears, b.Opposite().Plus(rootDisc).Times(half), 1);
        AddLinear(linears, b.Opposite().Plus(rootDisc.Opposite()).Times(half), 1);
        return true;
    }

    private static bool AddQuad(List<QuadFactor> quadratics, Frac b, Frac c)
    {
        for (var i = 0; i < quadratics.Count; i++)
        {
            if (quadratics[i].B.N != b.N || quadratics[i].B.D != b.D || quadratics[i].C.N != c.N || quadratics[i].C.D != c.D)
                continue;
            if (quadratics[i].Mult >= 2)
                return false;
            quadratics[i] = new QuadFactor(b, c, quadratics[i].Mult + 1);
            return true;
        }

        if (quadratics.Count >= 2)
            return false;
        quadratics.Add(new QuadFactor(b, c, 1));
        return true;
    }

    /// <summary>
    /// Splits one monic quadratic with a small rational coefficient off a polynomial of degree at least 4.
    /// Used when rational roots have already been removed and a product of quadratics remains.
    /// </summary>
    private static bool TryPeelQuadratic(List<Frac> poly, out List<Frac> factor, out List<Frac> quotient)
    {
        factor = [];
        quotient = [];
        if (poly.Count - 1 < 4)
            return false;
        for (var qDen = 1; qDen <= 2; qDen++)
        {
            for (var qNum = -12; qNum <= 12; qNum++)
            {
                if (Gcd(Math.Abs(qNum), qDen) != 1)
                    continue;
                var q = Frac.Of(qNum, qDen);
                for (var pDen = 1; pDen <= 2; pDen++)
                {
                    for (var pNum = -12; pNum <= 12; pNum++)
                    {
                        if (Gcd(Math.Abs(pNum), pDen) != 1)
                            continue;
                        var p = Frac.Of(pNum, pDen);
                        List<Frac> next;
                        List<Frac> remainder;
                        try
                        {
                            DividePoly(poly, [q, p, Frac.Of(1)], out next, out remainder);
                        }
                        catch (InvalidOperationException)
                        {
                            continue;
                        }

                        if (remainder.Count == 1 && remainder[0].Zero && next.Count >= 2)
                        {
                            factor = [q, p, Frac.Of(1)];
                            quotient = next;
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    private static bool TrySplitQuartic(List<Frac> poly, out List<Frac> left, out List<Frac> right)
    {
        left = [];
        right = [];
        if (poly.Count != 5)
            return false;
        var a = poly[3];
        var b = poly[2];
        var c = poly[1];
        var d = poly[0];
        for (var qDen = 1; qDen <= 12; qDen++)
        {
            for (var qNum = -24; qNum <= 24; qNum++)
            {
                if (qNum == 0 || Gcd(Math.Abs(qNum), qDen) != 1)
                    continue;
                var q = Frac.Of(qNum, qDen);
                Frac s;
                try
                {
                    s = d.Over(q);
                }
                catch (InvalidOperationException)
                {
                    continue;
                }

                if (s.D > 12 || Math.Abs(s.N) > 48)
                    continue;
                for (var pDen = 1; pDen <= 12; pDen++)
                {
                    for (var pNum = -24; pNum <= 24; pNum++)
                    {
                        if (Gcd(Math.Abs(pNum), pDen) != 1)
                            continue;
                        var p = Frac.Of(pNum, pDen);
                        var r = a.Plus(p.Opposite());
                        var mid = q.Plus(s).Plus(p.Times(r));
                        var cross = p.Times(s).Plus(q.Times(r));
                        if (mid.N != b.N || mid.D != b.D || cross.N != c.N || cross.D != c.D)
                            continue;
                        left = [q, p, Frac.Of(1)];
                        right = [s, r, Frac.Of(1)];
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static void AddLinear(List<(Frac Root, int Mult)> linears, Frac root, int mult)
    {
        for (var i = 0; i < linears.Count; i++)
        {
            if (linears[i].Root.N != root.N || linears[i].Root.D != root.D)
                continue;
            linears[i] = (root, linears[i].Mult + mult);
            return;
        }

        linears.Add((root, mult));
    }

    private static bool TryRationalRoot(List<Frac> poly, out Frac root)
    {
        for (var q = 1; q <= 12; q++)
        {
            for (var p = -24; p <= 24; p++)
            {
                if (Gcd(Math.Abs(p), q) != 1)
                    continue;
                root = Frac.Of(p, q);
                if (SyntheticRemainder(poly, root).Zero)
                    return true;
            }
        }

        root = Frac.Of(0);
        return false;
    }

    private static Frac SyntheticRemainder(List<Frac> poly, Frac root)
    {
        var acc = Frac.Of(0);
        for (var i = poly.Count - 1; i >= 0; i--)
            acc = poly[i].Plus(acc.Times(root));
        return acc;
    }

    private static List<Frac> Deflate(List<Frac> poly, Frac root)
    {
        var quotient = new List<Frac>();
        for (var i = 0; i < poly.Count - 1; i++)
            quotient.Add(Frac.Of(0));
        var acc = Frac.Of(0);
        for (var i = poly.Count - 1; i >= 1; i--)
        {
            acc = poly[i].Plus(acc.Times(root));
            quotient[i - 1] = acc;
        }

        return TrimPoly(quotient);
    }

    private static bool TryFracSqrt(Frac value, out Frac root)
    {
        root = Frac.Of(0);
        if (value.N < 0 || !IsPerfectSquare(value.N, out var n) || !IsPerfectSquare(value.D, out var d))
            return false;
        root = Frac.Of(n, d);
        return true;
    }

    private static bool IsPerfectSquare(long value, out long root)
    {
        root = 0;
        if (value < 0)
            return false;
        root = (long)Math.Round(Math.Sqrt(value));
        return root * root == value;
    }

    private static List<Frac> DeflateQuadratic(List<Frac> poly, Frac b, Frac c)
    {
        DividePoly(poly, [c, b, Frac.Of(1)], out var quotient, out var remainder);
        if (!(remainder.Count == 1 && remainder[0].Zero))
            throw new InvalidOperationException("int could not divide by a quadratic factor.");
        return quotient;
    }

    private static E PartialFraction(string v, List<Frac> denominator, List<Frac> remainder, List<(Frac Root, int Mult)> linears, List<QuadFactor> quadratics)
    {
        var width = denominator.Count - 1;
        var columns = new List<List<Frac>>();
        foreach (var (root, mult) in linears)
        {
            var cofactor = denominator;
            for (var power = 1; power <= mult; power++)
            {
                cofactor = Deflate(cofactor, root);
                columns.Add(PadPoly(cofactor, width));
            }
        }

        foreach (var quad in quadratics)
        {
            var cofactor = denominator;
            for (var power = 1; power <= quad.Mult; power++)
            {
                cofactor = DeflateQuadratic(cofactor, quad.B, quad.C);
                columns.Add(PadPoly(cofactor, width));
                columns.Add(PadPoly(MulPoly(cofactor, [Frac.Of(0), Frac.Of(1)]), width));
            }
        }

        if (columns.Count != width)
            throw new InvalidOperationException("int could not match the partial-fraction terms.");
        var matrix = new Frac[width * width];
        var rhs = PadPoly(remainder, width);
        for (var column = 0; column < width; column++)
        {
            for (var row = 0; row < width; row++)
                matrix[row * width + column] = columns[column][row];
        }

        var solved = rhs.ToArray();
        if (!SolveFrac(matrix, solved, width))
            throw new InvalidOperationException("int could not solve the partial-fraction system.");
        E sum = Num(0);
        var index = 0;
        foreach (var (root, mult) in linears)
        {
            var linear = root.Zero ? Name(v) : Bin(K.Add, Name(v), Neg(Num(root.N, root.D)));
            for (var power = 1; power <= mult; power++)
            {
                var amplitude = solved[index++];
                if (amplitude.Zero)
                    continue;
                if (power == 1)
                {
                    sum = Bin(K.Add, sum, MulCoef(amplitude, Call("log", linear)));
                    continue;
                }

                var scale = amplitude.Over(Frac.Of(1 - power));
                E denom = power == 2 ? linear : Bin(K.Pow, linear, Num(power - 1));
                sum = Bin(K.Add, sum, Bin(K.Div, Num(scale.N, scale.D), denom));
            }
        }

        foreach (var quad in quadratics)
        {
            for (var power = 1; power <= quad.Mult; power++)
            {
                var level = solved[index++];
                var slope = solved[index++];
                if (level.Zero && slope.Zero)
                    continue;
                sum = Bin(K.Add, sum, QuadraticPiece(v, quad.B, quad.C, power, slope, level));
            }
        }

        return sum;
    }

    private static E QuadExpr(string v, Frac quadB, Frac quadC)
    {
        var quad = Bin(K.Pow, Name(v), Num(2));
        if (!quadB.Zero)
            quad = Bin(K.Add, quad, MulCoef(quadB, Name(v)));
        if (!quadC.Zero)
            quad = Bin(K.Add, quad, Num(quadC.N, quadC.D));
        return quad;
    }

    private static E QuadraticPiece(string v, Frac quadB, Frac quadC, int power, Frac slope, Frac level)
    {
        var derivCoef = slope.Over(Frac.Of(2));
        var quad = QuadExpr(v, quadB, quadC);
        E sum = Num(0);
        if (!derivCoef.Zero)
        {
            if (power == 1)
                sum = MulCoef(derivCoef, Call("log", quad));
            else
            {
                var reduced = derivCoef.Over(Frac.Of(1 - power));
                E denom = power == 2 ? quad : Bin(K.Pow, quad, Num(power - 1));
                sum = Bin(K.Div, Num(reduced.N, reduced.D), denom);
            }
        }

        var constant = level.Plus(derivCoef.Times(quadB).Opposite());
        if (constant.Zero)
            return sum;
        var height = quadC.Plus(quadB.Times(quadB).Over(Frac.Of(4)).Opposite());
        if (height.N <= 0)
            throw new InvalidOperationException("int could not complete the square in the quadratic factor.");
        var half = quadB.Over(Frac.Of(2));
        E axis = half.Zero ? Name(v) : Bin(K.Add, Name(v), Num(half.N, half.D));
        if (power == 1)
            return Bin(K.Add, sum, AtanTerm(axis, height, constant));
        if (power != 2)
            throw new InvalidOperationException("int repeats a quadratic at most twice.");
        var twice = Frac.Of(2).Times(height);
        var rationalScale = constant.Over(twice);
        E rational = rationalScale.N == 1
            ? Bin(K.Div, axis, rationalScale.D == 1 ? quad : Bin(K.Mul, Num(rationalScale.D), quad))
            : rationalScale.N == -1
                ? Neg(Bin(K.Div, axis, rationalScale.D == 1 ? quad : Bin(K.Mul, Num(rationalScale.D), quad)))
                : Bin(K.Div, MulCoef(rationalScale, axis), quad);
        return Bin(K.Add, Bin(K.Add, sum, rational), AtanTerm(axis, height, rationalScale));
    }

    private static E AtanTerm(E axis, Frac height, Frac constant)
    {
        if (TryFracSqrt(height, out var heightRoot))
        {
            E argument = heightRoot.N == heightRoot.D ? axis : Bin(K.Div, axis, Num(heightRoot.N, heightRoot.D));
            return MulCoef(constant.Over(heightRoot), Call("atan", argument));
        }

        if (IsPerfectSquare(height.D, out var denRoot))
        {
            var rational = constant.Times(Frac.Of(denRoot)).Over(Frac.Of(height.N));
            var radical = Call("sqrt", Num(height.N));
            var argument = Bin(K.Div, Bin(K.Mul, radical, ScaleAxis(axis, denRoot)), Num(height.N));
            return MulCoef(rational, Bin(K.Mul, radical, Call("atan", argument)));
        }

        var radicalFull = Radical(height);
        return Bin(K.Mul, Bin(K.Div, Num(constant.N, constant.D), radicalFull), Call("atan", Bin(K.Div, axis, radicalFull)));
    }

    private static E ScaleAxis(E axis, long factor)
    {
        if (factor == 1)
            return axis;
        if (axis.Kind == K.Name)
            return factor == -1 ? Neg(axis) : Bin(K.Mul, Num(factor), axis);
        if (axis.Kind == K.Num)
            return Num(axis.N * factor, axis.D);
        if (axis.Kind == K.Add)
            return Bin(K.Add, ScaleAxis(axis.Left!, factor), ScaleAxis(axis.Right!, factor));
        if (axis.Kind == K.Neg)
            return Neg(ScaleAxis(axis.Left!, factor));
        return Bin(K.Mul, Num(factor), axis);
    }

    private static E Radical(Frac value)
    {
        if (TryFracSqrt(value, out var exact))
            return Num(exact.N, exact.D);
        if (IsPerfectSquare(value.D, out var denominator))
            return Bin(K.Div, Call("sqrt", Num(value.N)), Num(denominator));
        if (IsPerfectSquare(value.N, out var numerator))
            return Bin(K.Div, Num(numerator), Call("sqrt", Num(value.D)));
        return Call("sqrt", Num(value.N, value.D));
    }

    private static List<Frac> PadPoly(List<Frac> coef, int width)
    {
        var padded = new List<Frac>(width);
        for (var i = 0; i < width; i++)
            padded.Add(i < coef.Count ? coef[i] : Frac.Of(0));
        return padded;
    }

    private static bool SolveFrac(Frac[] matrix, Frac[] rhs, int width)
    {
        for (var column = 0; column < width; column++)
        {
            var pivot = column;
            var best = Math.Abs(matrix[column * width + column].Approx);
            for (var row = column + 1; row < width; row++)
            {
                var value = Math.Abs(matrix[row * width + column].Approx);
                if (value <= best)
                    continue;
                best = value;
                pivot = row;
            }

            if (best <= 1e-18)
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
                var factor = matrix[row * width + column].Over(diag);
                for (var k = column; k < width; k++)
                    matrix[row * width + k] = matrix[row * width + k].Plus(factor.Times(matrix[column * width + k]).Opposite());
                rhs[row] = rhs[row].Plus(factor.Times(rhs[column]).Opposite());
            }
        }

        for (var row = width - 1; row >= 0; row--)
        {
            var sum = rhs[row];
            for (var column = row + 1; column < width; column++)
                sum = sum.Plus(matrix[row * width + column].Times(rhs[column]).Opposite());
            rhs[row] = sum.Over(matrix[row * width + row]);
        }

        return true;
    }

    private static E PolynomialExpr(List<Frac> coef, string v)
    {
        E sum = Num(0);
        for (var power = 0; power < coef.Count; power++)
        {
            if (coef[power].Zero)
                continue;
            E body = power == 0 ? Num(1) : power == 1 ? Name(v) : Bin(K.Pow, Name(v), Num(power));
            sum = Bin(K.Add, sum, MulCoef(coef[power], body));
        }

        return sum;
    }

    private static E MulCoef(Frac scale, E body)
    {
        if (scale.Zero)
            return Num(0);
        if (scale.N == scale.D)
            return body;
        if (scale.N == -scale.D)
            return Neg(body);
        return Bin(K.Mul, Num(scale.N, scale.D), body);
    }

    private static bool IsOnePlusSquare(E? e, string v)
        => e is { Kind: K.Add } && ((IsOne(e.Left) && IsVarSquare(e.Right, v)) || (IsOne(e.Right) && IsVarSquare(e.Left, v)));

    private static bool IsOneMinusSquare(E? e, string v)
        => e is { Kind: K.Add } && ((IsOne(e.Left) && IsNegVarSquare(e.Right, v)) || (IsOne(e.Right) && IsNegVarSquare(e.Left, v)));

    private static bool IsVarSquare(E? e, string v)
        => e is { Kind: K.Pow, Right.Kind: K.Num, Right.N: 2, Right.D: 1 } && e.Left is { Kind: K.Name } && e.Left.Text == v;

    private static bool IsNegVarSquare(E? e, string v)
        => e is { Kind: K.Neg } && IsVarSquare(e.Left, v);

    private static E Rewrite(E e)
    {
        var current = e;
        string? previous = null;
        for (var pass = 0; pass < 16; pass++)
        {
            current = Fold(current);
            var text = Print(current, 0);
            if (text == previous)
                return current;
            previous = text;
        }

        return current;
    }

    private static E Fold(E e)
    {
        if (e.Left is not null)
            e.Left = Fold(e.Left);
        if (e.Right is not null)
            e.Right = Fold(e.Right);
        for (var i = 0; i < e.Args.Length; i++)
            e.Args[i] = Fold(e.Args[i]);
        switch (e.Kind)
        {
            case K.Neg:
                if (e.Left!.Kind == K.Neg)
                    return e.Left.Left!;
                if (e.Left.Kind == K.Num)
                    return Num(-e.Left.N, e.Left.D);
                return e;
            case K.Add:
                return FoldAdd(e.Left!, e.Right!);
            case K.Mul:
                return FoldMul(e.Left!, e.Right!);
            case K.Div:
                if (e.Right!.Kind == K.Num && e.Left!.Kind == K.Num && e.Right.N != 0)
                    return Num(e.Left.N * e.Right.D, e.Left.D * e.Right.N);
                if (IsOne(e.Right))
                    return e.Left!;
                if (IsZero(e.Left) && !IsZero(e.Right))
                    return Num(0);
                return e;
            case K.Pow:
                if (e.Right!.Kind == K.Num && e.Right.N == 1 && e.Right.D == 1)
                    return e.Left!;
                if (e.Right.Kind == K.Num && e.Right.N == 0)
                    return Num(1);
                if (e.Left!.Kind == K.Num && e.Right.Kind == K.Num && e.Right.D == 1 && e.Right.N >= 0 && e.Right.N <= 12)
                {
                    long n = 1;
                    for (long k = 0; k < e.Right.N; k++)
                        n *= e.Left.N;
                    long d = 1;
                    for (long k = 0; k < e.Right.N; k++)
                        d *= e.Left.D;
                    return Num(n, d);
                }

                return e;
            case K.Call:
                return FoldCall(e);
            default:
                return e;
        }
    }

    private static E FoldAdd(E left, E right)
    {
        if (IsZero(left))
            return right;
        if (IsZero(right))
            return left;
        if (left.Kind == K.Num && right.Kind == K.Num)
            return Num(left.N * right.D + right.N * left.D, left.D * right.D);
        var terms = new List<E>();
        CollectAdd(left, terms, 1);
        CollectAdd(right, terms, 1);
        for (var i = 0; i < terms.Count; i++)
        {
            if (!MatchSquare(terms[i], "sin", out var u, out var un, out var ud))
                continue;
            for (var j = 0; j < terms.Count; j++)
            {
                if (i == j || !MatchSquare(terms[j], "cos", out var v, out var vn, out var vd))
                    continue;
                if (Print(u, 0) != Print(v, 0) || un != vn || ud != vd)
                    continue;
                terms.RemoveAt(Math.Max(i, j));
                terms.RemoveAt(Math.Min(i, j));
                terms.Add(Num(un, ud));
                return Sum(terms);
            }
        }

        return Sum(terms);
    }

    private static E FoldMul(E left, E right)
    {
        if (left.Kind == K.Num && right.Kind != K.Num && right.Kind != K.Mul)
            return FoldMulOrdered(left, right);
        if (right.Kind == K.Num && left.Kind != K.Num)
            return FoldMul(right, left);
        return FoldMulOrdered(left, right);
    }

    private static E FoldMulOrdered(E left, E right)
    {
        if (IsZero(left) || IsZero(right))
            return Num(0);
        if (IsOne(left))
            return right;
        if (IsOne(right))
            return left;
        if (left.Kind == K.Num && right.Kind == K.Num)
            return Num(left.N * right.N, left.D * right.D);
        if (IsNegOne(left))
            return Neg(right);
        if (SameBase(left, out var b1, out var p1) && SameBase(right, out var b2, out var p2) && Print(b1, 0) == Print(b2, 0))
            return Bin(K.Pow, b1, Bin(K.Add, p1, p2));
        return Bin(K.Mul, left, right);
    }

    private static bool SameBase(E e, out E basis, out E power)
    {
        if (e.Kind == K.Pow)
        {
            basis = e.Left!;
            power = e.Right!;
            return true;
        }

        if (e.Kind is K.Name or K.Call)
        {
            basis = e;
            power = Num(1);
            return true;
        }

        basis = e;
        power = Num(1);
        return false;
    }

    private static E FoldCall(E e)
    {
        if (e.Args.Length != 1 || e.Args[0].Kind != K.Num)
            return e;
        var x = (double)e.Args[0].N / e.Args[0].D;
        double? y = e.Text switch
        {
            "sin" => Math.Sin(x),
            "cos" => Math.Cos(x),
            "tan" => Math.Tan(x),
            "exp" => Math.Exp(x),
            "log" when x > 0 => Math.Log(x),
            "sqrt" when x >= 0 => Math.Sqrt(x),
            "abs" => Math.Abs(x),
            "asin" when x is >= -1 and <= 1 => Math.Asin(x),
            "acos" when x is >= -1 and <= 1 => Math.Acos(x),
            "atan" => Math.Atan(x),
            "atanh" when x is > -1 and < 1 => Math.Atanh(x),
            "sinh" => Math.Sinh(x),
            "cosh" => Math.Cosh(x),
            "tanh" => Math.Tanh(x),
            "heaviside" => x > 0 ? 1 : x < 0 ? 0 : 0.5,
            "dirac" => 0,
            _ => null,
        };
        if (y is null || !double.IsFinite(y.Value))
            return e;
        if (Math.Abs(y.Value) < 1e-12)
            return Num(0);
        if (Math.Abs(y.Value - 1) < 1e-12)
            return Num(1);
        if (Math.Abs(y.Value + 1) < 1e-12)
            return Num(-1);
        if (Math.Abs(y.Value - 0.5) < 1e-12)
            return Num(1, 2);
        return e;
    }

    private static void CollectAdd(E e, List<E> terms, int sign)
    {
        if (e.Kind == K.Add)
        {
            CollectAdd(e.Left!, terms, sign);
            CollectAdd(e.Right!, terms, sign);
            return;
        }

        if (e.Kind == K.Neg)
        {
            CollectAdd(e.Left!, terms, -sign);
            return;
        }

        terms.Add(sign < 0 ? Neg(e) : e);
    }

    private static E Sum(List<E> terms)
    {
        long constantN = 0;
        long constantD = 1;
        var grouped = new List<(long N, long D, E Body)>();
        foreach (var term in terms)
        {
            SplitTerm(term, out var n, out var d, out var body);
            if (body is null)
            {
                constantN = constantN * d + n * constantD;
                constantD *= d;
                Norm(ref constantN, ref constantD);
                continue;
            }

            var key = Print(body, 0);
            var found = false;
            for (var i = 0; i < grouped.Count; i++)
            {
                if (Print(grouped[i].Body, 0) != key)
                    continue;
                var gn = grouped[i].N * d + n * grouped[i].D;
                var gd = grouped[i].D * d;
                Norm(ref gn, ref gd);
                grouped[i] = (gn, gd, grouped[i].Body);
                found = true;
                break;
            }

            if (!found)
                grouped.Add((n, d, body));
        }

        E? acc = constantN == 0 ? null : Num(constantN, constantD);
        foreach (var (n, d, body) in grouped)
        {
            if (n == 0)
                continue;
            var piece = n == d ? body : Bin(K.Mul, Num(n, d), body);
            acc = acc is null ? piece : Bin(K.Add, acc, piece);
        }

        return acc ?? Num(0);
    }

    private static void SplitTerm(E e, out long n, out long d, out E? body)
    {
        if (e.Kind == K.Num)
        {
            n = e.N;
            d = e.D;
            body = null;
            return;
        }

        if (e.Kind == K.Neg)
        {
            SplitTerm(e.Left!, out n, out d, out body);
            n = -n;
            return;
        }

        if (e.Kind == K.Mul && e.Left!.Kind == K.Num)
        {
            SplitTerm(e.Right!, out var rn, out var rd, out body);
            n = e.Left.N * rn;
            d = e.Left.D * rd;
            Norm(ref n, ref d);
            return;
        }

        n = 1;
        d = 1;
        body = e;
    }

    private static bool MatchSquare(E e, string function, out E arg, out long n, out long d)
    {
        n = 1;
        d = 1;
        arg = e;
        if (e.Kind == K.Mul && e.Left!.Kind == K.Num)
        {
            n = e.Left.N;
            d = e.Left.D;
            e = e.Right!;
        }

        if (e.Kind == K.Pow && e.Right!.Kind == K.Num && e.Right.N == 2 && e.Right.D == 1
            && e.Left!.Kind == K.Call && e.Left.Text == function && e.Left.Args.Length == 1)
        {
            arg = e.Left.Args[0];
            return true;
        }

        return false;
    }

    private static E ReplaceName(E e, string name, E value)
    {
        if (e.Kind == K.Name)
            return e.Text == name ? Clone(value) : e;
        return Map(e, node => ReplaceName(node, name, value));
    }

    private static E ReplacePrint(E e, string print, E value)
    {
        if (Print(e, 0) == print)
            return Clone(value);
        return Map(e, node => ReplacePrint(node, print, value));
    }

    private static E Map(E e, Func<E, E> kid)
    {
        var copy = Clone(e);
        if (copy.Left is not null)
            copy.Left = kid(copy.Left);
        if (copy.Right is not null)
            copy.Right = kid(copy.Right);
        for (var i = 0; i < copy.Args.Length; i++)
            copy.Args[i] = kid(copy.Args[i]);
        return copy;
    }

    private static E Clone(E e)
    {
        var args = new E[e.Args.Length];
        for (var i = 0; i < args.Length; i++)
            args[i] = Clone(e.Args[i]);
        return new E
        {
            Kind = e.Kind,
            N = e.N,
            D = e.D,
            Text = e.Text,
            Left = e.Left is null ? null : Clone(e.Left),
            Right = e.Right is null ? null : Clone(e.Right),
            Args = args,
        };
    }

    private static bool Mentions(E e, string name)
    {
        if (e.Kind == K.Name && e.Text == name)
            return true;
        if (e.Left is not null && Mentions(e.Left, name))
            return true;
        if (e.Right is not null && Mentions(e.Right, name))
            return true;
        foreach (var arg in e.Args)
        {
            if (Mentions(arg, name))
                return true;
        }

        return false;
    }

    private static void Collect(E e, ISet<string> names)
    {
        if (e.Kind == K.Name)
            names.Add(e.Text);
        if (e.Left is not null)
            Collect(e.Left, names);
        if (e.Right is not null)
            Collect(e.Right, names);
        foreach (var arg in e.Args)
            Collect(arg, names);
    }

    private static bool IsZero(E? e) => e is { Kind: K.Num, N: 0 };
    private static bool IsOne(E? e) => e is { Kind: K.Num, N: > 0 } && e.N == e.D;
    private static bool IsNegOne(E? e) => e is { Kind: K.Num, D: > 0 } && e.N == -e.D;

    private static E Num(long n, long d = 1)
    {
        Norm(ref n, ref d);
        return new E { Kind = K.Num, N = n, D = d };
    }

    private static E Num(double value)
    {
        if (!double.IsFinite(value))
            throw new InvalidOperationException("dsolve produced a non-finite coefficient.");
        var text = value.ToString("G15", CultureInfo.InvariantCulture);
        return Parse(text);
    }

    private static E Name(string text) => new() { Kind = K.Name, Text = text };

    private static E Neg(E e) => new() { Kind = K.Neg, Left = e };

    private static E Call(string name, params E[] args) => new() { Kind = K.Call, Text = name, Args = args };

    private static E Bin(K kind, E left, E right) => new() { Kind = kind, Left = left, Right = right };

    private static void Norm(ref long n, ref long d)
    {
        if (d == 0)
            throw new InvalidOperationException("Division by zero in a symbolic coefficient.");
        if (d < 0)
        {
            n = -n;
            d = -d;
        }

        var g = Gcd(Math.Abs(n), d);
        if (g > 1)
        {
            n /= g;
            d /= g;
        }
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0)
            (a, b) = (b, a % b);
        return a == 0 ? 1 : a;
    }

    private static string Print(E e, int prec)
    {
        switch (e.Kind)
        {
            case K.Num:
                if (e.D == 1)
                    return e.N.ToString(CultureInfo.InvariantCulture);
                if (prec == 0)
                    return e.N.ToString(CultureInfo.InvariantCulture) + "/" + e.D.ToString(CultureInfo.InvariantCulture);
                return "(" + e.N.ToString(CultureInfo.InvariantCulture) + "/" + e.D.ToString(CultureInfo.InvariantCulture) + ")";
            case K.Name:
                return e.Text;
            case K.Neg:
                var inner = Print(e.Left!, 3);
                return prec > 3 ? "-(" + Print(e.Left!, 0) + ")" : "-" + inner;
            case K.Add:
                var add = PrintAdd(e);
                return prec > 1 ? "(" + add + ")" : add;
            case K.Mul:
                var mul = PrintMul(e);
                return prec > 2 ? "(" + mul + ")" : mul;
            case K.Div:
                var div = Print(e.Left!, 3) + "/" + Print(e.Right!, 3);
                return prec > 2 ? "(" + div + ")" : div;
            case K.Pow:
                var pow = Print(e.Left!, 4) + "^" + Print(e.Right!, 4);
                return prec > 3 ? "(" + pow + ")" : pow;
            case K.Call:
                var args = string.Join(",", e.Args.Select(a => Print(a, 0)));
                return e.Text + "(" + args + ")";
            default:
                return "?";
        }
    }

    private static string PrintAdd(E e)
    {
        var terms = new List<E>();
        CollectAdd(e, terms, 1);
        var text = new System.Text.StringBuilder();
        foreach (var term in terms)
        {
            if (IsZero(term))
                continue;
            var body = term.Kind == K.Neg ? term.Left! : term;
            var piece = Print(body, 2);
            if (text.Length == 0)
                text.Append(term.Kind == K.Neg ? "-" + piece : piece);
            else
                text.Append(term.Kind == K.Neg ? "-" + piece : "+" + piece);
        }

        return text.Length == 0 ? "0" : text.ToString();
    }

    private static string PrintMul(E e)
    {
        if (e.Left is { Kind: K.Num } coef && coef.D != 1 && coef.N is 1 or -1 && e.Right is not null)
        {
            var sign = coef.N < 0 ? "-" : "";
            return sign + Print(e.Right, 3) + "/" + coef.D.ToString(CultureInfo.InvariantCulture);
        }

        return Print(e.Left!, 3) + "*" + Print(e.Right!, 3);
    }

    private static E ApplyAssumptions(E e, IReadOnlyDictionary<string, string> assumptions)
    {
        if (e.Left is not null)
            e.Left = ApplyAssumptions(e.Left, assumptions);
        if (e.Right is not null)
            e.Right = ApplyAssumptions(e.Right, assumptions);
        for (var i = 0; i < e.Args.Length; i++)
            e.Args[i] = ApplyAssumptions(e.Args[i], assumptions);
        if (e.Kind == K.Call && e.Text == "sqrt" && e.Args.Length == 1 && IsVarSquare(e.Args[0], e.Args[0].Left?.Text ?? ""))
        {
            var name = e.Args[0].Left!.Text;
            if (assumptions.TryGetValue(name, out var kind) && kind == "positive")
                return Name(name);
            if (assumptions.TryGetValue(name, out kind) && kind == "real")
                return Call("abs", Name(name));
        }

        return e;
    }

    private static void Accumulate(E e, string variable, double scale, List<double> coef)
    {
        if (e.Kind == K.Add)
        {
            Accumulate(e.Left!, variable, scale, coef);
            Accumulate(e.Right!, variable, scale, coef);
            return;
        }

        if (e.Kind == K.Neg)
        {
            Accumulate(e.Left!, variable, -scale, coef);
            return;
        }

        var power = 0;
        var coeff = scale;
        if (e.Kind == K.Num)
            coeff *= (double)e.N / e.D;
        else if (e.Kind == K.Name && e.Text == variable)
            power = 1;
        else if (e.Kind == K.Pow && e.Left is { Kind: K.Name } && e.Left.Text == variable && e.Right is { Kind: K.Num, D: 1 })
            power = (int)e.Right.N;
        else if (e.Kind == K.Mul && e.Left is { Kind: K.Num })
        {
            Accumulate(e.Right!, variable, scale * ((double)e.Left.N / e.Left.D), coef);
            return;
        }
        else if (e.Kind == K.Name)
            throw new InvalidOperationException("solve only accepts a polynomial in " + variable + ".");
        else
            throw new InvalidOperationException("solve only accepts a polynomial in " + variable + ".");
        if (power < 0 || power > 12)
            throw new InvalidOperationException("solve degree must be from 1 to 12.");
        while (coef.Count <= power)
            coef.Add(0);
        coef[power] += coeff;
    }

    private static System.Numerics.Complex[] QuadraticRoots(double b, double c)
    {
        var disc = b * b - 4 * c;
        if (disc >= 0)
        {
            var root = Math.Sqrt(disc);
            return [new System.Numerics.Complex((-b + root) / 2, 0), new System.Numerics.Complex((-b - root) / 2, 0)];
        }

        var imag = Math.Sqrt(-disc) / 2;
        var real = -b / 2;
        return [new System.Numerics.Complex(real, imag), new System.Numerics.Complex(real, -imag)];
    }

    private static System.Numerics.Complex[] DurandKerner(double[] monic)
    {
        var degree = monic.Length - 1;
        var roots = new System.Numerics.Complex[degree];
        for (var i = 0; i < degree; i++)
            roots[i] = System.Numerics.Complex.FromPolarCoordinates(0.4 + 0.6 * i, 0.7 + i * 2 * Math.PI / degree);
        for (var iter = 0; iter < 80; iter++)
        {
            for (var i = 0; i < degree; i++)
            {
                var value = Horner(monic, roots[i]);
                var denom = System.Numerics.Complex.One;
                for (var j = 0; j < degree; j++)
                {
                    if (j != i)
                        denom *= roots[i] - roots[j];
                }

                if (denom.Magnitude < 1e-14)
                    continue;
                roots[i] -= value / denom;
            }
        }

        return roots;
    }

    private static System.Numerics.Complex Horner(double[] monic, System.Numerics.Complex z)
    {
        var value = new System.Numerics.Complex(monic[^1], 0);
        for (var i = monic.Length - 2; i >= 0; i--)
            value = value * z + monic[i];
        return value;
    }

    private static string FormatRoot(System.Numerics.Complex value)
    {
        var real = SnapCoef(value.Real);
        var imag = SnapCoef(value.Imaginary);
        if (Math.Abs(imag) <= 1e-8 * (1 + Math.Abs(real)))
            return FormatReal(real);
        var left = FormatReal(real);
        var right = FormatReal(Math.Abs(imag));
        return imag < 0 ? left + "-" + right + "*1i" : left + "+" + right + "*1i";
    }

    private static string FormatReal(double value)
    {
        var snapped = SnapCoef(value);
        if (Math.Abs(snapped - Math.Round(snapped)) < 1e-9 && Math.Abs(snapped) <= 12)
            return ((long)Math.Round(snapped)).ToString(CultureInfo.InvariantCulture);
        return snapped.ToString("G12", CultureInfo.InvariantCulture);
    }

    private static E Parse(string text)
    {
        var parser = new Parser(text);
        var node = parser.ParseAdd();
        parser.Skip();
        if (!parser.End)
            throw new InvalidOperationException("Cannot parse symbolic expression '" + text + "'.");
        return node;
    }

    private sealed class Parser(string text)
    {
        private int _i;

        public bool End => _i >= text.Length;

        public void Skip()
        {
            while (_i < text.Length && char.IsWhiteSpace(text[_i]))
                _i++;
        }

        public E ParseAdd()
        {
            var left = ParseMul();
            while (true)
            {
                Skip();
                if (Eat('+'))
                    left = Bin(K.Add, left, ParseMul());
                else if (Eat('-'))
                    left = Bin(K.Add, left, Neg(ParseMul()));
                else
                    return left;
            }
        }

        private E ParseMul()
        {
            var left = ParseUnary();
            while (true)
            {
                Skip();
                if (Eat('*'))
                    left = Bin(K.Mul, left, ParseUnary());
                else if (Eat('/'))
                    left = Bin(K.Div, left, ParseUnary());
                else
                    return left;
            }
        }

        private E ParseUnary()
        {
            Skip();
            if (Eat('+'))
                return ParseUnary();
            if (Eat('-'))
                return Neg(ParseUnary());
            return ParsePower();
        }

        /// <summary>Power binds tighter than unary minus, matching MATLAB, so -x^2 is the negation of x^2. The right operand still accepts a sign, so x^-2 parses.</summary>
        private E ParsePower()
        {
            var left = ParsePrimary();
            Skip();
            if (!Eat('^'))
                return left;
            return Bin(K.Pow, left, ParseUnary());
        }

        private E ParsePrimary()
        {
            Skip();
            if (Eat('('))
            {
                var inner = ParseAdd();
                Skip();
                if (!Eat(')'))
                    throw new InvalidOperationException("Missing ')' in a symbolic expression.");
                return inner;
            }

            if (_i < text.Length && (char.IsDigit(text[_i]) || text[_i] == '.'))
                return ParseNumber();
            if (_i < text.Length && (char.IsLetter(text[_i]) || text[_i] == '_'))
            {
                var start = _i;
                while (_i < text.Length && (char.IsLetterOrDigit(text[_i]) || text[_i] == '_'))
                    _i++;
                var name = text[start.._i];
                Skip();
                if (!Eat('('))
                    return Name(name);
                var args = new List<E>();
                Skip();
                if (!Eat(')'))
                {
                    while (true)
                    {
                        args.Add(ParseAdd());
                        Skip();
                        if (Eat(')'))
                            break;
                        if (!Eat(','))
                            throw new InvalidOperationException("Missing ',' in " + name + "(...).");
                    }
                }

                return new E { Kind = K.Call, Text = name, Args = args.ToArray() };
            }

            throw new InvalidOperationException("Cannot parse symbolic expression '" + text + "'.");
        }

        private E ParseNumber()
        {
            var start = _i;
            while (_i < text.Length && char.IsDigit(text[_i]))
                _i++;
            var scale = 0;
            if (_i < text.Length && text[_i] == '.')
            {
                _i++;
                var frac = _i;
                while (_i < text.Length && char.IsDigit(text[_i]))
                    _i++;
                scale = _i - frac;
            }

            var exp = 0;
            if (_i < text.Length && text[_i] is 'e' or 'E')
            {
                _i++;
                var sign = 1;
                if (_i < text.Length && text[_i] is '+' or '-')
                {
                    if (text[_i] == '-')
                        sign = -1;
                    _i++;
                }

                var expStart = _i;
                while (_i < text.Length && char.IsDigit(text[_i]))
                    _i++;
                exp = sign * int.Parse(text[expStart.._i], CultureInfo.InvariantCulture);
            }

            var digits = text[start.._i].Replace(".", "", StringComparison.Ordinal).TrimEnd('e', 'E');
            var cut = digits.IndexOfAny(['e', 'E']);
            if (cut >= 0)
                digits = digits[..cut];
            if (digits.Length == 0)
                digits = "0";
            var n = long.Parse(digits, CultureInfo.InvariantCulture);
            var d = 1L;
            var tens = scale - exp;
            if (tens > 0)
            {
                for (var k = 0; k < tens; k++)
                    d *= 10;
            }
            else
            {
                for (var k = 0; k < -tens; k++)
                    n *= 10;
            }

            return Num(n, d);
        }

        private bool Eat(char ch)
        {
            if (_i < text.Length && text[_i] == ch)
            {
                _i++;
                return true;
            }

            return false;
        }
    }

    private readonly struct Dec(BigInteger mantissa, int scale)
    {
        public BigInteger M { get; } = mantissa;
        public int S { get; } = scale;
    }

    private static Dec EvalDec(E e, int scale) => e.Kind switch
    {
        K.Num => FromRational(e.N, e.D, scale),
        K.Name when e.Text == "pi" => Pi(scale),
        K.Neg => Neg(EvalDec(e.Left!, scale), scale),
        K.Add => Add(EvalDec(e.Left!, scale), EvalDec(e.Right!, scale), scale),
        K.Mul => Mul(EvalDec(e.Left!, scale), EvalDec(e.Right!, scale), scale),
        K.Div => Divide(EvalDec(e.Left!, scale), EvalDec(e.Right!, scale), scale),
        K.Pow => Pow(EvalDec(e.Left!, scale), e.Right!, scale),
        K.Call => EvalCall(e, scale),
        _ => throw new InvalidOperationException("vpa requires a constant expression."),
    };

    private static Dec EvalCall(E e, int scale)
    {
        if (e.Args.Length != 1)
            throw new InvalidOperationException("vpa has no rule for " + e.Text + ".");
        var arg = EvalDec(e.Args[0], scale);
        return e.Text switch
        {
            "sqrt" => Sqrt(arg, scale),
            "exp" => Exp(arg, scale),
            "log" => Log(arg, scale),
            "sin" => Sin(arg, scale),
            "cos" => Cos(arg, scale),
            "abs" => new Dec(BigInteger.Abs(arg.M), arg.S),
            "atan" => Atan(arg, scale),
            _ => throw new InvalidOperationException("vpa has no rule for " + e.Text + "."),
        };
    }

    private static Dec FromRational(long n, long d, int scale)
    {
        var num = new BigInteger(n) * BigInteger.Pow(10, scale);
        var den = new BigInteger(Math.Abs(d));
        if (d < 0)
            num = -num;
        return DivideRound(num, den, scale);
    }

    private static Dec DivideRound(BigInteger num, BigInteger den, int scale)
    {
        if (den.IsZero)
            throw new InvalidOperationException("vpa division by zero.");
        var neg = num.Sign * den.Sign < 0;
        num = BigInteger.Abs(num);
        den = BigInteger.Abs(den);
        var q = BigInteger.DivRem(num, den, out var r);
        if (r * 2 >= den)
            q += 1;
        return new Dec(neg ? -q : q, scale);
    }

    private static Dec Add(Dec a, Dec b, int scale)
    {
        var left = a.M;
        var right = b.M;
        if (a.S < b.S)
            left *= BigInteger.Pow(10, b.S - a.S);
        else if (b.S < a.S)
            right *= BigInteger.Pow(10, a.S - b.S);
        var s = Math.Max(a.S, b.S);
        return Rescale(new Dec(left + right, s), scale);
    }

    private static Dec Neg(Dec a, int scale) => Rescale(new Dec(-a.M, a.S), scale);

    private static Dec Mul(Dec a, Dec b, int scale) => Rescale(new Dec(a.M * b.M, a.S + b.S), scale);

    private static Dec Divide(Dec a, Dec b, int scale)
    {
        var num = a.M * BigInteger.Pow(10, scale + b.S);
        var den = b.M * BigInteger.Pow(10, a.S);
        return DivideRound(num, den, scale);
    }

    private static Dec Rescale(Dec a, int scale)
    {
        if (a.S == scale)
            return a;
        if (a.S > scale)
            return DivideRound(a.M, BigInteger.Pow(10, a.S - scale), scale);
        return new Dec(a.M * BigInteger.Pow(10, scale - a.S), scale);
    }

    private static Dec Pow(Dec basis, E exp, int scale)
    {
        if (exp.Kind == K.Num && exp.D == 1 && exp.N >= 0 && exp.N <= 40)
        {
            var acc = FromRational(1, 1, scale);
            for (long k = 0; k < exp.N; k++)
                acc = Mul(acc, basis, scale);
            return acc;
        }

        if (exp.Kind == K.Num && exp.D != 0)
            return Exp(Mul(EvalDec(exp, scale), Log(basis, scale), scale), scale);
        throw new InvalidOperationException("vpa could not evaluate this power.");
    }

    private static Dec Pi(int scale)
    {
        var one = FromRational(1, 1, scale);
        var a = Atan(Divide(one, FromRational(5, 1, scale), scale), scale);
        var b = Atan(Divide(one, FromRational(239, 1, scale), scale), scale);
        return Add(Mul(FromRational(16, 1, scale), a, scale), Neg(Mul(FromRational(4, 1, scale), b, scale), scale), scale);
    }

    private static Dec Atan(Dec x, int scale)
    {
        var ax = new Dec(BigInteger.Abs(x.M), x.S);
        if (Compare(ax, FromRational(1, 1, scale)) > 0)
        {
            var reduced = Atan(Divide(FromRational(1, 1, scale), ax, scale), scale);
            var half = Add(Pi(scale), Neg(Mul(FromRational(2, 1, scale), reduced, scale), scale), scale);
            // pi/2 - atan(1/x)
            var result = Divide(Add(Pi(scale), Neg(Mul(FromRational(2, 1, scale), reduced, scale), scale), scale), FromRational(2, 1, scale), scale);
            _ = half;
            return x.M.Sign < 0 ? Neg(result, scale) : result;
        }

        var x2 = Mul(x, x, scale);
        var term = x;
        var sum = x;
        for (var k = 1; k < scale + 20; k++)
        {
            term = Mul(term, x2, scale);
            var piece = Divide(term, FromRational(2L * k + 1, 1, scale), scale);
            sum = k % 2 == 1 ? Add(sum, Neg(piece, scale), scale) : Add(sum, piece, scale);
            if (piece.M.IsZero)
                break;
        }

        return sum;
    }

    private static Dec Sqrt(Dec x, int scale)
    {
        if (x.M.Sign < 0)
            throw new InvalidOperationException("vpa square root of a negative number.");
        if (x.M.IsZero)
            return x;
        var guess = FromRational(1, 1, scale);
        for (var k = 0; k < scale + 8; k++)
        {
            var next = Divide(Add(guess, Divide(x, guess, scale), scale), FromRational(2, 1, scale), scale);
            if (next.M == guess.M)
                return next;
            guess = next;
        }

        return guess;
    }

    private static Dec Exp(Dec x, int scale)
    {
        if (Compare(new Dec(BigInteger.Abs(x.M), x.S), FromRational(1, 1, scale)) > 0)
        {
            var half = Exp(Divide(x, FromRational(2, 1, scale), scale), scale);
            return Mul(half, half, scale);
        }

        var term = FromRational(1, 1, scale);
        var sum = term;
        for (var k = 1; k < scale + 20; k++)
        {
            term = Divide(Mul(term, x, scale), FromRational(k, 1, scale), scale);
            sum = Add(sum, term, scale);
            if (term.M.IsZero)
                break;
        }

        return sum;
    }

    private static Dec Log(Dec x, int scale)
    {
        if (x.M.Sign <= 0)
            throw new InvalidOperationException("vpa log of a non-positive number.");
        var one = FromRational(1, 1, scale);
        var y = FromRational(0, 1, scale);
        for (var k = 0; k < scale + 8; k++)
        {
            var next = Add(y, Divide(Add(x, Neg(Exp(y, scale), scale), scale), Exp(y, scale), scale), scale);
            if (next.M == y.M)
                return next;
            y = next;
        }

        _ = one;
        return y;
    }

    private static Dec Sin(Dec x, int scale) => SinCos(x, scale, sine: true);
    private static Dec Cos(Dec x, int scale) => SinCos(x, scale, sine: false);

    private static Dec SinCos(Dec x, int scale, bool sine)
    {
        var twoPi = Mul(FromRational(2, 1, scale), Pi(scale), scale);
        var turns = Divide(x, twoPi, scale);
        var whole = turns.M / BigInteger.Pow(10, turns.S);
        var frac = Add(turns, Neg(new Dec(whole * BigInteger.Pow(10, turns.S), turns.S), scale), scale);
        x = Mul(frac, twoPi, scale);
        var term = sine ? x : FromRational(1, 1, scale);
        var sum = term;
        var x2 = Mul(x, x, scale);
        for (var k = 1; k < scale + 15; k++)
        {
            var den = sine ? (2 * k) * (2 * k + 1) : (2 * k - 1) * (2 * k);
            term = Divide(Mul(term, x2, scale), FromRational(den, 1, scale), scale);
            sum = k % 2 == 1 ? Add(sum, Neg(term, scale), scale) : Add(sum, term, scale);
            if (term.M.IsZero)
                break;
        }

        return sum;
    }

    private static int Compare(Dec a, Dec b)
    {
        var d = Add(a, Neg(b, Math.Max(a.S, b.S)), Math.Max(a.S, b.S));
        return d.M.Sign;
    }

    private static string Format(Dec value, int digits)
    {
        if (value.M.IsZero)
            return "0";
        var neg = value.M.Sign < 0;
        var digitsAll = BigInteger.Abs(value.M).ToString(CultureInfo.InvariantCulture);
        var exponent = digitsAll.Length - 1 - value.S;
        if (digitsAll.Length > digits)
        {
            var roundUp = digitsAll[digits] >= '5';
            digitsAll = digitsAll[..digits];
            if (roundUp)
            {
                var rounded = BigInteger.Parse(digitsAll, CultureInfo.InvariantCulture) + 1;
                digitsAll = rounded.ToString(CultureInfo.InvariantCulture);
                if (digitsAll.Length > digits)
                {
                    digitsAll = digitsAll[..digits];
                    exponent++;
                }
            }
        }

        var body = new System.Text.StringBuilder();
        if (exponent >= 0 && exponent < digits)
        {
            var whole = Math.Min(exponent + 1, digitsAll.Length);
            body.Append(digitsAll[..whole]);
            if (whole < exponent + 1)
                body.Append('0', exponent + 1 - whole);
            var frac = digitsAll.Length > whole ? digitsAll[whole..] : "";
            if (frac.Length > 0)
            {
                body.Append('.');
                body.Append(frac);
            }
        }
        else if (exponent < 0 && exponent > -8)
        {
            body.Append("0.");
            body.Append('0', -exponent - 1);
            body.Append(digitsAll);
        }
        else
        {
            body.Append(digitsAll[0]);
            if (digitsAll.Length > 1)
            {
                body.Append('.');
                body.Append(digitsAll.AsSpan(1));
            }

            body.Append('e');
            body.Append(exponent.ToString(CultureInfo.InvariantCulture));
        }

        var rendered = body.ToString().TrimEnd('0').TrimEnd('.');
        if (rendered.Length == 0 || rendered[0] == 'e')
            rendered = "0";
        return neg ? "-" + rendered : rendered;
    }
}
