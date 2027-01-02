using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Combines the providers' signals into an account's health score.
/// </summary>
public interface IAccountHealthService
{
    /// <summary>
    /// Lists every signal the providers can give.
    /// </summary>
    IReadOnlyList<AccountHealthSignalDescriptor> Describe();

    /// <summary>
    /// Gets an account's health as the viewer may see it: the weighted average of the signals present.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    /// <param name="viewer">The person looking.</param>
    /// <param name="cancellationToken">The token to stop.</param>
    Task<AccountHealth> GetHealthAsync(string accountId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);
}
