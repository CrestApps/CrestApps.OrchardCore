namespace CrestApps.OrchardCore.Banking.EftOrigination.Models;

/// <summary>
/// The payments to write to an EFT file, from one of the business's accounts.
/// </summary>
public sealed class EftFileCreateRequest
{
    /// <summary>
    /// Gets or sets the business's own account.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets why the account numbers are read, which is recorded with each of them.
    /// </summary>
    public string RevealReason { get; set; }

    /// <summary>
    /// Gets or sets the payments.
    /// </summary>
    public IList<EftFileCreateEntry> Entries { get; set; } = [];
}
