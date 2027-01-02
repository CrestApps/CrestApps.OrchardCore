using CrestApps.OrchardCore.Projects.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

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
