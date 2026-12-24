//namespace Vorcyc.Mathematics.Framework;

///// <summary>
///// Represents a filter type.
///// </summary>
//public enum FilterType
//{
//    /// <summary>
//    /// No type.
//    /// </summary>
//    None,
//    /// <summary>
//    /// Low-pass filter.
//    /// </summary>
//    LowPass,
//    /// <summary>
//    /// High-pass filter.
//    /// </summary>
//    HighPass,
//    /// <summary>
//    /// Band-pass filter.
//    /// </summary>
//    BandPass,
//    /// <summary>
//    /// Band-stop filter.
//    /// </summary>
//    BandStop,
//    /// <summary>
//    /// All-pass filter.
//    /// </summary>
//    AllPass,
//    /// <summary>
//    /// Notch filter.
//    /// </summary>
//    Notch,
//    /// <summary>
//    /// Peak filter.
//    /// </summary>
//    Peak,
//    /// <summary>
//    /// Low-shelf filter.
//    /// </summary>
//    LowShelf,
//    /// <summary>
//    /// High-shelf filter.
//    /// </summary>
//    HighShelf
//}

///// <summary>
///// Represents a filter design.
///// </summary>
//public enum FilterDesign
//{
//    /// <summary>
//    /// No design.
//    /// </summary>
//    None,
//    /// <summary>
//    /// Chebyshev filter.
//    /// </summary>
//    Chebyshev,
//    /// <summary>
//    /// Butterworth filter.
//    /// </summary>
//    Butterworth,
//    /// <summary>
//    /// Bessel filter.
//    /// </summary>
//    Bessel,
//    /// <summary>
//    /// Elliptic filter.
//    /// </summary>
//    Elliptic,
//    /// <summary>
//    /// Gaussian filter.
//    /// </summary>
//    Gaussian,
//    /// <summary>
//    /// Legendre filter.
//    /// </summary>
//    Legendre,
//    /// <summary>
//    /// Inverse Chebyshev filter.
//    /// </summary>
//    InverseChebyshev,
//    /// <summary>
//    /// Elliptic filter (Cauer).
//    /// </summary>
//    Cauer,
//    /// <summary>
//    /// Thomson filter.
//    /// </summary>
//    Thomson,
//    /// <summary>
//    /// Papoulis filter.
//    /// </summary>
//    Papoulis,
//    /// <summary>
//    /// Linkwitz–Riley filter.
//    /// </summary>
//    LinkwitzRiley,
//    /// <summary>
//    /// Raised-cosine filter.
//    /// </summary>
//    RaisedCosine,
//    /// <summary>
//    /// Kalman filter.
//    /// </summary>
//    Kalman
//}

///// <summary>
///// Represents a filter structure.
///// </summary>
//public enum FilterStructure
//{
//    /// <summary>
//    /// No structure.
//    /// </summary>
//    None,
//    /// <summary>
//    /// Direct form I.
//    /// </summary>
//    DirectFormI,
//    /// <summary>
//    /// Direct form II.
//    /// </summary>
//    DirectFormII,
//    /// <summary>
//    /// Transposed direct form II.
//    /// </summary>
//    TransposedDirectFormII,
//    /// <summary>
//    /// Biquad section.
//    /// </summary>
//    BiQuad,
//    /// <summary>
//    /// Lattice filter.
//    /// </summary>
//    Lattice,
//    /// <summary>
//    /// Cascade filter.
//    /// </summary>
//    Cascade,
//    /// <summary>
//    /// Parallel filter.
//    /// </summary>
//    Parallel,
//    /// <summary>
//    /// Kalman filter.
//    /// </summary>
//    Kalman
//}

///// <summary>
///// Marks a filter class.
///// </summary>
//[AttributeUsage(AttributeTargets.Class, Inherited = false)]
//public class FilterAttribute : Attribute
//{
//    /// <summary>
//    /// Gets the filter type.
//    /// </summary>
//    public FilterType Type { get; }

//    /// <summary>
//    /// Gets the filter design.
//    /// </summary>
//    public FilterDesign Design { get; }

//    /// <summary>
//    /// Gets the filter structure.
//    /// </summary>
//    public FilterStructure Structure { get; }

//    /// <summary>
//    /// Gets the filter description.
//    /// </summary>
//    public string Description { get; }

//    /// <summary>
//    /// Initializes a new <see cref="FilterAttribute"/>.
//    /// </summary>
//    /// <param name="type">Filter type.</param>
//    /// <param name="design">Filter design.</param>
//    /// <param name="structure">Filter structure.</param>
//    /// <param name="description">Filter description.</param>
//    public FilterAttribute(FilterType type = FilterType.None, FilterDesign design = FilterDesign.None, FilterStructure structure = FilterStructure.None, string description = "")
//    {
//        Type = type;
//        Design = design;
//        Structure = structure;
//        Description = description;
//    }
//}
