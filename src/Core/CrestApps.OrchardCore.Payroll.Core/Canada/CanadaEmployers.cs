using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Tells the employers that pay people in Canada.
/// </summary>
internal static class CanadaEmployers
{
    /// <summary>
    /// Says whether an employer pays people in Canada: its country pack, an account or a place of work is there.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool PaysInCanada(Employer employer)
        => employer is not null
            && (string.Equals(employer.CountryPack, CanadaTaxAgencies.Federal, StringComparison.OrdinalIgnoreCase)
                || employer.Registrations.Any(registration => IsCanada(registration.Jurisdiction))
                || (employer.WorkJurisdictions ?? []).Any(IsCanada));

    private static bool IsCanada(string jurisdiction)
        => jurisdiction is not null
            && (jurisdiction.Equals(CanadaTaxAgencies.Federal, StringComparison.OrdinalIgnoreCase) || jurisdiction.StartsWith(CanadaTaxAgencies.Federal + "-", StringComparison.OrdinalIgnoreCase));
}
