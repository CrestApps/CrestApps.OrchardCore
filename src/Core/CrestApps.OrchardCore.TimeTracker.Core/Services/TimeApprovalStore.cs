using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// Keeps time approvals.
/// </summary>
public sealed class TimeApprovalStore : DocumentCatalog<TimeApproval, TimeApprovalIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public TimeApprovalStore(ISession session)
        : base(session)
    {
        CollectionName = TimeTrackerConstants.CollectionName;
    }

    /// <summary>
    /// Finds the approval of a person's period, by its first day. When periods of different lengths start that day, the
    /// shortest is found.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="periodStart">The first day of the period.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or <see langword="null"/>.</returns>
    public async Task<TimeApproval> FindForPeriodAsync(string userId, DateOnly periodStart, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        var start = periodStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        return await Session.Query<TimeApproval, TimeApprovalIndex>(index => index.UserId == userId && index.PeriodStart == start, collection: CollectionName)
            .OrderBy(index => index.PeriodEnd)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Finds the approval of exactly a person's period: a timesheet and a pay period may start on the same day and end on
    /// different ones.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="periodStart">The first day of the period.</param>
    /// <param name="periodEnd">The last day of the period.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or <see langword="null"/>.</returns>
    public async Task<TimeApproval> FindForPeriodAsync(string userId, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        var start = periodStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = periodEnd.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        return await Session.Query<TimeApproval, TimeApprovalIndex>(index => index.UserId == userId && index.PeriodStart == start && index.PeriodEnd == end, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Lists the locked approvals of a person whose period overlaps a span.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="startUtc">The start of the span, in UTC.</param>
    /// <param name="endUtc">The end of the span, in UTC.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approvals.</returns>
    public async Task<IReadOnlyList<TimeApproval>> ListLockedAsync(string userId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        return [.. await Session.Query<TimeApproval, TimeApprovalIndex>(index => index.UserId == userId && index.IsLocked && index.PeriodStartUtc < endUtc && index.PeriodEndUtc > startUtc, collection: CollectionName)
            .OrderBy(index => index.PeriodStart)
            .ListAsync(cancellationToken)];
    }

    /// <summary>
    /// Lists the submitted approvals of a person whose period overlaps a span.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="startUtc">The start of the span, in UTC.</param>
    /// <param name="endUtc">The end of the span, in UTC.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approvals.</returns>
    public async Task<IReadOnlyList<TimeApproval>> ListSubmittedAsync(string userId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var submitted = nameof(TimeApprovalStatus.Submitted);

        return [.. await Session.Query<TimeApproval, TimeApprovalIndex>(index => index.UserId == userId && index.Status == submitted && index.PeriodStartUtc < endUtc && index.PeriodEndUtc > startUtc, collection: CollectionName)
            .OrderBy(index => index.PeriodStart)
            .ListAsync(cancellationToken)];
    }

    /// <summary>
    /// Finds an approval as it is stored now: a copy the session read before, such as before a lock was taken, is let go
    /// of first. A change queued on that copy is lost, so call it before changing the approval.
    /// </summary>
    /// <param name="approvalId">The approval.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or <see langword="null"/>.</returns>
    public async Task<TimeApproval> FindCommittedAsync(string approvalId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(approvalId) || await FindByIdAsync(approvalId, cancellationToken) is not { } tracked)
        {
            return null;
        }

        Session.Detach(tracked, CollectionName);

        return await FindByIdAsync(approvalId, cancellationToken);
    }

    /// <summary>
    /// Finds the locked approval of a person whose period overlaps a span, if there is one.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="startUtc">The start of the span, in UTC.</param>
    /// <param name="endUtc">The end of the span, in UTC.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or <see langword="null"/>.</returns>
    public async Task<TimeApprovalIndex> FindLockedAsync(string userId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(userId)
            ? null
            : await Session.QueryIndex<TimeApprovalIndex>(index => index.UserId == userId && index.IsLocked && index.PeriodStartUtc < endUtc && index.PeriodEndUtc > startUtc, collection: CollectionName)
                .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Lists the approvals of some people, oldest period first, such as for a personal data request.
    /// </summary>
    /// <param name="userIds">The people.</param>
    /// <param name="take">How many at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approvals.</returns>
    public async Task<IReadOnlyList<TimeApproval>> ListByUsersAsync(IEnumerable<string> userIds, int take, CancellationToken cancellationToken = default)
    {
        var ids = (userIds ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        if (ids.Length == 0 || take <= 0)
        {
            return [];
        }

        return [.. await Session.Query<TimeApproval, TimeApprovalIndex>(index => index.UserId.IsIn(ids), collection: CollectionName)
            .OrderBy(index => index.PeriodStart)
            .Take(take)
            .ListAsync(cancellationToken)];
    }

    /// <summary>
    /// Lists the approvals that are approved but whose billable time isn't posted yet, oldest first.
    /// </summary>
    /// <param name="take">How many at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approvals.</returns>
    public async Task<IReadOnlyList<TimeApproval>> ListUnpostedAsync(int take, CancellationToken cancellationToken = default)
    {
        var approved = nameof(TimeApprovalStatus.Approved);

        return [.. await Session.Query<TimeApproval, TimeApprovalIndex>(index => index.Status == approved, collection: CollectionName)
            .OrderBy(index => index.PeriodStart)
            .Take(take)
            .ListAsync(cancellationToken)];
    }

    /// <summary>
    /// Starts a query of the approvals a scope covers.
    /// </summary>
    /// <param name="scope">The scope; <see langword="null"/> covers nobody.</param>
    /// <returns>The query, or <see langword="null"/> when the scope covers nobody.</returns>
    public IQuery<TimeApproval, TimeApprovalIndex> Query(TimeApprovalScope scope)
    {
        var query = Session.Query<TimeApproval, TimeApprovalIndex>(collection: CollectionName);

        return TimeApprovalScopeFilter.Apply(query, scope);
    }
}

/// <summary>
/// Manages time approvals, so their handlers run (recipes and deployments read and write them through it).
/// </summary>
public sealed class TimeApprovalManager : CatalogManager<TimeApproval>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public TimeApprovalManager(TimeApprovalStore store, IEnumerable<ICatalogEntryHandler<TimeApproval>> handlers, ILogger<CatalogManager<TimeApproval>> logger)
        : base(store, handlers, logger)
    {
    }
}

/// <summary>
/// Applies the JSON a recipe or deployment plan gives, stamps when a time approval is made and changed, and refuses one
/// without a person or a period.
/// </summary>
public sealed class TimeApprovalHandler : CatalogEntryHandlerBase<TimeApproval>
{
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    public TimeApprovalHandler(IClock clock)
    {
        _clock = clock;
    }

    /// <inheritdoc/>
    public override Task InitializingAsync(InitializingContext<TimeApproval> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task InitializedAsync(InitializedContext<TimeApproval> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<TimeApproval> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task ValidatingAsync(ValidatingContext<TimeApproval> context, CancellationToken cancellationToken = default)
    {
        var approval = context.Model;

        if (string.IsNullOrEmpty(approval.UserId))
        {
            context.Result.Fail(new ValidationResult("A time approval needs its person.", [nameof(TimeApproval.UserId)]));
        }

        if (approval.PeriodEnd < approval.PeriodStart || approval.PeriodEndUtc <= approval.PeriodStartUtc)
        {
            context.Result.Fail(new ValidationResult("A time approval's period must end after it starts.", [nameof(TimeApproval.PeriodEnd)]));
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// The scope filter of time approvals: turns a <see cref="TimeApprovalScope"/> into a condition on
/// <see cref="TimeApprovalIndex"/>, so the filter runs in the database.
/// </summary>
public static class TimeApprovalScopeFilter
{
    /// <summary>
    /// Narrows a query to a scope.
    /// </summary>
    /// <typeparam name="TDocument">The document read.</typeparam>
    /// <param name="query">The query.</param>
    /// <param name="scope">The scope; <see langword="null"/> covers nobody.</param>
    /// <returns>The query, or <see langword="null"/> when the scope covers nobody.</returns>
    public static IQuery<TDocument, TimeApprovalIndex> Apply<TDocument>(IQuery<TDocument, TimeApprovalIndex> query, TimeApprovalScope scope)
        where TDocument : class
    {
        ArgumentNullException.ThrowIfNull(query);

        if (scope is null)
        {
            return null;
        }

        if (scope.All)
        {
            return query;
        }

        var users = scope.UserIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];
        var staff = scope.StaffMemberIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        return (users.Length, staff.Length) switch
        {
            (0, 0) => null,
            (_, 0) => query.Where(index => index.UserId.IsIn(users)),
            (0, _) => query.Where(index => index.StaffMemberId.IsIn(staff)),
            _ => query.Where(index => index.UserId.IsIn(users) || index.StaffMemberId.IsIn(staff)),
        };
    }

    /// <summary>
    /// Narrows an index query to a scope.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="scope">The scope; <see langword="null"/> covers nobody.</param>
    /// <returns>The query, or <see langword="null"/> when the scope covers nobody.</returns>
    public static IQueryIndex<TimeApprovalIndex> Apply(IQueryIndex<TimeApprovalIndex> query, TimeApprovalScope scope)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (scope is null)
        {
            return null;
        }

        if (scope.All)
        {
            return query;
        }

        var users = scope.UserIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];
        var staff = scope.StaffMemberIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        return (users.Length, staff.Length) switch
        {
            (0, 0) => null,
            (_, 0) => query.Where(index => index.UserId.IsIn(users)),
            (0, _) => query.Where(index => index.StaffMemberId.IsIn(staff)),
            _ => query.Where(index => index.UserId.IsIn(users) || index.StaffMemberId.IsIn(staff)),
        };
    }
}
