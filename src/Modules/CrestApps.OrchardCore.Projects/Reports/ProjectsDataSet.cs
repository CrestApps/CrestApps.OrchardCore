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
/// One row per project the reader may see: number, name, account, status, health, manager and dates.
/// </summary>
public sealed class ProjectsDataSet : IndexedReportDataSet<Project, ProjectIndex>, IProjectsReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "Projects";

    /// <summary>
    /// The field of the project's id.
    /// </summary>
    public const string ProjectIdField = "ProjectId";

    private readonly IProjectAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectsDataSet"/> class.
    /// </summary>
    public ProjectsDataSet(ISession session, IAuthorizationService authorizationService, IProjectAccessService access, IStringLocalizer<ProjectsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Projects"], stringLocalizer["One row per project: its number, name, account, type, status, health, manager, dates and schedule."]),
            session,
            authorizationService,
            ProjectsConstants.CollectionName,
            ProjectsPermissions.ViewOwnProjects)
    {
        _access = access;

        var S = stringLocalizer;
        var project = S["Project"].Value;

        AddField(ProjectIdField, S["Project ID"], DataFieldType.Text, row => row.ItemId, project).Identifier();
        AddField(nameof(Project.Number), S["Number"], DataFieldType.Text, row => row.Number, project);
        AddField(nameof(Project.Name), S["Name"], DataFieldType.Text, row => row.Name, project);
        AddField(nameof(Project.AccountId), S["Account ID"], DataFieldType.Text, row => row.AccountId, project).Identifier();
        AddField(nameof(Project.AgreementId), S["Agreement ID"], DataFieldType.Text, row => row.AgreementId, project).Identifier();
        AddField(nameof(Project.TypeId), S["Project type ID"], DataFieldType.Text, row => row.TypeId, project).Identifier();
        AddField(nameof(Project.Status), S["Status"], DataFieldType.Text, row => row.Status.ToString(), project);
        AddField(nameof(Project.Health), S["Health"], DataFieldType.Text, row => row.Health.ToString(), project);
        AddField(nameof(Project.ManagerUserId), S["Manager user ID"], DataFieldType.Text, row => row.ManagerUserId, project).Identifier();
        AddField(nameof(Project.BillingMethod), S["Billing method"], DataFieldType.Text, row => row.BillingMethod.ToString(), project);
        AddField(nameof(Project.StartDate), S["Start"], DataFieldType.Date, row => row.StartDate.ToDateTime(TimeOnly.MinValue), project);
        AddField(nameof(Project.TargetEndDate), S["Target end"], DataFieldType.Date, row => row.TargetEndDate?.ToDateTime(TimeOnly.MinValue), project);
        AddField(nameof(Project.ScheduledFinishUtc), S["Scheduled finish"], DataFieldType.DateTime, row => row.ScheduledFinishUtc, project);
        AddField(nameof(Project.CreatedUtc), S["Created"], DataFieldType.DateTime, row => row.CreatedUtc, project);
        AddField(nameof(Project.ClosedUtc), S["Closed"], DataFieldType.DateTime, row => row.ClosedUtc, project);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<ProjectIndex, DateTime>> Column)? DateColumn
        => (nameof(Project.CreatedUtc), index => index.CreatedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<ProjectIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<ProjectIndex, string>>>(StringComparer.Ordinal)
        {
            [ProjectIdField] = index => index.ItemId,
            [nameof(Project.AccountId)] = index => index.AccountId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<ProjectIndex> columns)
    {
        columns.Text(nameof(Project.Status), nameof(ProjectIndex.Status));
        columns.Text(nameof(Project.Number), nameof(ProjectIndex.Number));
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
