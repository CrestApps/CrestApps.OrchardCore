namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Services;

/// <summary>
/// A line of the states' lists of places with a code.
/// </summary>
internal sealed record LocalTaxPlace(string State, string Code, string County, string Municipality, string SchoolDistrict);
