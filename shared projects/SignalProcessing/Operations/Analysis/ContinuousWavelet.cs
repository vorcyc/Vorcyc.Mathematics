namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>
/// Mother wavelets used by the continuous wavelet transform.
/// Each wavelet is scaled so its L2 norm is one. The admissibility constant is cached per parameter.
/// </summary>
static class ContinuousWavelet
{
    const double BumpCenter = 5;
    const double BumpWidth = 0.6;
    static readonly object Gate = new();
    static readonly Dictionary<string, double> Norms = new(StringComparer.Ordinal);
    static readonly Dictionary<string, double> Constants = new(StringComparer.Ordinal);
    static double[]? _bumpTime;
    static double[]? _bumpReal;
    static double[]? _bumpImag;
    static readonly Dictionary<string, (double[] Time, double[] Real, double[] Imag)> MorseCache = new(StringComparer.Ordinal);

    public readonly record struct Spec(string Name, double Parameter, double Gamma = 3);

    public static Spec Parse(string? wavelet, double? parameter)
    {
        string name = (wavelet ?? "morlet").Trim().ToLowerInvariant() switch
        {
            "mexh" or "mexicanhat" => "mexicanhat",
            "paul" => "paul",
            "dog" or "gaus" => "dog",
            "bump" => "bump",
            "morse" => "morse",
            _ => "morlet",
        };
        double value = parameter ?? name switch
        {
            "paul" => 4,
            "dog" => 2,
            "morlet" => 6,
            "morse" => 60,
            _ => 0,
        };
        if (name is "paul" or "dog")
            value = Math.Clamp(Math.Round(value), 1, 8);
        if (name == "morlet")
            value = Math.Clamp(value, 1, 20);
        if (name == "morse")
            value = Math.Clamp(value, 1, 120);
        return new Spec(name, value, name == "morse" ? 3 : 0);
    }

    public static int Radius(Spec spec) => spec.Name switch
    {
        "paul" => 16,
        "bump" or "morse" => 30,
        _ => 8,
    };

    public static double CenterFrequency(Spec spec) => spec.Name switch
    {
        "mexicanhat" => 0.25,
        "paul" => 0.5,
        "dog" => 0.2,
        "bump" => BumpCenter / (2 * Math.PI),
        "morse" => MorsePeak(spec) / (2 * Math.PI),
        _ => 0.8125,
    };

    public static (double Real, double Imag) Evaluate(double time, Spec spec)
    {
        double scale = Normalization(spec);
        var raw = Raw(time, spec);
        return (raw.Real * scale, raw.Imag * scale);
    }

    public static double Admissibility(Spec spec)
    {
        string key = Key(spec);
        lock (Gate)
        {
            if (Constants.TryGetValue(key, out double cached))
                return cached;
            double scale = NormalizationUnlocked(spec);
            double sum = 0;
            const double step = 0.1;
            for (double omega = -36; omega <= 36; omega += step)
            {
                if (Math.Abs(omega) < 0.08)
                    continue;
                var transform = FourierUnlocked(spec, omega, scale);
                sum += (transform.Real * transform.Real + transform.Imag * transform.Imag) / Math.Abs(omega) * step;
            }

            if (sum < 1e-8)
                sum = 1;
            Constants[key] = sum;
            return sum;
        }
    }

    static double Normalization(Spec spec)
    {
        lock (Gate)
            return NormalizationUnlocked(spec);
    }

    static double NormalizationUnlocked(Spec spec)
    {
        string key = Key(spec);
        if (Norms.TryGetValue(key, out double cached))
            return cached;
        EnsureBump();
        const double limit = 40;
        const double step = 0.05;
        double energy = 0;
        for (double time = -limit; time <= limit; time += step)
        {
            var value = Raw(time, spec);
            energy += (value.Real * value.Real + value.Imag * value.Imag) * step;
        }

        double scale = energy > 1e-18 ? 1 / Math.Sqrt(energy) : 1;
        Norms[key] = scale;
        return scale;
    }

    static (double Real, double Imag) FourierUnlocked(Spec spec, double omega, double scale)
    {
        const double limit = 40;
        const double step = 0.05;
        double real = 0;
        double imag = 0;
        for (double time = -limit; time <= limit; time += step)
        {
            var value = Raw(time, spec);
            double cosine = Math.Cos(omega * time);
            double sine = Math.Sin(omega * time);
            real += (value.Real * cosine + value.Imag * sine) * scale * step;
            imag += (value.Imag * cosine - value.Real * sine) * scale * step;
        }

        return (real, imag);
    }

    static (double Real, double Imag) Raw(double time, Spec spec) => spec.Name switch
    {
        "mexicanhat" => MexicanHat(time),
        "paul" => Paul(time, (int)spec.Parameter),
        "dog" => Dog(time, (int)spec.Parameter),
        "bump" => Bump(time),
        "morse" => Morse(time, spec),
        _ => Morlet(time, spec.Parameter),
    };

    static double MorsePeak(Spec spec)
    {
        double gamma = spec.Gamma <= 0 ? 3 : spec.Gamma;
        double beta = spec.Parameter / gamma;
        return Math.Pow(Math.Max(beta, 1e-6) / gamma, 1 / gamma);
    }

    static (double Real, double Imag) Morse(double time, Spec spec)
    {
        var table = MorseTable(spec);
        double[] times = table.Time;
        if (time <= times[0] || time >= times[^1])
            return (0, 0);
        double step = times[1] - times[0];
        int index = (int)((time - times[0]) / step);
        if (index >= times.Length - 1)
            index = times.Length - 2;
        double fraction = (time - times[index]) / step;
        double real = table.Real[index] + (table.Real[index + 1] - table.Real[index]) * fraction;
        double imag = table.Imag[index] + (table.Imag[index + 1] - table.Imag[index]) * fraction;
        return (real, imag);
    }

