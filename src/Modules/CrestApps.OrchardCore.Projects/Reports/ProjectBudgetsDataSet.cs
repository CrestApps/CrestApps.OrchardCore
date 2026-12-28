using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Projects.Reports;

/// <summary>
/// One row per project the reader may see with its budget against its actuals as of now, computed by
/// <see cref="IProjectBudgetService"/> as the project's page shows them: what was budgeted and spent, the forecast at
/// completion and the share used. It is all money, so it needs <see cref="ProjectsPermissions.ViewProjectFinancials"/>.
/// </summary>
public sealed class ProjectBudgetsDataSet : IndexedReportDataSet<Project, ProjectIndex, ProjectBudgetSummaryRow>, IProjectsReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "ProjectBudgets";

    private readonly IProjectAccessService _access;
    private readonly IProjectBudgetService _budgets;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectBudgetsDataSet"/> class.
    /// </summary>
    public ProjectBudgetsDataSet(ISession session, IAuthorizationService authorizationService, IProjectAccessService access, IProjectBudgetService budgets, IStringLocalizer<ProjectBudgetsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Project budgets against actuals"], stringLocalizer["One row per project, as of now: the hours and amount budgeted, the approved hours and costs so far, the cost forecast at completion and the share of the budget used, as on the project's page."]),
            session,
            authorizationService,
            ProjectsConstants.CollectionName,
            ProjectsPermissions.ViewProjectFinancials)
    {
        _access = access;
        _budgets = budgets;

        var S = stringLocalizer;
        var budget = S["Budget"].Value;
        var actual = S["Actual"].Value;

        AddField(ProjectsDataSet.ProjectIdField, S["Project ID"], DataFieldType.Text, row => row.Project.ItemId, budget)
            .Identifier(new DataFieldReference(ProjectsReportDataSource.Name, ProjectsDataSet.DataSetName, ProjectsDataSet.ProjectIdField));
        AddField(nameof(Project.Currency), S["Currency"], DataFieldType.Text, row => row.Project.Currency, budget);
        AddField(nameof(ProjectBudgetSummary.PlannedHours), S["Budgeted hours"], DataFieldType.Decimal, row => row.Summary?.PlannedHours, budget);
        AddField(nameof(ProjectBudgetSummary.PlannedAmount), S["Budgeted amount"], DataFieldType.Decimal, row => row.Summary?.PlannedAmount, budget).Description = S["At cost."].Value;
        AddField("ActualHours", S["Actual hours"], DataFieldType.Decimal, row => row.Summary is { } summary ? Math.Round(summary.ActualMinutes / 60m, 2) : null, actual).Description = S["The approved time."].Value;
        AddField(nameof(ProjectBudgetSummary.ActualAmount), S["Actual cost"], DataFieldType.Decimal, row => row.Summary?.ActualAmount, actual).Description = S["Approved time at cost, approved expenses and the project's other costs."].Value;
        AddField(nameof(ProjectBudgetSummary.ForecastAmount), S["Forecast at completion"], DataFieldType.Decimal, row => row.Summary?.ForecastAmount, actual).Description = S["The actual cost plus the effort that remains, at the labor budget's rate."].Value;
        AddField(nameof(ProjectBudgetSummary.PercentUsed), S["Budget used (%)"], DataFieldType.Decimal, row => row.Summary?.PercentUsed, actual);
        AddField(nameof(ProjectBudgetSummary.ForeignCurrencyCosts), S["Costs in other currencies"], DataFieldType.Integer, row => (long?)row.Summary?.ForeignCurrencyCosts, actual).Description = S["How many costs in another currency than the project's are left out of the totals."].Value;

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<ProjectIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<ProjectIndex, string>>>(StringComparer.Ordinal)
        {
            [ProjectsDataSet.ProjectIdField] = index => index.ItemId,
        };

    /// <inheritdoc/>
    protected override IEnumerable<ProjectBudgetSummaryRow> GetRows(Project document)
        => [new ProjectBudgetSummaryRow(document, null)];

    /// <inheritdoc/>
    protected override async IAsyncEnumerable<ProjectBudgetSummaryRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in base.LoadAsync(query, cancellationToken))
        {
            yield return row with { Summary = await _budgets.GetSummaryAsync(row.Project, cancellationToken) };
        }
    }

    /// <inheritdoc/>
    protected override async Task<Func<IQueryIndex<ProjectIndex>, IQueryIndex<ProjectIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
    {
        if (await _access.GetScopeAsync(context?.User, cancellationToken) is not { } scope)
        {
            return null;
        }

        if (scope.All)
        {
            return rows => rows;
        }

        var ids = ProjectReportScope.Ids(scope);

        return rows => rows.Where(index => index.ItemId.IsIn(ids));
    }
}

/// <summary>
/// A row of the project budgets against actuals data set.
/// </summary>
/// <param name="Project">The project.</param>
/// <param name="Summary">Its budget against its actuals.</param>
public sealed record ProjectBudgetSummaryRow(Project Project, ProjectBudgetSummary Summary);
