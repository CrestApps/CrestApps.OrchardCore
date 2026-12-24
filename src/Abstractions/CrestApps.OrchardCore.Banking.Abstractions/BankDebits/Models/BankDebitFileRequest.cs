namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// Asks for a bank file of the debits that wait.
/// </summary>
public sealed class BankDebitFileRequest
{
    /// <summary>
    /// Gets or sets the ACH originator that collects.
    /// </summary>
    public string OriginatorId { get; set; }

    /// <summary>
    /// Gets or sets the day the money moves, or <see langword="null"/> for the next banking day the originator can reach.
    /// </summary>
    public DateOnly? EffectiveDate { get; set; }

    /// <summary>
    /// Gets or sets the debits to collect. Every debit that waits when it is empty.
    /// </summary>
    public IReadOnlyList<string> DebitIds { get; set; } = [];
}
