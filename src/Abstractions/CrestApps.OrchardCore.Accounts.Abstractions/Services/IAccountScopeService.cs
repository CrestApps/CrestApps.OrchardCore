namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Finds the accounts a member of staff looks after: those whose account team (the Account Team feature) names the
/// user's staff record as the owner, the account manager, or as one of the team. A record family that is scoped by
/// account ("all accounts" against "my accounts", plan 16.2) asks it for the "my accounts" side of its scope.
/// </summary>
public interface IAccountScopeService
{
    /// <summary>
    /// Gets the ids of the accounts a user looks after, each once.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="cancellationToken">The token to stop.</param>
    /// <returns>The account content item ids, or none for a user who is not staff or looks after no account.</returns>
    Task<IReadOnlyCollection<string>> GetAccountIdsAsync(string userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The accounts whose records a user may see in one record family: every account, or the ones listed.
/// </summary>
public sealed class AccountScope
{
    /// <summary>
    /// Gets the scope of a user who may see the records of every account.
    /// </summary>
    public static AccountScope Everything { get; } = new() { All = true };

    /// <summary>
    /// Gets whether the user may see the records of every account.
    /// </summary>
    public bool All { get; init; }

    /// <summary>
    /// Gets the accounts the user may see when <see cref="All"/> is <see langword="false"/>.
    /// </summary>
    public IReadOnlyCollection<string> AccountIds { get; init; } = [];

    /// <summary>
    /// Gets whether the scope holds an account.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    /// <returns><see langword="true"/> when the user may see the account's records.</returns>
    public bool Includes(string accountId)
        => All || (!string.IsNullOrEmpty(accountId) && AccountIds.Contains(accountId, StringComparer.Ordinal));

    /// <summary>
    /// Creates the scope of a user who may see only some accounts.
    /// </summary>
    /// <param name="accountIds">The accounts.</param>
    /// <returns>The scope.</returns>
    public static AccountScope Of(IEnumerable<string> accountIds)
        => new() { AccountIds = [.. (accountIds ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal)] };
}
