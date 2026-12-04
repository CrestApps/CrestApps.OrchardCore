namespace CrestApps.OrchardCore.MailingLists.Core.Sync;

/// <summary>
/// Where the daily reconciliation of a list with its provider stands, kept in the list's properties.
/// </summary>
public sealed class MailingListReconciliationState
{
    /// <summary>
    /// Gets or sets when the last reconciliation started (UTC); the next one reads the provider's changes since then.
    /// While a pass is unfinished, it is the start of that pass's window.
    /// </summary>
    public DateTime? LastRunUtc { get; set; }

    /// <summary>
    /// Gets or sets the provider's cursor the next run goes on reading from, when the last run stopped at
    /// <see cref="MailingListReconciliation.MaxPagesPerList"/> pages with changes left; otherwise, <see langword="null"/>.
    /// </summary>
    public string Cursor { get; set; }

    /// <summary>
    /// Gets or sets when the first run of an unfinished pass started (UTC); once the pass is done, the next one reads
    /// the changes since then.
    /// </summary>
    public DateTime? PassStartedUtc { get; set; }

    /// <summary>
    /// Gets or sets how many changes the last reconciliation applied.
    /// </summary>
    public int LastApplied { get; set; }

    /// <summary>
    /// Gets or sets the error of the last reconciliation, when it failed or stopped with changes left.
    /// </summary>
    public string LastError { get; set; }
}
