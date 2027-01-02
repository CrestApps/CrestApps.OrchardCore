namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// Whether a sync log entry goes to the accounting package or comes from it.
/// </summary>
public enum AccountingSyncDirection
{
    /// <summary>
    /// The entry sends a record of the site to the accounting package.
    /// </summary>
    Export,

    /// <summary>
    /// The entry brings a record of the accounting package to the site.
    /// </summary>
    Import,
}
