using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// Filters a list of expense reports.
/// </summary>
public sealed class ExpenseReportQuery
{
    /// <summary>Gets or sets the text the number, title or person contains.</summary>
    public string Search { get; set; }

    /// <summary>Gets or sets the status, or <see langword="null"/> for all.</summary>
    public ExpenseReportStatus? Status { get; set; }

    /// <summary>Gets or sets the person, or <see langword="null"/> for everyone the scope allows.</summary>
    public string UserId { get; set; }

    /// <summary>Gets or sets whether only reports with an item outside policy are listed.</summary>
    public bool PolicyExceptionsOnly { get; set; }

    /// <summary>Gets or sets how many to skip.</summary>
    public int Skip { get; set; }

    /// <summary>Gets or sets how many to return.</summary>
    public int Take { get; set; } = 20;
}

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
    public async Task<(IReadOnlyList<ExpenseReport> Reports, int Count)> ListAsync(ExpenseScope scope, ExpenseReportQuery query, CancellationToken cancellationToken = default)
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

/// <summary>
/// Keeps expense categories in the Expenses collection.
/// </summary>
public sealed class ExpenseCategoryStore : DocumentCatalog<ExpenseCategory, ExpenseCategoryIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseCategoryStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ExpenseCategoryStore(ISession session)
        : base(session)
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <summary>
    /// Lists the categories that can be chosen, by name.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The categories.</returns>
    public async Task<IReadOnlyList<ExpenseCategory>> ListEnabledAsync(CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<ExpenseCategory, ExpenseCategoryIndex>(index => index.Enabled, collection: CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync(cancellationToken));

    /// <summary>
    /// Finds the category with a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The category, or <see langword="null"/>.</returns>
    public async Task<ExpenseCategory> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var trimmed = name.Trim();
        var category = await Session.Query<ExpenseCategory, ExpenseCategoryIndex>(index => index.Name == trimmed, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

        return category is null ? null : await LoadedAsync(category);
    }
}

/// <summary>
/// Keeps expense policies in the Expenses collection.
/// </summary>
public sealed class ExpensePolicyStore : DocumentCatalog<ExpensePolicy, ExpensePolicyIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpensePolicyStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ExpensePolicyStore(ISession session)
        : base(session)
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <summary>
    /// Lists the policies that apply.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The policies.</returns>
    public async Task<IReadOnlyList<ExpensePolicy>> ListEnabledAsync(CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<ExpensePolicy, ExpensePolicyIndex>(index => index.Enabled, collection: CollectionName).ListAsync(cancellationToken));
}

/// <summary>
/// Keeps mileage rates in the Expenses collection.
/// </summary>
public sealed class MileageRateStore : DocumentCatalog<MileageRate, MileageRateIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MileageRateStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public MileageRateStore(ISession session)
        : base(session)
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <summary>
    /// Finds the rate in effect on a day: the latest one that starts on or before it.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rate, or <see langword="null"/>.</returns>
    public async Task<MileageRate> FindEffectiveAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var day = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var rate = await Session.Query<MileageRate, MileageRateIndex>(index => index.EffectiveFrom <= day, collection: CollectionName)
            .OrderByDescending(index => index.EffectiveFrom)
            .FirstOrDefaultAsync(cancellationToken);

        return rate is null ? null : await LoadedAsync(rate);
    }
}
