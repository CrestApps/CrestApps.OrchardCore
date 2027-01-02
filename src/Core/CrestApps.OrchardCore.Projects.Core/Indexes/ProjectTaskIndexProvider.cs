using CrestApps.OrchardCore.Projects.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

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
