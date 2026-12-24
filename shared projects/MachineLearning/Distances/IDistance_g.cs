using System.Numerics;
namespace Vorcyc.Mathematics.MachineLearning.Distances;
/// <summary>
/// Distance function exposed as a static abstract method.
/// </summary>
/// <typeparam name="TSelf">Numeric type of the vectors and of the returned distance.</typeparam>
public interface IDistance<TSelf>
    //where TSelf : INumber<TSelf>, IRootFunctions<TSelf>, ITrigonometricFunctions<TSelf>
{
#if NET7_0_OR_GREATER
    /// <summary>
    /// Computes the distance between <paramref name="x"/> and <paramref name="y"/>.
    /// </summary>
    /// <param name="x">The first vector.</param>
    /// <param name="y">The second vector.</param>
    /// <returns>The distance from <paramref name="x"/> to <paramref name="y"/>.</returns>
    public static abstract TSelf Distance(TSelf[] x, TSelf[] y);
#endif
}
