using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// Keeps allocations in the Resource Planning collection.
/// </summary>
public sealed class AllocationStore : DocumentCatalog<Allocation, AllocationIndex>
{
    /// <summary>
    /// The most allocations one read returns, so a board over many people stays bounded.
    /// </summary>
    public const int MaxAllocations = 10000;

    private static readonly string _active = nameof(AllocationStatus.Active);

    /// <summary>
    /// Initializes a new instance of the <see cref="AllocationStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public AllocationStore(ISession session)
        : base(session)
    {
        CollectionName = ResourcePlanningConstants.CollectionName;
    }

    /// <summary>
    /// Lists the active allocations of people that overlap a range of dates.
    /// </summary>
    /// <param name="staffMemberIds">The people.</param>
    /// <param name="from">The first date.</param>
    /// <param name="to">The last date.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The allocations.</returns>
    public async Task<IReadOnlyList<Allocation>> ListActiveAsync(IReadOnlyCollection<string> staffMemberIds, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var ids = staffMemberIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        if (ids.Length == 0)
        {
            return [];
        }

        var start = AllocationDates.ToColumn(from);
        var end = AllocationDates.ToColumn(to);

        return await LoadedAsync(await Session.Query<Allocation, AllocationIndex>(index =>
                index.StaffMemberId.IsIn(ids) && index.Status == _active && index.StartDate <= end && index.EndDate >= start,
                collection: CollectionName)
            .OrderBy(index => index.StartDate)
            .ThenBy(index => index.Id)
            .Take(MaxAllocations)
            .ListAsync(cancellationToken));
    }

    /// <summary>
    /// Lists the active bookings of work roles nobody fills yet that overlap a range of dates.
    /// </summary>
    /// <param name="from">The first date.</param>
    /// <param name="to">The last date.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The allocations.</returns>
    public async Task<IReadOnlyList<Allocation>> ListRoleBookingsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var start = AllocationDates.ToColumn(from);
        var end = AllocationDates.ToColumn(to);

        return await LoadedAsync(await Session.Query<Allocation, AllocationIndex>(index =>
                index.StaffMemberId == null && index.Status == _active && index.StartDate <= end && index.EndDate >= start,
                collection: CollectionName)
            .OrderBy(index => index.StartDate)
            .ThenBy(index => index.Id)
            .Take(MaxAllocations)
            .ListAsync(cancellationToken));
    }

    /// <summary>
    /// Lists the active allocations of a piece of work.
    /// </summary>
    /// <param name="workItem">The work.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The allocations.</returns>
    public async Task<IReadOnlyList<Allocation>> ListActiveForWorkItemAsync(RecordRef workItem, CancellationToken cancellationToken = default)
    {
        if (workItem.IsEmpty)
        {
            return [];
        }

        var kind = workItem.Kind;
        var id = workItem.Id;

        return await LoadedAsync(await Session.Query<Allocation, AllocationIndex>(index =>
                index.WorkItemKind == kind && index.WorkItemId == id && index.Status == _active,
                collection: CollectionName)
            .Take(MaxAllocations)
            .ListAsync(cancellationToken));
    }

    /// <summary>
    /// Finds the allocation booked with an idempotency key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The allocation, or <see langword="null"/>.</returns>
    public async Task<Allocation> FindByIdempotencyKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        var allocation = await Session.Query<Allocation, AllocationIndex>(index => index.IdempotencyKey == key, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

        return allocation is null ? null : await LoadedAsync(allocation);
    }

    /// <summary>
    /// Lists the allocations a scope lets a user see, filtered and a page at a time, by start.
    /// </summary>
    /// <param name="scope">The scope, from <see cref="IResourcePlanningAccessService.GetScopeAsync"/>.</param>
    /// <param name="query">The filter and page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The allocations and how many match.</returns>
    public async Task<(IReadOnlyList<Allocation> Allocations, int Count)> ListAsync(ResourcePlanScope scope, AllocationListQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(query);

        var allocations = Session.Query<Allocation, AllocationIndex>(AllocationScopeFilter.ToPredicate(scope), collection: CollectionName);

        if (query.Status is { } status)
        {
            var value = status.ToString();

            allocations = allocations.Where(index => index.Status == value);
        }

        if (query.Kind is { } kind)
        {
            var value = kind.ToString();

            allocations = allocations.Where(index => index.Kind == value);
        }

        if (query.StaffMemberIds is { Count: > 0 } staff)
        {
            var ids = staff.ToArray();

            allocations = allocations.Where(index => index.StaffMemberId.IsIn(ids));
        }

        if (!string.IsNullOrEmpty(query.WorkRoleId))
        {
            var role = query.WorkRoleId;

            allocations = allocations.Where(index => index.WorkRoleId == role);
        }

        if (query.ConflictsOnly)
        {
            allocations = allocations.Where(index => index.Conflict);
        }

        if (query.From is { } from)
        {
            var start = AllocationDates.ToColumn(from);

            allocations = allocations.Where(index => index.EndDate >= start);
        }

        if (query.To is { } to)
        {
            var end = AllocationDates.ToColumn(to);

            allocations = allocations.Where(index => index.StartDate <= end);
        }

        var count = await allocations.CountAsync(cancellationToken);
        var page = await allocations
            .OrderBy(index => index.StartDate)
            .ThenBy(index => index.Id)
            .Skip(Math.Max(0, query.Skip))
            .Take(Math.Clamp(query.Take, 1, 200))
            .ListAsync(cancellationToken);

        return (await LoadedAsync(page), count);
    }
}
