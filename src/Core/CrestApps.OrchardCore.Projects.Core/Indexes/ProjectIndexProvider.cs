using CrestApps.OrchardCore.Projects.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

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
