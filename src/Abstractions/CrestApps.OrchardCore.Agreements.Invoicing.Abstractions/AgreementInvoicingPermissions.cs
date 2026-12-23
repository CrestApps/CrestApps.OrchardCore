using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Agreements.Invoicing;

/// <summary>
/// The permissions of agreement billing. Seeing what was billed needs Invoicing's permission to view invoices, and
/// billing an agreement at once needs its permission to issue them.
/// </summary>
public static class AgreementInvoicingPermissions
{
    /// <summary>
    /// Lets a user change how agreements are billed on the site.
    /// </summary>
    public static readonly Permission ManageAgreementBillingSettings = new("ManageAgreementBillingSettings", LocalizationSource.Create("Manage the agreement billing settings", typeof(AgreementInvoicingPermissions)));
}
