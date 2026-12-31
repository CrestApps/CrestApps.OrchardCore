namespace CrestApps.OrchardCore.Geo.Models;

/// <summary>
/// The kinds of public area an address can lie in.
/// </summary>
public enum AddressAreaKind
{
    /// <summary>
    /// A county, or what stands in for one, such as an independent city.
    /// </summary>
    County,

    /// <summary>
    /// A city, village or borough with a government of its own.
    /// </summary>
    Municipality,

    /// <summary>
    /// A city and county governed together.
    /// </summary>
    ConsolidatedCity,

    /// <summary>
    /// A township or another division of a county. A municipality that is part of no township is one too.
    /// </summary>
    CountySubdivision,

    /// <summary>
    /// A school district.
    /// </summary>
    SchoolDistrict,
}
