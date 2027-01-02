using CrestApps.OrchardCore.SiteBackups.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.SiteBackups.Core.Indexes;

/// <summary>
/// Maps restores to <see cref="SiteRestoreIndex"/>.
/// </summary>
public sealed class SiteRestoreIndexProvider : IndexProvider<SiteRestore>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SiteRestoreIndexProvider"/> class.
    /// </summary>
    public SiteRestoreIndexProvider()
    {
        CollectionName = SiteBackupsConstants.RestoreCollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<SiteRestore> context)
        => context
            .For<SiteRestoreIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(restore => new SiteRestoreIndex
            {
                ItemId = restore.ItemId,
                SiteId = restore.SiteId,
                Kind = restore.Kind,
                Status = restore.Status,
                CreatedUtc = restore.CreatedUtc,
            });
}
