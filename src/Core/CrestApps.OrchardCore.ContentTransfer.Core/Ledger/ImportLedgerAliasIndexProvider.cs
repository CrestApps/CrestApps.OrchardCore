using CrestApps.OrchardCore.Records;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Maps the other names of a ledger entry to their index.
/// </summary>
public sealed class ImportLedgerAliasIndexProvider : IndexProvider<ImportLedgerEntry>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImportLedgerAliasIndexProvider"/> class.
    /// </summary>
    public ImportLedgerAliasIndexProvider()
    {
        CollectionName = ImportLedgerConstants.CollectionName;
    }

    /// <summary>
    /// Makes the key of a name.
    /// </summary>
    /// <param name="sourceSystem">The other system.</param>
    /// <param name="alias">The name.</param>
    /// <returns>The key.</returns>
    public static string ComputeKey(string sourceSystem, string alias)
        => ImportLedgerEntryKey.Compute(new ExternalRecordKey(sourceSystem, "alias", alias), dryRunId: null);

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ImportLedgerEntry> context)
    {
        context
            .For<ImportLedgerAliasIndex>()
            .ExclusiveToDocumentType()
            .Map(entry => entry.IsDryRun || entry.Aliases is null
                ? []
                : entry.Aliases.Distinct(StringComparer.Ordinal).Select(alias => new ImportLedgerAliasIndex { AliasKey = ComputeKey(entry.SourceSystem, alias) }));
    }
}
