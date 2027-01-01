using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Finds the account a state's form asks for among the employer's tax registrations.
/// </summary>
internal static class TaxBanditsAccounts
{
    /// <summary>
    /// Finds the registration of a tax, before one that names no taxes.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="jurisdiction">The jurisdiction, such as 'US-AL'.</param>
    /// <param name="category">The category of the tax.</param>
    /// <returns>The registration, or <see langword="null"/>.</returns>
    public static EmployerTaxRegistration Find(Employer employer, string jurisdiction, string category)
        => employer.Registrations
            .Where(registration => string.Equals(registration.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(registration.AccountId))
            .Where(registration => registration.Categories is not { Count: > 0 } categories || categories.Contains(category, StringComparer.OrdinalIgnoreCase))
            .OrderBy(registration => registration.Categories is { Count: > 0 } ? 0 : 1)
            .FirstOrDefault();
}
