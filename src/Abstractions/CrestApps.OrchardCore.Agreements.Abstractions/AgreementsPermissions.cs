using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Agreements;

/// <summary>
/// The permissions of agreements.
/// </summary>
public static class AgreementsPermissions
{
    /// <summary>
    /// Lets a user create, change and end agreements.
    /// </summary>
    public static readonly Permission ManageAgreements = new("ManageAgreements", LocalizationSource.Create("Manage agreements with accounts", typeof(AgreementsPermissions)));

    /// <summary>
    /// Lets a user see the agreements of every account and their hours.
    /// </summary>
    public static readonly Permission ViewAgreements = new("ViewAgreements", LocalizationSource.Create("View agreements with accounts and their hours", typeof(AgreementsPermissions)), [ManageAgreements]);

    /// <summary>
    /// Lets a user see the agreements, and their hours, of the accounts they look after: those whose account team names
    /// them as the account manager or one of the team (plan 16.2, "my accounts"). <see cref="ViewAgreements"/> implies it
    /// for every account.
    /// </summary>
    public static readonly Permission ViewAccountAgreements = new("ViewAccountAgreements", LocalizationSource.Create("View agreements of the accounts one looks after", typeof(AgreementsPermissions)), [ViewAgreements]);

    /// <summary>
    /// Lets a user manage the agreement types new agreements are made from.
    /// </summary>
    public static readonly Permission ManageAgreementTypes = new("ManageAgreementTypes", LocalizationSource.Create("Manage agreement types", typeof(AgreementsPermissions)));

    /// <summary>
    /// Lets a user renew, amend and top up agreements.
    /// </summary>
    public static readonly Permission RenewAgreements = new("RenewAgreements", LocalizationSource.Create("Renew, amend and top up agreements", typeof(AgreementsPermissions)));

    /// <summary>
    /// Lets a user see the money of agreements: prices, costs, revenue and profitability.
    /// </summary>
    public static readonly Permission ViewAgreementFinancials = new("ViewAgreementFinancials", LocalizationSource.Create("View agreement prices, costs and profitability", typeof(AgreementsPermissions)));
}
