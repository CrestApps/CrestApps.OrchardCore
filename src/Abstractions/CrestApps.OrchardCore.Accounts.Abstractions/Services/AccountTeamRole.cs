namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Who a notice addressed to an account's people goes to, from the Account Team feature.
/// </summary>
public enum AccountTeamRole
{
    /// <summary>
    /// The account manager: the owner of the account team.
    /// </summary>
    Manager,

    /// <summary>
    /// The whole account team, the owner included.
    /// </summary>
    Team,
}
