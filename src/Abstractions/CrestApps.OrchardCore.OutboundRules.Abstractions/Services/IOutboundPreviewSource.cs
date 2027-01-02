using System.Security.Claims;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Lists the contacts of one kind of campaign, so the outbound rules can say ahead of time who would be refused and when
/// the others can first be reached. It creates nothing and contacts nobody.
/// </summary>
public interface IOutboundPreviewSource
{
    /// <summary>
    /// Gets the key of the kind of campaign, as it appears in an address.
    /// </summary>
    string Key { get; }

    /// <summary>
    /// Finds a campaign.
    /// </summary>
    /// <param name="user">The user who asks.</param>
    /// <param name="id">The id of the campaign.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The campaign, or nothing when it doesn't exist or the user may not see it.</returns>
    Task<OutboundPreviewSubject> FindAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists contacts of a campaign in the order it will reach them, without those the campaign leaves out itself.
    /// </summary>
    /// <param name="id">The id of the campaign.</param>
    /// <param name="cursor">Where to start: the cursor of the page before, or nothing.</param>
    /// <param name="size">The most contacts to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The contacts.</returns>
    Task<OutboundPreviewPage> GetPageAsync(string id, string cursor, int size, CancellationToken cancellationToken = default);
}
