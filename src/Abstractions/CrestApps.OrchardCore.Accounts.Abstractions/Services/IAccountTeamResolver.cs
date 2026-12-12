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

/// <summary>
/// Resolves "the account manager" and "the account team" of an account to the users to notify. Registered by the
/// Account Team feature; a module that sends a notice to an account's people asks for it with <c>GetService</c> and
/// falls back to its own recipients when the feature is off.
/// </summary>
public interface IAccountTeamResolver
{
    /// <summary>
    /// Returns the ids of the users who hold the role on the account; staff without a user are left out.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    /// <param name="role">The role.</param>
    /// <param name="cancellationToken">The token to stop.</param>
    Task<IReadOnlyList<string>> GetUserIdsAsync(string accountId, AccountTeamRole role, CancellationToken cancellationToken = default);
}
