namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>Double-precision polynomial model that forwards to <see cref="PolynomialModel{T}"/> of <see cref="double"/>.</summary>
public sealed class PolynomialModelFp64
{
    readonly PolynomialModel<double> _model;

    PolynomialModelFp64(PolynomialModel<double> model) => _model = model;

    /// <summary>Estimator name.</summary>
    public string Kind => _model.Kind;

    /// <summary>Monic autoregressive polynomial.</summary>
    public double[] A => _model.A;

    /// <summary>Input polynomial.</summary>
    public double[] B => _model.B;

    /// <summary>Moving-average polynomial.</summary>
    public double[] C => _model.C;

    /// <summary>Noise-denominator polynomial.</summary>
    public double[] D => _model.D;

    /// <summary>Input-denominator polynomial.</summary>
    public double[] F => _model.F;

    /// <summary>Input delay in samples.</summary>
    public int Delay => _model.Delay;

    /// <summary>Fits an ARX model.</summary>
    public static PolynomialModelFp64 Arx(IdDataFp64 data, int na, int nb, int nk = 1, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new PolynomialModelFp64(PolynomialModel<double>.Arx(data.ToGeneric(), na, nb, nk, context));
    }

    /// <summary>Fits an ARMAX model.</summary>
    public static PolynomialModelFp64 Armax(IdDataFp64 data, int na, int nb, int nc, int nk = 1, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new PolynomialModelFp64(PolynomialModel<double>.Armax(data.ToGeneric(), na, nb, nc, nk, context));
    }

    /// <summary>Fits an output-error model.</summary>
    public static PolynomialModelFp64 Oe(IdDataFp64 data, int nb, int nf, int nk = 1, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new PolynomialModelFp64(PolynomialModel<double>.Oe(data.ToGeneric(), nb, nf, nk, context));
    }

    /// <summary>Fits a Box-Jenkins model.</summary>
    public static PolynomialModelFp64 Bj(IdDataFp64 data, int nb, int nc, int nd, int nf, int nk = 1, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new PolynomialModelFp64(PolynomialModel<double>.Bj(data.ToGeneric(), nb, nc, nd, nf, nk, context));
    }

    /// <summary>Simulates the model.</summary>
    public double[] Simulate(IdDataFp64 data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return _model.Simulate(data.ToGeneric());
    }

    /// <summary>Returns the generic model.</summary>
    public PolynomialModel<double> ToGeneric() => _model;

    /// <summary>Wraps an existing generic model.</summary>
    public static PolynomialModelFp64 FromGeneric(PolynomialModel<double> model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new PolynomialModelFp64(model);
    }
}
