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
/// One row per change order of the projects the reader may see: its number, title, status, effort and dates. Its amount
/// is in the budgets data set, as the line it added.
/// </summary>
public sealed class ChangeOrdersDataSet : IndexedReportDataSet<ChangeOrder, ChangeOrderIndex>, IProjectsReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "ChangeOrders";

    private readonly IProjectAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeOrdersDataSet"/> class.
    /// </summary>
    public ChangeOrdersDataSet(ISession session, IAuthorizationService authorizationService, IProjectAccessService access, IStringLocalizer<ChangeOrdersDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Change orders"], stringLocalizer["One row per change order: its project, number, title, status, the effort it adds, and when it was submitted, decided and applied."]),
            session,
            authorizationService,
            ProjectsConstants.CollectionName,
            ProjectsPermissions.ViewOwnProjects)
    {
        _access = access;

        var S = stringLocalizer;
        var change = S["Change order"].Value;

        AddField("ChangeOrderId", S["Change order ID"], DataFieldType.Text, row => row.ItemId, change).Identifier();
        AddField(ProjectsDataSet.ProjectIdField, S["Project ID"], DataFieldType.Text, row => row.ProjectId, change)
            .Identifier(new DataFieldReference(ProjectsReportDataSource.Name, ProjectsDataSet.DataSetName, ProjectsDataSet.ProjectIdField));
        AddField(nameof(ChangeOrder.Number), S["Number"], DataFieldType.Text, row => row.Number, change);
        AddField(nameof(ChangeOrder.Title), S["Title"], DataFieldType.Text, row => row.Title, change);
        AddField(nameof(ChangeOrder.Status), S["Status"], DataFieldType.Text, row => row.Status.ToString(), change);
        AddField(nameof(ChangeOrder.Category), S["Category"], DataFieldType.Text, row => row.Category.ToString(), change);
        AddField("EffortHours", S["Effort hours"], DataFieldType.Decimal, row => Math.Round(row.EffortDeltaMinutes / 60m, 2), change);
        AddField(nameof(ChangeOrder.CreatedUtc), S["Created"], DataFieldType.DateTime, row => row.CreatedUtc, change);
        AddField(nameof(ChangeOrder.SubmittedUtc), S["Submitted"], DataFieldType.DateTime, row => row.SubmittedUtc, change);
        AddField(nameof(ChangeOrder.DecidedUtc), S["Decided"], DataFieldType.DateTime, row => row.DecidedUtc, change);
        AddField(nameof(ChangeOrder.AppliedUtc), S["Applied"], DataFieldType.DateTime, row => row.AppliedUtc, change);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<ChangeOrderIndex, DateTime>> Column)? DateColumn
        => (nameof(ChangeOrder.CreatedUtc), index => index.CreatedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<ChangeOrderIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<ChangeOrderIndex, string>>>(StringComparer.Ordinal)
        {
            ["ChangeOrderId"] = index => index.ItemId,
            [ProjectsDataSet.ProjectIdField] = index => index.ProjectId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<ChangeOrderIndex> columns)
    {
        columns.Text(nameof(ChangeOrder.Status), nameof(ChangeOrderIndex.Status));
    }

    /// <inheritdoc/>
    protected override async Task<Func<IQueryIndex<ChangeOrderIndex>, IQueryIndex<ChangeOrderIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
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

        return rows => rows.Where(index => index.ProjectId.IsIn(ids));
    }
}
