using YesSql.Indexes;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Finds the ledger entry of a record by another name the other system has for it. An entry has a row for each name.
/// </summary>
public sealed class ImportLedgerAliasIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the id of the entry's document.
    /// </summary>
    public long DocumentId { get; set; }

    /// <summary>
    /// Gets or sets a hash of the other system and the name, which <see cref="ImportLedgerAliasIndexProvider.ComputeKey"/> makes.
    /// </summary>
    public string AliasKey { get; set; }
}