    static (double[] Time, double[] Real, double[] Imag) MorseTable(Spec spec)
    {
        string key = Key(spec);
        lock (Gate)
        {
            if (MorseCache.TryGetValue(key, out var cached))
                return cached;
            double gamma = spec.Gamma <= 0 ? 3 : spec.Gamma;
            double beta = spec.Parameter / gamma;
            const int count = 801;
            const double limit = 40;
            double timeStep = 2 * limit / (count - 1);
            var times = new double[count];
            var real = new double[count];
            var imag = new double[count];
            const int panels = 240;
            const double omegaLimit = 24;
            double omegaStep = omegaLimit / panels;
            for (int sample = 0; sample < count; sample++)
            {
                double time = -limit + sample * timeStep;
                times[sample] = time;
                double sumReal = 0;
                double sumImag = 0;
                for (int panel = 1; panel <= panels; panel++)
                {
                    double omega = panel * omegaStep;
                    double spectrum = Math.Pow(omega, beta) * Math.Exp(-Math.Pow(omega, gamma));
                    double weight = panel == panels ? 0.5 : 1;
                    sumReal += spectrum * Math.Cos(omega * time) * weight;
                    sumImag += spectrum * Math.Sin(omega * time) * weight;
                }

                real[sample] = sumReal * omegaStep / (2 * Math.PI);
                imag[sample] = sumImag * omegaStep / (2 * Math.PI);
            }

            var table = (times, real, imag);
            MorseCache[key] = table;
            return table;
        }
    }

    static (double Real, double Imag) Morlet(double time, double center)
    {
        double envelope = Math.Pow(Math.PI, -0.25) * Math.Exp(-0.5 * time * time);
        double correction = Math.Exp(-0.5 * center * center);
        return (envelope * (Math.Cos(center * time) - correction), envelope * Math.Sin(center * time));
    }

    static (double Real, double Imag) MexicanHat(double time)
    {
        double constant = 2 / (Math.Sqrt(3) * Math.Pow(Math.PI, 0.25));
        return (constant * (1 - time * time) * Math.Exp(-0.5 * time * time), 0);
    }

    static (double Real, double Imag) Paul(double time, int order)
    {
        double radius = Math.Sqrt(1 + time * time);
        double angle = Math.Atan2(-time, 1) * -(order + 1);
        double magnitude = Math.Pow(radius, -(order + 1));
        double kernelReal = magnitude * Math.Cos(angle);
        double kernelImag = magnitude * Math.Sin(angle);
        double unitReal = Math.Cos(order * Math.PI / 2);
        double unitImag = Math.Sin(order * Math.PI / 2);
        double factor = Math.Pow(2, order) * Factorial(order) / Math.Sqrt(Math.PI * Factorial(2 * order));
        return (factor * (unitReal * kernelReal - unitImag * kernelImag), factor * (unitReal * kernelImag + unitImag * kernelReal));
    }

    static (double Real, double Imag) Dog(double time, int order)
    {
        double sign = (order & 1) == 0 ? 1 : -1;
        return (sign * Hermite(order, time) * Math.Exp(-0.5 * time * time), 0);
    }

    static double Hermite(int order, double time)
    {
        if (order == 0)
            return 1;
        if (order == 1)
            return time;
        double previous = 1;
        double current = time;
        for (int degree = 1; degree < order; degree++)
        {
            double next = time * current - degree * previous;
            previous = current;
            current = next;
        }

        return current;
    }

    static (double Real, double Imag) Bump(double time)
    {
        EnsureBump();
        double[] times = _bumpTime!;
        if (time <= times[0] || time >= times[^1])
            return (0, 0);
        double step = times[1] - times[0];
        int index = (int)((time - times[0]) / step);
        if (index >= times.Length - 1)
            index = times.Length - 2;
        double fraction = (time - times[index]) / step;
        double real = _bumpReal![index] + (_bumpReal[index + 1] - _bumpReal[index]) * fraction;
        double imag = _bumpImag![index] + (_bumpImag[index + 1] - _bumpImag[index]) * fraction;
        return (real, imag);
    }

    static void EnsureBump()
    {
        if (_bumpTime is not null)
            return;
        const int count = 1601;
        const double limit = 40;
        double step = 2 * limit / (count - 1);
        var times = new double[count];
        var real = new double[count];
        var imag = new double[count];
        double low = BumpCenter - BumpWidth;
        double high = BumpCenter + BumpWidth;
        const int panels = 240;
        double omegaStep = (high - low) / panels;
        for (int sample = 0; sample < count; sample++)
        {
            double time = -limit + sample * step;
            times[sample] = time;
            double sumReal = 0;
            double sumImag = 0;
            for (int panel = 0; panel <= panels; panel++)
            {
                double omega = low + panel * omegaStep;
                double unit = (omega - BumpCenter) / BumpWidth;
                double spectrum = Math.Exp(1 - 1 / (1 - unit * unit));
                double weight = panel == 0 || panel == panels ? 0.5 : 1;
                sumReal += spectrum * Math.Cos(omega * time) * weight;
                sumImag += spectrum * Math.Sin(omega * time) * weight;
            }

            real[sample] = sumReal * omegaStep / (2 * Math.PI);
            imag[sample] = sumImag * omegaStep / (2 * Math.PI);
        }

        _bumpTime = times;
        _bumpReal = real;
        _bumpImag = imag;
    }

    static double Factorial(int value)
    {
        double result = 1;
        for (int factor = 2; factor <= value; factor++)
            result *= factor;
        return result;
    }

    static string Key(Spec spec) => spec.Name + ":" + spec.Parameter.ToString("R");
}
