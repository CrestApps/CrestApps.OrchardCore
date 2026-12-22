namespace CrestApps.OrchardCore.Banking.Models;

/// <summary>
/// A change of an account's details that its own bank asked for. The bank answers for it, so it is still the account that
/// was verified, unlike when a person enters another number.
/// </summary>
public sealed class BankAccountCorrection
{
    /// <summary>
    /// Gets or sets whether the numbers changed, and not only the kind of account.
    /// </summary>
    public bool NumbersChanged { get; set; }

    /// <summary>
    /// Gets or sets whether the site fetched the correction from the bank itself. Anyone can write a file that a person
    /// imports, so without this nobody knows that the bank asked for it.
    /// </summary>
    public bool IsFromBank { get; set; }

    /// <summary>
    /// Gets or sets when it was applied, in UTC.
    /// </summary>
    public DateTime CorrectedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the numbers had changed before it, in UTC, or <see langword="null"/> when they never had.
    /// </summary>
    public DateTime? PreviousChangedUtc { get; set; }

    /// <summary>
    /// Gets or sets the last digits before it.
    /// </summary>
    public string PreviousLastDigits { get; set; }
}
