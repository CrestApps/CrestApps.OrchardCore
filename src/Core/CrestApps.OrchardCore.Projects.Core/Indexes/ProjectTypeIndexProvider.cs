using CrestApps.OrchardCore.Projects.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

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
