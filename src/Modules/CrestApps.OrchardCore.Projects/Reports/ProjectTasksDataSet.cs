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
/// One row per task or milestone of the projects the reader may see.
/// </summary>
public sealed class ProjectTasksDataSet : IndexedReportDataSet<ProjectTask, ProjectTaskIndex>, IProjectsReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "ProjectTasks";

    /// <summary>
    /// The field of the task's id.
    /// </summary>
    public const string TaskIdField = "TaskId";

    private readonly IProjectAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTasksDataSet"/> class.
    /// </summary>
    public ProjectTasksDataSet(ISession session, IAuthorizationService authorizationService, IProjectAccessService access, IStringLocalizer<ProjectTasksDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Project tasks"], stringLocalizer["One row per task or milestone: its project, phase, status, assignee, work role, effort, scheduled dates, slack and whether it is critical."]),
            session,
            authorizationService,
            ProjectsConstants.CollectionName,
            ProjectsPermissions.ViewOwnProjects)
    {
        _access = access;

        var S = stringLocalizer;
        var task = S["Task"].Value;

        AddField(TaskIdField, S["Task ID"], DataFieldType.Text, row => row.ItemId, task).Identifier();
        AddField(ProjectsDataSet.ProjectIdField, S["Project ID"], DataFieldType.Text, row => row.ProjectId, task)
            .Identifier(new DataFieldReference(ProjectsReportDataSource.Name, ProjectsDataSet.DataSetName, ProjectsDataSet.ProjectIdField));
        AddField(nameof(ProjectTask.PhaseId), S["Phase ID"], DataFieldType.Text, row => row.PhaseId, task).Identifier();
        AddField(nameof(ProjectTask.Number), S["Number"], DataFieldType.Text, row => row.Number, task);
        AddField(nameof(ProjectTask.Title), S["Title"], DataFieldType.Text, row => row.Title, task);
        AddField(nameof(ProjectTask.Status), S["Status"], DataFieldType.Text, row => row.Status.ToString(), task);
        AddField(nameof(ProjectTask.IsMilestone), S["Milestone"], DataFieldType.Boolean, row => row.IsMilestone, task);
        AddField(nameof(ProjectTask.AssigneeUserId), S["Assignee user ID"], DataFieldType.Text, row => row.AssigneeUserId, task).Identifier();
        AddField(nameof(ProjectTask.WorkRoleId), S["Work role ID"], DataFieldType.Text, row => row.WorkRoleId, task).Identifier();
        AddField("EstimateHours", S["Estimated hours"], DataFieldType.Decimal, row => Math.Round(row.EstimateMinutes / 60m, 2), task);
        AddField("RemainingHours", S["Remaining hours"], DataFieldType.Decimal, row => Math.Round(row.RemainingMinutes / 60m, 2), task);
        AddField(nameof(ProjectTask.PercentComplete), S["Percent complete"], DataFieldType.Integer, row => (long)row.PercentComplete, task);
        AddField(nameof(ProjectTask.StartUtc), S["Start"], DataFieldType.DateTime, row => row.StartUtc, task);
        AddField(nameof(ProjectTask.FinishUtc), S["Finish"], DataFieldType.DateTime, row => row.FinishUtc, task);
        AddField("SlackHours", S["Slack hours"], DataFieldType.Decimal, row => Math.Round(row.TotalSlackMinutes / 60m, 2), task);
        AddField(nameof(ProjectTask.Critical), S["Critical"], DataFieldType.Boolean, row => row.Critical, task);
        AddField(nameof(ProjectTask.AchievedUtc), S["Achieved"], DataFieldType.DateTime, row => row.AchievedUtc, task);
        AddField(nameof(ProjectTask.CompletedUtc), S["Completed"], DataFieldType.DateTime, row => row.CompletedUtc, task);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<ProjectTaskIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<ProjectTaskIndex, string>>>(StringComparer.Ordinal)
        {
            [TaskIdField] = index => index.ItemId,
            [ProjectsDataSet.ProjectIdField] = index => index.ProjectId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<ProjectTaskIndex> columns)
    {
        columns.Text(nameof(ProjectTask.Status), nameof(ProjectTaskIndex.Status));
    }

    /// <inheritdoc/>
    protected override async Task<Func<IQueryIndex<ProjectTaskIndex>, IQueryIndex<ProjectTaskIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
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
