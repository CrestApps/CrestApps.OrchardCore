using System.Linq.Expressions;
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
/// One row per budget line of the projects the reader may see: its phase, category, hours and amount, and the change
/// order that added it. It is all money, so it needs <see cref="ProjectsPermissions.ViewProjectFinancials"/>.
/// </summary>
public sealed class ProjectBudgetLinesDataSet : IndexedReportDataSet<Project, ProjectIndex, ProjectBudgetLineRow>, IProjectsReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "ProjectBudgetLines";

    private readonly IProjectAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectBudgetLinesDataSet"/> class.
    /// </summary>
    public ProjectBudgetLinesDataSet(ISession session, IAuthorizationService authorizationService, IProjectAccessService access, IStringLocalizer<ProjectBudgetLinesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Project budgets"], stringLocalizer["One row per budget line of each project: its phase, category, hours and amount at cost, and the change order that added it."]),
            session,
            authorizationService,
            ProjectsConstants.CollectionName,
            ProjectsPermissions.ViewProjectFinancials)
    {
        _access = access;

        var S = stringLocalizer;
        var budget = S["Budget"].Value;

        AddField(ProjectsDataSet.ProjectIdField, S["Project ID"], DataFieldType.Text, row => row.Project.ItemId, budget)
            .Identifier(new DataFieldReference(ProjectsReportDataSource.Name, ProjectsDataSet.DataSetName, ProjectsDataSet.ProjectIdField));
        AddField("LineId", S["Budget line ID"], DataFieldType.Text, row => row.Line.Id, budget).Identifier();
        AddField(nameof(ProjectBudgetLine.PhaseId), S["Phase ID"], DataFieldType.Text, row => row.Line.PhaseId, budget).Identifier();
        AddField("PhaseName", S["Phase"], DataFieldType.Text, row => row.Project.Phases?.FirstOrDefault(phase => phase.Id == row.Line.PhaseId)?.Name, budget);
        AddField(nameof(ProjectBudgetLine.Category), S["Category"], DataFieldType.Text, row => row.Line.Category.ToString(), budget);
        AddField(nameof(ProjectBudgetLine.Description), S["Description"], DataFieldType.Text, row => row.Line.Description, budget);
        AddField(nameof(ProjectBudgetLine.Hours), S["Hours"], DataFieldType.Decimal, row => row.Line.Hours, budget);
        AddField(nameof(ProjectBudgetLine.Amount), S["Amount"], DataFieldType.Decimal, row => row.Line.Amount, budget);
        AddField(nameof(Project.Currency), S["Currency"], DataFieldType.Text, row => row.Project.Currency, budget);
        AddField(nameof(ProjectBudgetLine.ChangeOrderId), S["Change order ID"], DataFieldType.Text, row => row.Line.ChangeOrderId, budget).Identifier();

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<ProjectIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<ProjectIndex, string>>>(StringComparer.Ordinal)
        {
            [ProjectsDataSet.ProjectIdField] = index => index.ItemId,
        };

    /// <inheritdoc/>
    protected override IEnumerable<ProjectBudgetLineRow> GetRows(Project document)
        => (document.BudgetLines ?? []).Select(line => new ProjectBudgetLineRow(document, line));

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
