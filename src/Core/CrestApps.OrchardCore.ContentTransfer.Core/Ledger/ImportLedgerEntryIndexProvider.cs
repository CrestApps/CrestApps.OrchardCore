using YesSql.Indexes;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Maps a ledger entry to its index.
/// </summary>
public sealed class ImportLedgerEntryIndexProvider : IndexProvider<ImportLedgerEntry>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImportLedgerEntryIndexProvider"/> class.
    /// </summary>
    public ImportLedgerEntryIndexProvider()
    {
        CollectionName = ImportLedgerConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ImportLedgerEntry> context)
    {
        context
            .For<ImportLedgerEntryIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new ImportLedgerEntryIndex
            {
                ItemId = entry.ItemId,
                EntryKey = ImportLedgerEntryKey.Compute(entry.GetKey(), entry.IsDryRun ? entry.RunId : null),
                RunId = entry.RunId,
                SourceSystem = entry.SourceSystem,
                SourceKind = entry.SourceKind,
                Outcome = entry.Outcome,
                ReasonCode = entry.Reason?.Code,
                GroupId = entry.GroupId,
                TargetKind = entry.Target.Kind,
                TargetId = entry.Target.Id,
                PersonId = entry.PersonId,
                IsDryRun = entry.IsDryRun,
                ModifiedUtc = entry.ModifiedUtc,
            });
    }
}
