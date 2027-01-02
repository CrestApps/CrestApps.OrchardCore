using CrestApps.OrchardCore.Projects.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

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
