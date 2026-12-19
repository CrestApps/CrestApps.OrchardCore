using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

/// <summary>
/// Maps a project to the columns its list, filters and lookups need.
/// </summary>
public sealed class ProjectIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the manager.</summary>
    public string ManagerUserId { get; set; }

    /// <summary>Gets or sets the type.</summary>
    public string TypeId { get; set; }

    /// <summary>Gets or sets the agreement.</summary>
    public string AgreementId { get; set; }

    /// <summary>Gets or sets the estimate the project was made from.</summary>
    public string EstimateId { get; set; }

    /// <summary>Gets or sets the start day, at midnight UTC.</summary>
    public DateTime StartDate { get; set; }

    /// <summary>Gets or sets the target end day, at midnight UTC.</summary>
    public DateTime? TargetEndDate { get; set; }

    /// <summary>Gets or sets when the project was created, in UTC.</summary>
    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Maps <see cref="Project"/> to <see cref="ProjectIndex"/>.
/// </summary>
public sealed class ProjectIndexProvider : IndexProvider<Project>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectIndexProvider"/> class.
    /// </summary>
    public ProjectIndexProvider()
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Project> context)
        => context.For<ProjectIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(project => new ProjectIndex
            {
                ItemId = project.ItemId,
                Number = ProjectIndexing.Cut(project.Number, 50),
                Name = ProjectIndexing.Cut(project.Name, 255),
                AccountId = ProjectIndexing.Cut(project.AccountId, 26),
                Status = project.Status.ToString(),
                ManagerUserId = ProjectIndexing.Cut(project.ManagerUserId, 26),
                TypeId = ProjectIndexing.Cut(project.TypeId, 26),
                AgreementId = ProjectIndexing.Cut(project.AgreementId, 26),
                EstimateId = ProjectIndexing.Cut(project.EstimateId, 26),
                StartDate = project.StartDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                TargetEndDate = project.TargetEndDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                CreatedUtc = project.CreatedUtc,
            });
}

/// <summary>
/// One row per person who may see a project as its manager or a member of its team, for the scope filter.
/// </summary>
public sealed class ProjectMemberIndex : MapIndex
{
    /// <summary>Gets or sets the project.</summary>
    public string ProjectId { get; set; }

    /// <summary>Gets or sets the user.</summary>
    public string UserId { get; set; }
}

/// <summary>
/// Maps <see cref="Project"/> to a <see cref="ProjectMemberIndex"/> row for its manager and each team member.
/// </summary>
public sealed class ProjectMemberIndexProvider : IndexProvider<Project>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectMemberIndexProvider"/> class.
    /// </summary>
    public ProjectMemberIndexProvider()
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Project> context)
        => context.For<ProjectMemberIndex>()
            .ExclusiveToDocumentType()
            .Map(project => new[] { project.ManagerUserId }
                .Concat((project.Team ?? []).Select(member => member.UserId))
                .Where(userId => !string.IsNullOrEmpty(userId))
                .Distinct(StringComparer.Ordinal)
                .Select(userId => new ProjectMemberIndex
                {
                    ProjectId = project.ItemId,
                    UserId = ProjectIndexing.Cut(userId, 26),
                }));
}

/// <summary>
/// Maps a project task to the columns its lists, boards and the schedule need.
/// </summary>
public sealed class ProjectTaskIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the project.</summary>
    public string ProjectId { get; set; }

    /// <summary>Gets or sets the phase.</summary>
    public string PhaseId { get; set; }

    /// <summary>Gets or sets the number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the assignee.</summary>
    public string AssigneeUserId { get; set; }

    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets whether it is a milestone.</summary>
    public bool IsMilestone { get; set; }

    /// <summary>Gets or sets the order of the task in its project.</summary>
    public int SortOrder { get; set; }

    /// <summary>Gets or sets the scheduled start, in UTC.</summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>Gets or sets the scheduled finish, in UTC.</summary>
    public DateTime? FinishUtc { get; set; }
}

