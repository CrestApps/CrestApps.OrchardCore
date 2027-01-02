namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Says whether an account shares its requests with all its members in the portal. By default a plain member sees only
/// their own requests and the account's administrators see all of them; a module that keeps an account setting for it
/// (the professional services portal) registers one.
/// </summary>
public interface ITicketPortalAccountSharing
{
    /// <summary>
    /// Returns whether an account's members see all its requests in the portal.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it shares them.</returns>
    Task<bool> SharesTicketsWithMembersAsync(string accountId, CancellationToken cancellationToken = default);
}