using CrestApps.OrchardCore.Projects.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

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
