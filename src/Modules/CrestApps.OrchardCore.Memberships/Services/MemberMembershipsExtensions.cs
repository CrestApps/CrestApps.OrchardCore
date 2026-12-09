using CrestApps.OrchardCore.Memberships.Models;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// A member's own memberships, as their Memberships page (<c>AccountMembershipsController</c>) and
/// <c>listMyMemberships</c> list them.
/// </summary>
public static class MemberMembershipsExtensions
{
    /// <summary>
    /// Lists a member's memberships: active first, then expired, then ended early, each newest first.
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

        return [.. (await store.ListByUserAsync(userId, cancellationToken))
            .OrderBy(membership => membership.Status)
            .ThenByDescending(membership => membership.CreatedUtc)];
    }
}
