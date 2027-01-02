using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Gives signals of an account's health, such as its open tickets or its overdue invoices. A module that owns the data
/// registers one in a startup that requires Accounts; it computes its signals only from data the viewer may see, and
/// gives none when the viewer may see nothing of it or the account has nothing to measure.
/// </summary>
public interface IAccountHealthSignalProvider
{
    /// <summary>
    /// Lists the signals this provider can give, for the weights under Settings > Accounts.
    /// </summary>
    IReadOnlyList<AccountHealthSignalDescriptor> Describe();

    /// <summary>
    /// Gets the signals of an account, as the viewer may see them.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    /// <param name="viewer">The person looking.</param>
    /// <param name="cancellationToken">The token to stop.</param>
    Task<IReadOnlyList<AccountHealthSignal>> GetSignalsAsync(string accountId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);
}