/// <summary>
/// Maps <see cref="ProjectTask"/> to <see cref="ProjectTaskIndex"/>.
/// </summary>
public sealed class ProjectTaskIndexProvider : IndexProvider<ProjectTask>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTaskIndexProvider"/> class.
    /// </summary>
    public ProjectTaskIndexProvider()
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ProjectTask> context)
        => context.For<ProjectTaskIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(task => new ProjectTaskIndex
            {
                ItemId = task.ItemId,
                ProjectId = ProjectIndexing.Cut(task.ProjectId, 26),
                PhaseId = ProjectIndexing.Cut(task.PhaseId, 26),
                Number = ProjectIndexing.Cut(task.Number, 50),
                Title = ProjectIndexing.Cut(task.Title, 255),
                Status = task.Status.ToString(),
                AssigneeUserId = ProjectIndexing.Cut(task.AssigneeUserId, 26),
                WorkRoleId = ProjectIndexing.Cut(task.WorkRoleId, 26),
                IsMilestone = task.IsMilestone,
                SortOrder = task.Order,
                StartUtc = task.StartUtc,
                FinishUtc = task.FinishUtc,
            });
}

/// <summary>
/// Maps a project type to its name and whether it is on.
/// </summary>
public sealed class ProjectTypeIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets whether the type can be chosen.</summary>
    public bool Active { get; set; }
}

/// <summary>
/// Maps <see cref="ProjectType"/> to <see cref="ProjectTypeIndex"/>.
/// </summary>
public sealed class ProjectTypeIndexProvider : IndexProvider<ProjectType>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTypeIndexProvider"/> class.
    /// </summary>
    public ProjectTypeIndexProvider()
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ProjectType> context)
        => context.For<ProjectTypeIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(type => new ProjectTypeIndex
            {
                ItemId = type.ItemId,
                Name = ProjectIndexing.Cut(type.Name, 255),
                Active = type.Active,
            });
}

/// <summary>
/// Maps a project template to its name, type and whether it is on.
/// </summary>
public sealed class ProjectTemplateIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the project type.</summary>
    public string TypeId { get; set; }

    /// <summary>Gets or sets whether the template can be chosen.</summary>
    public bool Active { get; set; }
}

/// <summary>
/// Maps <see cref="ProjectTemplate"/> to <see cref="ProjectTemplateIndex"/>.
/// </summary>
public sealed class ProjectTemplateIndexProvider : IndexProvider<ProjectTemplate>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTemplateIndexProvider"/> class.
    /// </summary>
    public ProjectTemplateIndexProvider()
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ProjectTemplate> context)
        => context.For<ProjectTemplateIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(template => new ProjectTemplateIndex
            {
                ItemId = template.ItemId,
                Name = ProjectIndexing.Cut(template.Name, 255),
                TypeId = ProjectIndexing.Cut(template.TypeId, 26),
                Active = template.Active,
            });
}

/// <summary>
/// Maps a change order to its project, number and status.
/// </summary>
public sealed class ChangeOrderIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the project.</summary>
    public string ProjectId { get; set; }

    /// <summary>Gets or sets the number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets when it was created, in UTC.</summary>
    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Maps <see cref="ChangeOrder"/> to <see cref="ChangeOrderIndex"/>.
/// </summary>
public sealed class ChangeOrderIndexProvider : IndexProvider<ChangeOrder>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeOrderIndexProvider"/> class.
    /// </summary>
    public ChangeOrderIndexProvider()
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ChangeOrder> context)
        => context.For<ChangeOrderIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(change => new ChangeOrderIndex
            {
                ItemId = change.ItemId,
                ProjectId = ProjectIndexing.Cut(change.ProjectId, 26),
                Number = ProjectIndexing.Cut(change.Number, 50),
                Status = change.Status.ToString(),
                CreatedUtc = change.CreatedUtc,
            });
}

/// <summary>
/// Helpers of the project indexes.
/// </summary>
internal static class ProjectIndexing
{
    public static string Cut(string value, int length)
        => value is { Length: > 0 } && value.Length > length ? value[..length] : value;
}
