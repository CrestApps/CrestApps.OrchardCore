using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Models;

/// <summary>
/// One payment of an EFT file, in no format's own terms.
/// </summary>
public sealed class EftFilePayment
{
    /// <summary>
    /// Gets or sets a value indicating whether the money is collected from the other side instead of sent to it.
    /// </summary>
    public bool IsDebit { get; set; }

    /// <summary>
    /// Gets or sets the amount, in the file's currency.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the day the money arrives.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets the other side's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the other side's bank account.
    /// </summary>
    public BankAccount Account { get; set; }

    /// <summary>
    /// Gets or sets the full account number; <see langword="null"/> while the file is only checked.
    /// </summary>
    public string AccountNumber { get; set; }

    /// <summary>
    /// Gets or sets what the payment is for, from <see cref="BankPaymentPurposes"/> or one a module adds.
    /// </summary>
    public string Purpose { get; set; }

    /// <summary>
    /// Gets or sets the reference the bank names when it returns the payment, which is unique on the site.
    /// </summary>
    public string Reference { get; set; }
}
