using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// The permissions of the Rates module.
/// </summary>
public static class RatesPermissions
{
    /// <summary>
    /// Create, change, activate, retire and remove work roles and rate cards.
    /// </summary>
    public static readonly Permission ManageRates = new("ManageRates", LocalizationSource.Create("Manage work roles and rate cards", typeof(RatesPermissions)), isSecurityCritical: true);

    /// <summary>
    /// See work roles, rate cards and the bill rate of work.
    /// </summary>
    public static readonly Permission ViewBillRates = new("ViewBillRates", LocalizationSource.Create("View bill rates", typeof(RatesPermissions)), [ManageRates]);

    /// <summary>
    /// See what an hour of a person's work costs. Managing rates doesn't imply it: cost comes from people's pay, so
    /// only the roles given this permission see it.
    /// </summary>
    public static readonly Permission ViewCostRates = new("ViewCostRates", LocalizationSource.Create("View cost rates", typeof(RatesPermissions)), isSecurityCritical: true);
}
