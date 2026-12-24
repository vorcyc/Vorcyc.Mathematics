using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>Samples of an ODE solution. States are indexed as [step][component].</summary>
/// <typeparam name="T">Floating-point type of the sample times and the state.</typeparam>
public sealed class OdeSolution<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Sample times, in the order produced by the integrator.</summary>
    public required T[] Time { get; init; }

    /// <summary>State at each sample. <c>States[i]</c> is the state at <see cref="Time"/>[i].</summary>
    public required T[][] States { get; init; }
}
