using CrestApps.OrchardCore.Memberships.Models;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// A member's own memberships, as their Memberships page (<c>AccountMembershipsController</c>) and
/// <c>listMyMemberships</c> list them.
/// </summary>
public static class MemberMembershipsExtensions
{
    /// <summary>
    /// Lists a member's memberships, the ones they bought and the ones that cover them (a household's): active first,
    /// then expired, then ended early, each newest first.
    /// </summary>
    /// <param name="store">The membership store.</param>
    /// <param name="userId">The member's user id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The memberships; none for an empty user id.</returns>
    public static async Task<IReadOnlyList<Membership>> ListForMemberAsync(this IMembershipStore store, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);

        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var bought = await store.ListByUserAsync(userId, cancellationToken);
        var covered = await store.ListByPersonAsync(userId, cancellationToken);

        return [.. bought.Concat(covered ?? [])
            .DistinctBy(membership => membership.ItemId)
            .OrderBy(membership => membership.Status)
            .ThenByDescending(membership => membership.CreatedUtc)];
    }
}
