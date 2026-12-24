using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Indexes;

/// <summary>
/// The columns account checks are found by.
/// </summary>
public sealed class BankAccountCheckIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the account.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the bank and the last digits of the account's number.
    /// </summary>
    public string AccountKey { get; set; }

    /// <summary>
    /// Gets or sets when it started, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
