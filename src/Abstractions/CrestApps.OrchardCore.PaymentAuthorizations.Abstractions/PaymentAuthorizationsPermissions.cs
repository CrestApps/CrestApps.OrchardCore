using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.PaymentAuthorizations;

/// <summary>
/// The permissions of Payment Authorizations.
/// </summary>
public static class PaymentAuthorizationsPermissions
{
    /// <summary>
    /// Request and revoke payment authorizations of any payer, and change the texts and settings.
    /// </summary>
    public static readonly Permission ManagePaymentAuthorizations = new("ManagePaymentAuthorizations", LocalizationSource.Create("Manage payment authorizations", typeof(PaymentAuthorizationsPermissions)));

    /// <summary>
    /// See the payment authorizations of any payer, with their evidence.
    /// </summary>
    public static readonly Permission ViewPaymentAuthorizations = new("ViewPaymentAuthorizations", LocalizationSource.Create("View payment authorizations and their evidence", typeof(PaymentAuthorizationsPermissions)), [ManagePaymentAuthorizations]);

    /// <summary>
    /// See, grant and revoke the payment authorizations of oneself and of the accounts one may pay for.
    /// </summary>
    public static readonly Permission ManageOwnPaymentAuthorizations = new("ManageOwnPaymentAuthorizations", LocalizationSource.Create("Grant and revoke own payment authorizations", typeof(PaymentAuthorizationsPermissions)));
}
