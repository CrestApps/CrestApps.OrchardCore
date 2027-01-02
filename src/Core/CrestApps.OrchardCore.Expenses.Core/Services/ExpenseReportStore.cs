using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// Keeps expense reports in the Expenses collection.
/// </summary>
public sealed class ExpenseReportStore : DocumentCatalog<ExpenseReport, ExpenseReportIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseReportStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ExpenseReportStore(ISession session)
        : base(session)
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <summary>
    /// Lists the reports a scope allows, filtered and a page at a time, newest first.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="query">The filter and page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reports and how many match.</returns>
    public async Task<(IReadOnlyList<ExpenseReport> Reports, int Count)> PageAsync(ExpenseScope scope, ExpenseReportQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(query);

        var userId = scope.All ? query.UserId : scope.UserId;
        var status = query.Status?.ToString();
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();

        var reports = string.IsNullOrEmpty(userId)
            ? Session.Query<ExpenseReport, ExpenseReportIndex>(collection: CollectionName)
            : Session.Query<ExpenseReport, ExpenseReportIndex>(index => index.UserId == userId, collection: CollectionName);

        if (status is not null)
        {
            reports = reports.Where(index => index.Status == status);
        }

        if (query.PolicyExceptionsOnly)
        {
            reports = reports.Where(index => index.HasPolicyExceptions);
        }

        if (search is not null)
        {
            reports = reports.Where(index => index.Number.Contains(search) || index.UserName.Contains(search));
        }

        var count = await reports.CountAsync(cancellationToken);
        var page = await reports
            .OrderByDescending(index => index.CreatedUtc)
            .ThenByDescending(index => index.Id)
            .Skip(Math.Max(0, query.Skip))
            .Take(Math.Clamp(query.Take, 1, 200))
            .ListAsync(cancellationToken);

        return (await LoadedAsync(page), count);
    }

    /// <summary>
    /// Lists the reports in a status.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reports.</returns>
    public async Task<IReadOnlyList<ExpenseReport>> ListByStatusAsync(ExpenseReportStatus status, CancellationToken cancellationToken = default)
    {
        var name = status.ToString();

        return await LoadedAsync(await Session.Query<ExpenseReport, ExpenseReportIndex>(index => index.Status == name, collection: CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .ListAsync(cancellationToken));
    }

    /// <summary>
    /// Lists a person's reports.
    /// </summary>
    /// <param name="userIds">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reports.</returns>
    public async Task<IReadOnlyList<ExpenseReport>> ListByUsersAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
    {
        if (userIds is not { Count: > 0 })
        {
            return [];
        }

        var ids = userIds.ToArray();

        return await LoadedAsync(await Session.Query<ExpenseReport, ExpenseReportIndex>(index => index.UserId.IsIn(ids), collection: CollectionName).ListAsync(cancellationToken));
    }

    /// <summary>
    /// Lists the items of a person's reports on days near one, other than one item, that may be the same expense.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The index rows of the items.</returns>
    public async Task<IReadOnlyList<ExpenseItemIndex>> ListItemsByDaysAsync(string userId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var first = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var last = to.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var rejected = nameof(ExpenseReportStatus.Rejected);

        return [.. await Session.QueryIndex<ExpenseItemIndex>(index => index.UserId == userId && index.Date >= first && index.Date <= last && index.Status != rejected, collection: CollectionName)
            .ListAsync(cancellationToken)];
    }

    /// <summary>
    /// Lists the reports with an item on a project.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reports.</returns>
    public async Task<IReadOnlyList<ExpenseReport>> ListByProjectAsync(string projectId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(projectId))
        {
            return [];
        }

        var rows = await Session.QueryIndex<ExpenseItemIndex>(index => index.ProjectId == projectId, collection: CollectionName).ListAsync(cancellationToken);
        var ids = rows.Select(row => row.ReportId).Distinct(StringComparer.Ordinal).ToArray();

        return ids.Length == 0 ? [] : [.. await GetAsync(ids, cancellationToken)];
    }

    /// <summary>
    /// Lists the reports with an item on an agreement.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reports.</returns>
    public async Task<IReadOnlyList<ExpenseReport>> ListByAgreementAsync(string agreementId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(agreementId))
        {
            return [];
        }

        var rows = await Session.QueryIndex<ExpenseItemIndex>(index => index.AgreementId == agreementId, collection: CollectionName).ListAsync(cancellationToken);
        var ids = rows.Select(row => row.ReportId).Distinct(StringComparer.Ordinal).ToArray();

        return ids.Length == 0 ? [] : [.. await GetAsync(ids, cancellationToken)];
    }
}
