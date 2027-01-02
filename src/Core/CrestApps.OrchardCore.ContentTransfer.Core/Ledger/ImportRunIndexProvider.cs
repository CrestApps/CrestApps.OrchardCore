using YesSql.Indexes;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Maps an import run to its index.
/// </summary>
public sealed class ImportRunIndexProvider : IndexProvider<ImportRun>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImportRunIndexProvider"/> class.
    /// </summary>
    public ImportRunIndexProvider()
    {
        CollectionName = ImportLedgerConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ImportRun> context)
    {
        context
            .For<ImportRunIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(run => new ImportRunIndex
            {
                ItemId = run.ItemId,
                Importer = run.Importer,
                Status = run.Status,
                CreatedUtc = run.CreatedUtc,
            });
    }
}
