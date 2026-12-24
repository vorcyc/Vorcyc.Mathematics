using System.Numerics;

namespace Vorcyc.Mathematics.MachineLearning.Distances;

#if NET7_0_OR_GREATER

/// <summary>
/// Similarity function exposed as a static abstract method.
/// </summary>
/// <typeparam name="TSelf">Numeric type of the vectors and of the returned similarity.</typeparam>
public interface ISimilarity<TSelf>
//where TSelf : INumber<TSelf>, IRootFunctions<TSelf>, ITrigonometricFunctions<TSelf>
{
    /// <summary>
    /// Computes the similarity between <paramref name="x"/> and <paramref name="y"/>.
    /// </summary>
    /// <param name="x">The first vector.</param>
    /// <param name="y">The second vector.</param>
    /// <returns>The similarity of <paramref name="x"/> and <paramref name="y"/>.</returns>
    public static abstract TSelf Similarity(TSelf[] x, TSelf[] y);
}


#endif