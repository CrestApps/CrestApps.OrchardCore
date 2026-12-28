using System.Linq.Expressions;
using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Projects.Reports;

/// <summary>
/// A data set of the Projects data source.
/// </summary>
public interface IProjectsReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The Projects data source, for reports and data pipelines: the project portfolio, the tasks and milestones, and the
/// budgets. Every data set reads only the projects the reader may see, and money only with
/// <see cref="ProjectsPermissions.ViewProjectFinancials"/>.
/// </summary>
public sealed class ProjectsReportDataSource : RecordDataSource, IDataSource
{
    private readonly IProjectsReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectsReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public ProjectsReportDataSource(IEnumerable<IProjectsReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "Projects";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ProjectsReportDataSource>("Projects");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<ProjectsReportDataSource>("The projects the reader may see: their status, health and dates, their tasks and milestones, and their budgets against actuals.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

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

/// <summary>
/// A row of the project budgets data set.
/// </summary>
/// <param name="Project">The project.</param>
/// <param name="Line">The budget line.</param>
public sealed record ProjectBudgetLineRow(Project Project, ProjectBudgetLine Line);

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

/// <summary>
/// The project ids of a scope, for an IN clause.
/// </summary>
internal static class ProjectReportScope
{
    // A value no id ever has, so an empty list matches nothing in an IN clause.
    private static readonly string[] _none = ["\u0000"];

    public static string[] Ids(ProjectScope scope)
        => scope.ProjectIds is { Count: > 0 } ? [.. scope.ProjectIds] : _none;
}
