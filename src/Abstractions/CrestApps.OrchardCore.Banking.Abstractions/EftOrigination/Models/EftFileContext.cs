using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Models;

/// <summary>
/// What a format checks and writes.
/// </summary>
public sealed class EftFileContext
{
    /// <summary>
    /// Gets or sets the originator.
    /// </summary>
    public EftOriginatorProfile Originator { get; set; }

    /// <summary>
    /// Gets or sets the business's own account.
    /// </summary>
    public BankAccount Account { get; set; }

    /// <summary>
    /// Gets or sets the full number of the business's account; <see langword="null"/> while the file is only checked.
    /// </summary>
    public string AccountNumber { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the site's day the file is made.
    /// </summary>
    public DateOnly CreationDate { get; set; }

    /// <summary>
    /// Gets or sets the number of the file, within the format's <see cref="EftNumbering"/>.
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the file only tests the bank's side.
    /// </summary>
    public bool IsTest { get; set; }

    /// <summary>
    /// Gets or sets the payments.
    /// </summary>
    public IReadOnlyList<EftFilePayment> Payments { get; set; } = [];
}
