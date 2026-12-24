namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// A change of a debit, told to its observers after it was saved.
/// </summary>
public sealed class BankDebitChange
{
    /// <summary>
    /// Gets or sets the debit as it is now, which can be later than the change.
    /// </summary>
    public BankDebit Debit { get; set; }

    /// <summary>
    /// Gets or sets what happened.
    /// </summary>
    public BankDebitChangeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets who did it, or <see langword="null"/> for the site itself.
    /// </summary>
    public string Actor { get; set; }
}
