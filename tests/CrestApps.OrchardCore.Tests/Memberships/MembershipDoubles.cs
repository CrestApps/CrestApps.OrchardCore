using CrestApps.OrchardCore.Memberships.Indexes;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Users;
using Moq;

namespace CrestApps.OrchardCore.Tests.Memberships;

/// <summary>
/// Memberships in memory, answering as the YesSql store does from its indexes.
/// </summary>
internal sealed class InMemoryMembershipStore : InMemoryCatalog<Membership>, IMembershipStore
{
    public Task<IReadOnlyList<Membership>> ListByUserAsync(string userId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Membership>>(Entries.Where(entry => entry.UserId == userId).ToList());

    public Task<IReadOnlyList<Membership>> ListByPersonAsync(string userId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Membership>>(Entries
            .Where(entry => entry.UserId == userId || (entry.Members ?? []).Any(member => member.Party == new PartyRef(PartyKinds.User, userId)))
            .ToList());

    public Task<IReadOnlyList<Membership>> ListByOrderAsync(string userId, string orderId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Membership>>(Entries.Where(entry => entry.UserId == userId && entry.OrderIds.Contains(orderId)).ToList());

    public Task<Membership> FindByCardAsync(string cardNumber, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.FirstOrDefault(entry => cardNumber is not null && (entry.CardNumber == cardNumber || (entry.Members ?? []).Any(member => member.CardNumber == cardNumber))));

    public Task<IReadOnlyList<Membership>> ListEndedAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Membership>>(Entries.Where(entry => entry.Status == MembershipStatus.Active && entry.EndsUtc < utcNow).Take(take).ToList());

    public Task<IReadOnlyList<Membership>> ListRenewalDueAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Membership>>(Entries.Where(entry => MembershipIndexProvider.GetRemindAfterUtc(entry) <= utcNow).Take(take).ToList());

    public Task<(int Count, IReadOnlyList<Membership> Memberships)> PageAsync(string search, MembershipStatus? status, int skip, int take, CancellationToken cancellationToken = default)
        => Task.FromResult<(int, IReadOnlyList<Membership>)>((Entries.Count, Entries.ToList()));
}

/// <summary>
/// Check-ins in memory.
/// </summary>
internal sealed class InMemoryMembershipVisitStore : InMemoryCatalog<MembershipVisit>, IMembershipVisitStore
{
    public Task<IReadOnlyList<MembershipVisit>> ListByMembershipAsync(string membershipId, int take, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<MembershipVisit>>(Entries.Where(entry => entry.MembershipId == membershipId).OrderByDescending(entry => entry.CheckedInUtc).Take(take).ToList());

    public Task<MembershipVisit> FindLatestByCardAsync(string cardNumber, DateTime sinceUtc, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Where(entry => entry.CardNumber == cardNumber && entry.CheckedInUtc >= sinceUtc).OrderByDescending(entry => entry.CheckedInUtc).FirstOrDefault());
}

/// <summary>
/// What a membership service needs besides its store.
/// </summary>
internal static class MembershipDoubles
{
    /// <summary>
    /// A role policy where the tenant's administrator role keeps its default name and no role holds a security-critical
    /// permission.
    /// </summary>
    public static IRoleGrantPolicy RoleGrantPolicy()
    {
        var policy = new Mock<IRoleGrantPolicy>();
        policy.Setup(p => p.IsGrantableAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string role, CancellationToken _) => RoleGrantRules.IsGrantable(role));
        policy.Setup(p => p.IsSecurityCriticalAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        return policy.Object;
    }
}
