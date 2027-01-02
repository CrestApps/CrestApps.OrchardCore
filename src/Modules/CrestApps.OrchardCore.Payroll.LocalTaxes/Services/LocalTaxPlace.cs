namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Services;

/// <summary>
/// A line of a state's list of places with a code.
/// </summary>
internal sealed record LocalTaxPlace(string Code, string County, string Municipality, string SchoolDistrict)
{
    /// <summary>
    /// Reads a line: code|county|municipality|school district.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The place, or <see langword="null"/> when the line isn't one.</returns>
    public static LocalTaxPlace Parse(string line)
        => line?.Split('|') is [var code, var county, var municipality, var district] && !string.IsNullOrWhiteSpace(code)
            ? new LocalTaxPlace(code.Trim(), county, municipality, district)
            : null;
}
