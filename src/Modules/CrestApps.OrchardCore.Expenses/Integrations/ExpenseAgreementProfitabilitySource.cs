using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Expenses.Integrations;

/// <summary>
/// Gives an agreement the cost of the approved expenses spent under it, whether they are billed or not: the ones that
/// name it, and the ones that name no agreement but a project of it, which is the agreement they are billed under. Each
/// counts once, on the day it was spent, at its amount in the agreement's currency when it was spent in it, else in the
/// report's currency at the rate of its day. Expenses not approved yet, or rejected, cost nothing here.
/// </summary>
internal sealed class ExpenseAgreementProfitabilitySource : IAgreementProfitabilitySource
{
    private const int PageSize = 100;

    private readonly ExpenseReportStore _reports;
    private readonly IServiceProvider _services;

    public ExpenseAgreementProfitabilitySource(ExpenseReportStore reports, IServiceProvider services)
    {
        _reports = reports;
        _services = services;
    }

    /// <inheritdoc/>
    public async Task ContributeAsync(Agreement agreement, AgreementProfitabilityInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(input);

        var projectIds = await ProjectIdsAsync(agreement, cancellationToken);
        var reports = new List<ExpenseReport>(await _reports.ListByAgreementAsync(agreement.ItemId, cancellationToken));

        foreach (var projectId in projectIds)
        {
            reports.AddRange(await _reports.ListByProjectAsync(projectId, cancellationToken));
        }

        foreach (var report in reports.DistinctBy(report => report.ItemId, StringComparer.Ordinal))
        {
            if (report.Status is not (ExpenseReportStatus.Approved or ExpenseReportStatus.Reimbursed))
            {
                continue;
            }

            foreach (var item in report.Items ?? [])
            {
                var isOfAgreement = string.IsNullOrEmpty(item.AgreementId)
                    ? !string.IsNullOrEmpty(item.ProjectId) && projectIds.Contains(item.ProjectId)
                    : string.Equals(item.AgreementId, agreement.ItemId, StringComparison.Ordinal);

                if (!isOfAgreement || item.Status != ExpenseItemStatus.Approved || item.Date < input.PeriodStart || item.Date > input.PeriodEnd)
                {
                    continue;
                }

                var inOwnCurrency = string.Equals(item.Currency, input.Currency, StringComparison.OrdinalIgnoreCase);

                input.Currency ??= report.Currency;
                input.Expenses.Add(new ProfitabilityExpense(
                    item.Date,
                    inOwnCurrency ? item.Amount : item.ConvertedAmount,
                    inOwnCurrency ? item.Currency : report.Currency));
            }
        }
    }

    private async Task<HashSet<string>> ProjectIdsAsync(Agreement agreement, CancellationToken cancellationToken)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);

        if (string.IsNullOrEmpty(agreement.AccountId) || _services.GetService<IProjectService>() is not { } projects)
        {
            return ids;
        }

        var scope = new ProjectScope { All = true };

        for (var skip = 0; ; skip += PageSize)
        {
            var (page, count) = await projects.ListAsync(scope, new ProjectListQuery { AccountId = agreement.AccountId, Skip = skip, Take = PageSize }, cancellationToken);

            ids.UnionWith(page.Where(project => string.Equals(project.AgreementId, agreement.ItemId, StringComparison.Ordinal)).Select(project => project.ItemId));

            if (page.Count == 0 || skip + page.Count >= count)
            {
                return ids;
            }
        }
    }
}
