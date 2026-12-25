using System.Linq.Expressions;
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

/// <summary>
/// Which allocations a list shows.
/// </summary>
public sealed class AllocationListQuery
{
    /// <summary>Gets or sets the status, or <see langword="null"/> for both.</summary>
    public AllocationStatus? Status { get; set; }

    /// <summary>Gets or sets the kind, or <see langword="null"/> for both.</summary>
    public AllocationKind? Kind { get; set; }

    /// <summary>Gets or sets the people, or none for all in scope.</summary>
    public IReadOnlyCollection<string> StaffMemberIds { get; set; } = [];

    /// <summary>Gets or sets the work role, or <see langword="null"/>.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets whether only allocations in conflict are listed.</summary>
    public bool ConflictsOnly { get; set; }

    /// <summary>Gets or sets the first date allocations must reach, or <see langword="null"/>.</summary>
    public DateOnly? From { get; set; }

    /// <summary>Gets or sets the last date allocations must start by, or <see langword="null"/>.</summary>
    public DateOnly? To { get; set; }

    /// <summary>Gets or sets how many to skip.</summary>
    public int Skip { get; set; }

    /// <summary>Gets or sets how many to take, at most 200.</summary>
    public int Take { get; set; } = 50;
}

/// <summary>
/// The allocations a user may see, as one rule the list, the board and the data set apply in SQL.
/// </summary>
public static class AllocationScopeFilter
{
    // A value no id ever has, so an empty list matches nothing in an IN clause.
    private static readonly string[] _none = ["\u0000"];

    /// <summary>
    /// Gets the scope as a condition on <see cref="AllocationIndex"/>: everything, or the people of the scope and the
    /// bookings of work roles.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The condition.</returns>
    public static Expression<Func<AllocationIndex, bool>> ToPredicate(ResourcePlanScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (scope.All)
        {
            return index => true;
        }

        var ids = scope.StaffMemberIds is { Count: > 0 } ? scope.StaffMemberIds.ToArray() : _none;

        return index => index.StaffMemberId == null || index.StaffMemberId.IsIn(ids);
    }
}
