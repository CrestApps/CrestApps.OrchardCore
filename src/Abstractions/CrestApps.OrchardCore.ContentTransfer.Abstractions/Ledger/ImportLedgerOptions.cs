namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// The settings of the import ledger, read from <see cref="ImportLedgerConstants.ConfigurationSection"/>.
/// </summary>
public sealed class ImportLedgerOptions
{
    /// <summary>
    /// Gets or sets how many days the rows of a dry run are kept. Zero keeps them. The run and its totals always stay,
    /// and so do the rows of a real run, because a later run, a report and the old addresses read them.
    /// </summary>
    public double DryRunRetentionDays { get; set; } = 30;
}
