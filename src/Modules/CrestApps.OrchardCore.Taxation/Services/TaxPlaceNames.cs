using System.Globalization;
using CrestApps.OrchardCore.Addresses.Services;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// The names of countries, states and provinces for the lists of payroll taxes. A state's comes from the address formats
/// when Addresses is on.
/// </summary>
internal static class TaxPlaceNames
{
    /// <summary>
    /// Gets a jurisdiction's name.
    /// </summary>
    /// <param name="formats">The address formats.</param>
    /// <param name="jurisdiction">The jurisdiction, such as US or US-TX.</param>
    /// <returns>The name, or <see langword="null"/> when it is unknown.</returns>
    public static async Task<string> FindAsync(IEnumerable<IAddressFormatProvider> formats, string jurisdiction)
    {
        var parts = jurisdiction.Split('-');

        if (parts.Length == 1)
        {
            return CountryName(parts[0]);
        }

        return parts.Length == 2 && formats.FirstOrDefault() is { } provider ? (await provider.GetFormatAsync(parts[0]))?.FindRegion(parts[1])?.Name : null;
    }

    private static string CountryName(string code)
    {
        try
        {
            return new RegionInfo(code).DisplayName;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
