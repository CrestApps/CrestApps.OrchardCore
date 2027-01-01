namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Models;

/// <summary>
/// How the code of a local tax is found from an address.
/// </summary>
public enum LocalTaxCodeSource
{
    /// <summary>The address gives no code.</summary>
    None,

    /// <summary>The code is the name of the county, as the tax rule writes it.</summary>
    CountyName,

    /// <summary>The state's list has a code for each county.</summary>
    CountyList,

    /// <summary>The state's list has a code for each school district.</summary>
    SchoolDistrictList,

    /// <summary>The state's list has a code for each municipality and school district.</summary>
    SubdivisionList,

    /// <summary>The code is the municipality's FIPS code without the state's digits.</summary>
    MunicipalityFips,
}
