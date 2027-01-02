using CrestApps.OrchardCore.SiteBackups.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.SiteBackups.Core.Indexes;

/// <summary>
/// Maps backups to <see cref="SiteBackupIndex"/>.
/// </summary>
public sealed class SiteBackupIndexProvider : IndexProvider<SiteBackup>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupIndexProvider"/> class.
    /// </summary>
    public SiteBackupIndexProvider()
    {
        CollectionName = SiteBackupsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<SiteBackup> context)
        => context
            .For<SiteBackupIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(backup => new SiteBackupIndex
            {
                ItemId = backup.ItemId,
                SiteId = backup.SiteId,
                Status = backup.Status,
                CreatedUtc = backup.CreatedUtc,
                TakenUtc = backup.TakenUtc,
                EndedUtc = backup.EndedUtc,
            });
}
