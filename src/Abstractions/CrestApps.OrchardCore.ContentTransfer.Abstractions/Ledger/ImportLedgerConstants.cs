namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// The names the import ledger is known by.
/// </summary>
public static class ImportLedgerConstants
{
    /// <summary>
    /// The id of the Import Ledger feature.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.ContentTransfer.ImportLedger";

    /// <summary>
    /// The YesSql collection that holds the runs and the entries.
    /// </summary>
    public const string CollectionName = "ImportLedger";

    /// <summary>
    /// The configuration section of <see cref="ImportLedgerOptions"/>.
    /// </summary>
    public const string ConfigurationSection = "CrestApps:ContentTransfer:ImportLedger";
}
