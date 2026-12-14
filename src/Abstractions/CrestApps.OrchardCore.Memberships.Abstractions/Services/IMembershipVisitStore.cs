using CrestApps.Core.Services;
using CrestApps.OrchardCore.Memberships.Models;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// The check-ins, in their own collection.
/// </summary>
public interface IMembershipVisitStore : ICatalog<MembershipVisit>
{
    /// <summary>
    /// Lists a membership's latest check-ins, newest first.
    /// </summary>
    Task<IReadOnlyList<MembershipVisit>> ListByMembershipAsync(string membershipId, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a card's latest check-in at or after <paramref name="sinceUtc"/>.
    /// </summary>
    Task<MembershipVisit> FindLatestByCardAsync(string cardNumber, DateTime sinceUtc, CancellationToken cancellationToken = default);
}
