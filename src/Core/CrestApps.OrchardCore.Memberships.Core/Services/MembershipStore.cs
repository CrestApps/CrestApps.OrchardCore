using CrestApps.OrchardCore.Memberships.Indexes;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Memberships.Services;

public sealed class MembershipStore : DocumentCatalog<Membership, MembershipIndex>, IMembershipStore
{
    public MembershipStore(ISession session)
        : base(session)
    {
        CollectionName = MembershipsConstants.CollectionName;
    }

    public async Task<IReadOnlyList<Membership>> ListByUserAsync(string userId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(userId)
            ? []
            : [.. await Session.Query<Membership, MembershipIndex>(index => index.UserId == userId, collection: CollectionName).OrderByDescending(index => index.CreatedUtc).ListAsync(cancellationToken)];

    public async Task<IReadOnlyList<Membership>> ListByPersonAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var found = await Session.Query<Membership, MembershipPersonIndex>(index => index.UserId == userId, collection: CollectionName).ListAsync(cancellationToken);

        // A user who is a member of their own membership, or of one twice, gets a row for each.
        return [.. found.DistinctBy(membership => membership.ItemId).OrderByDescending(membership => membership.CreatedUtc)];
    }

    public async Task<IReadOnlyList<Membership>> ListByOrderAsync(string userId, string orderId, CancellationToken cancellationToken = default)
        => [.. (await ListByUserAsync(userId, cancellationToken)).Where(membership => membership.OrderIds.Contains(orderId))];

    public Task<Membership> FindByCardAsync(string cardNumber, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(cardNumber)
            ? Task.FromResult<Membership>(null)
            : Session.Query<Membership, MembershipPersonIndex>(index => index.CardNumber == cardNumber, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Membership>> ListEndedAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default)
        => [.. await Session.Query<Membership, MembershipIndex>(index => index.Status == MembershipStatus.Active && index.EndsUtc != null && index.EndsUtc < utcNow, collection: CollectionName)
            .OrderBy(index => index.EndsUtc)
            .Take(take)
            .ListAsync(cancellationToken)];

    public async Task<IReadOnlyList<Membership>> ListRenewalDueAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default)
        => [.. await Session.Query<Membership, MembershipIndex>(index => index.Status == MembershipStatus.Active && index.RemindAfterUtc != null && index.RemindAfterUtc <= utcNow, collection: CollectionName)
            .OrderBy(index => index.RemindAfterUtc)
            .Take(take)
            .ListAsync(cancellationToken)];

    public async Task<(int Count, IReadOnlyList<Membership> Memberships)> PageAsync(string search, MembershipStatus? status, int skip, int take, CancellationToken cancellationToken = default)
    {
        var query = Session.Query<Membership, MembershipIndex>(collection: CollectionName);

        if (status is { } wanted)
        {
            query = query.Where(index => index.Status == wanted);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var start = search.Trim();
            var card = MembershipCards.Normalize(start);

            // A search finds a member by user name, or a membership by any of its people's cards.
            query = string.IsNullOrEmpty(card)
                ? query.Where(index => index.UserName.StartsWith(start))
                : query.Where(index => index.UserName.StartsWith(start) || index.ItemId.IsIn<MembershipPersonIndex>(person => person.MembershipId, person => person.CardNumber == card));
        }

        var count = await query.CountAsync(cancellationToken);
        var page = await query.OrderByDescending(index => index.CreatedUtc).ThenByDescending(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, [.. page]);
    }
}

public sealed class MembershipVisitStore : DocumentCatalog<MembershipVisit, MembershipVisitIndex>, IMembershipVisitStore
{
    public MembershipVisitStore(ISession session)
        : base(session)
    {
        CollectionName = MembershipsConstants.VisitsCollectionName;
    }

    public async Task<IReadOnlyList<MembershipVisit>> ListByMembershipAsync(string membershipId, int take, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(membershipId)
            ? []
            : [.. await Session.Query<MembershipVisit, MembershipVisitIndex>(index => index.MembershipId == membershipId, collection: CollectionName)
                .OrderByDescending(index => index.CheckedInUtc)
                .Take(take)
                .ListAsync(cancellationToken)];

    public Task<MembershipVisit> FindLatestByCardAsync(string cardNumber, DateTime sinceUtc, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(cardNumber)
            ? Task.FromResult<MembershipVisit>(null)
            : Session.Query<MembershipVisit, MembershipVisitIndex>(index => index.CardNumber == cardNumber && index.CheckedInUtc >= sinceUtc, collection: CollectionName)
                .OrderByDescending(index => index.CheckedInUtc)
                .FirstOrDefaultAsync(cancellationToken);
}
