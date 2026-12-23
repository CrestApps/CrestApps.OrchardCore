using CrestApps.OrchardCore.Banking.Disbursements;

namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// How bank debits are cleared, presented again and allowed. The defaults are cautious; the business's bank and attorney
/// say what fits.
/// </summary>
public sealed class BankDebitSettings
{
    /// <summary>
    /// The default clearing time in banking days.
    /// </summary>
    public const int DefaultClearingDays = 5;

    /// <summary>
    /// The shortest clearing time in banking days: a bank has until the second banking day to return a debit for
    /// insufficient funds.
    /// </summary>
    public const int MinClearingDays = 2;

    /// <summary>
    /// The longest clearing time in banking days.
    /// </summary>
    public const int MaxClearingDays = 60;

    /// <summary>
    /// The most times a debit returned for insufficient funds may be presented again.
    /// </summary>
    public const int MaxRepresentmentLimit = 2;

    /// <summary>
    /// The longest wait before a debit is presented again, in banking days.
    /// </summary>
    public const int MaxRepresentmentDelayDays = 30;

    /// <summary>
    /// The most tries a small-deposit check can allow.
    /// </summary>
    public const int MaxCheckTries = 5;

    /// <summary>
    /// The longest time to report the small deposits, in days.
    /// </summary>
    public const int MaxCheckDays = 60;

    /// <summary>
    /// The most small-deposit checks of one account number in 30 days.
    /// </summary>
    public const int MaxChecksPerAccountLimit = 10;

    /// <summary>
    /// The default entry description.
    /// </summary>
    public const string DefaultEntryDescription = "PAYMENT";

    /// <summary>
    /// The most characters an entry description has.
    /// </summary>
    public const int MaxEntryDescriptionLength = 10;

    /// <summary>
    /// Gets or sets how many banking days after the money moved a debit counts as collected.
    /// </summary>
    public int ClearingDays { get; set; } = DefaultClearingDays;

    /// <summary>
    /// Gets or sets how many times a debit returned for insufficient funds is presented again.
    /// </summary>
    public int MaxRepresentments { get; set; } = MaxRepresentmentLimit;

    /// <summary>
    /// Gets or sets how many banking days after the return it may be presented again.
    /// </summary>
    public int RepresentmentDelayDays { get; set; } = 2;

    /// <summary>
    /// Gets or sets the largest debit, or <see langword="null"/> for no limit of the site's own.
    /// </summary>
    public decimal? MaxAmount { get; set; }

    /// <summary>
    /// Gets or sets what the payer's bank statement calls the debits, in at most ten letters, digits and spaces.
    /// </summary>
    public string EntryDescription { get; set; } = DefaultEntryDescription;

    /// <summary>
    /// Gets or sets whether an authorization goes on after the bank corrected the numbers of the account it names. Off, the
    /// account holder signs again, as they always do after a correction that a person imported by hand. Ask your bank or an
    /// attorney before turning it on.
    /// </summary>
    public bool KeepAuthorizationAfterCorrection { get; set; }

    /// <summary>
    /// Gets or sets how often an account holder may report the amounts of one check.
    /// </summary>
    public int CheckTries { get; set; } = 3;

    /// <summary>
    /// Gets or sets how many days they have.
    /// </summary>
    public int CheckDays { get; set; } = 14;

    /// <summary>
    /// Gets or sets how many checks one account number can have in 30 days, whoever adds it.
    /// </summary>
    public int MaxChecksPerAccount { get; set; } = 3;

    /// <summary>
    /// Returns whether a text can be the entry description of ordinary debits. The words with a meaning of their own in the
    /// Nacha rules are refused.
    /// </summary>
    /// <param name="value">The text.</param>
    public static bool IsEntryDescription(string value)
    {
        var text = value?.Trim();

        return !string.IsNullOrEmpty(text)
            && text.Length <= MaxEntryDescriptionLength
            && text.All(character => char.IsAsciiLetterOrDigit(character) || character == ' ')
            && !string.Equals(text, BankDebitsConstants.RetryEntryDescription, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(text, DisbursementsConstants.AccountCheckEntryDescription, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(text, "REVERSAL", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns the settings with every number inside its limits, so a value written by a recipe can't loosen them.
    /// </summary>
    public BankDebitSettings Normalized()
        => new()
        {
            ClearingDays = Math.Clamp(ClearingDays, MinClearingDays, MaxClearingDays),
            MaxRepresentments = Math.Clamp(MaxRepresentments, 0, MaxRepresentmentLimit),
            RepresentmentDelayDays = Math.Clamp(RepresentmentDelayDays, 0, MaxRepresentmentDelayDays),
            MaxAmount = MaxAmount is < 0 ? 0 : MaxAmount,
            KeepAuthorizationAfterCorrection = KeepAuthorizationAfterCorrection,
            EntryDescription = IsEntryDescription(EntryDescription) ? EntryDescription.Trim().ToUpperInvariant() : DefaultEntryDescription,
            CheckTries = Math.Clamp(CheckTries, 1, MaxCheckTries),
            CheckDays = Math.Clamp(CheckDays, 1, MaxCheckDays),
            MaxChecksPerAccount = Math.Clamp(MaxChecksPerAccount, 1, MaxChecksPerAccountLimit),
        };
}
