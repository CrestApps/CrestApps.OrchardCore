namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Models;

/// <summary>
/// What a lookup says about a code.
/// </summary>
public enum LocalTaxOutcome
{
    /// <summary>
    /// The place has a code the state's rule knows.
    /// </summary>
    Found,

    /// <summary>
    /// The address wasn't found, or matches more than one place.
    /// </summary>
    NoAddress,

    /// <summary>
    /// The place isn't in the state's list, or more than one entry fits it.
    /// </summary>
    NotListed,

    /// <summary>
    /// The place isn't in the state's list of places with the tax, so it may have none.
    /// </summary>
    NoTax,
}
