using CrestApps.OrchardCore.Banking.BankDebits.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// What a list of bank debits shows.
/// </summary>
public sealed class BankDebitQuery
{
    /// <summary>
    /// Gets or sets the text to look for in the payer's name and in what the debit pays, or the exact trace number.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status, or <see langword="null"/> for all.
    /// </summary>
    public BankDebitStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets whether only those a person must look at are shown.
    /// </summary>
    public bool NeedsReview { get; set; }

    /// <summary>
    /// Gets or sets the bank file, or <see langword="null"/> for all.
    /// </summary>
    public string FileId { get; set; }
}
