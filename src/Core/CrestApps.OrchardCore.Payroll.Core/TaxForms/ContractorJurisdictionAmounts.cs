using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;

namespace CrestApps.OrchardCore.Payroll.Core.TaxForms;

/// <summary>
/// Splits what a contractor was paid by state. No state tax is withheld from a contractor, so no line says which state a
/// payment belongs to: it is the state of the contractor's own work site, else the one they lived in on the pay date.
/// </summary>
internal static class ContractorJurisdictionAmounts
{
    /// <summary>
    /// Lists the amount of each region of the form's country, such as boxes 5 to 7 of Form 1099-NEC.
    /// </summary>
    /// <param name="country">The form's jurisdiction, such as US.</param>
    /// <param name="statements">The contractor's statements.</param>
    /// <param name="profile">The contractor's pay profile, or <see langword="null"/>.</param>
    /// <param name="context">The filing context.</param>
    /// <returns>The amounts, by region. A payment whose state isn't known has none.</returns>
    public static IReadOnlyList<PayrollFilingJurisdictionAmount> List(string country, IReadOnlyList<PayStatement> statements, EmployeePayProfile profile, PayrollFilingContext context)
    {
        if (profile is null || string.IsNullOrEmpty(country))
        {
            return [];
        }

        // Without a site of their own the work jurisdictions are the employer's, which say nothing of a contractor.
        var site = string.IsNullOrEmpty(profile.WorkSiteTeamId) ? null : RegionOf(country, context.WorkJurisdictions.GetValueOrDefault(profile.ItemId));

        return
        [
            .. statements
                .GroupBy(statement => site ?? RegionOf(country, PayrollHomeJurisdictions.FromAddress(profile.HomeAddressOn(statement.PayDate))), StringComparer.Ordinal)
                .Where(group => group.Key is not null)
                .Select(group => new PayrollFilingJurisdictionAmount
                {
                    Jurisdiction = group.Key,
                    AccountId = PayrollFilingSums.IncomeTaxAccountOf(context.Employer, group.Key),
                    Wages = group.Sum(statement => statement.Gross),
                })
                .Where(amount => amount.Wages != 0)
                .OrderBy(amount => amount.Jurisdiction, StringComparer.Ordinal),
        ];
    }

    // The country with its region, such as US-MI of US-MI-DETROIT.
    private static string RegionOf(string country, IReadOnlyList<string> jurisdictions)
        => (jurisdictions ?? [])
            .Where(jurisdiction => jurisdiction?.StartsWith(country + "-", StringComparison.OrdinalIgnoreCase) == true)
            .Select(jurisdiction => string.Join('-', jurisdiction.Split('-').Take(2)).ToUpperInvariant())
            .FirstOrDefault();
}
