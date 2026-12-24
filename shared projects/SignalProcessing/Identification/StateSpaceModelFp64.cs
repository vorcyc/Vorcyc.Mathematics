namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>Double-precision state-space model that forwards to <see cref="StateSpaceModel{T}"/> of <see cref="double"/>.</summary>
public sealed class StateSpaceModelFp64
{
    readonly StateSpaceModel<double> _model;

    /// <summary>Stores the four matrices.</summary>
    public StateSpaceModelFp64(double[,] a, double[,] b, double[,] c, double[,] d)
    {
        _model = new StateSpaceModel<double>(a, b, c, d);
    }

    StateSpaceModelFp64(StateSpaceModel<double> model) => _model = model;

    /// <summary>State transition.</summary>
    public double[,] A => _model.A;

    /// <summary>Input matrix.</summary>
    public double[,] B => _model.B;

    /// <summary>Output matrix.</summary>
    public double[,] C => _model.C;

    /// <summary>Direct term.</summary>
    public double[,] D => _model.D;

    /// <summary>State dimension.</summary>
    public int Order => _model.Order;

    /// <summary>Fits a subspace model.</summary>
    public static StateSpaceModelFp64 N4Sid(IdDataFp64 data, int order, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new StateSpaceModelFp64(StateSpaceModel<double>.N4Sid(data.ToGeneric(), order, context));
    }

    /// <summary>Simulates the model.</summary>
    public double[] Simulate(IdDataFp64 data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return _model.Simulate(data.ToGeneric());
    }

    /// <summary>Returns the generic model.</summary>
    public StateSpaceModel<double> ToGeneric() => _model;

    /// <summary>Wraps an existing generic model.</summary>
    public static StateSpaceModelFp64 FromGeneric(StateSpaceModel<double> model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new StateSpaceModelFp64(model);
    }
}
