namespace CrestApps.OrchardCore.Banking.BankDebits.ViewModels;

/// <summary>
/// The settings of bank debits.
/// </summary>
public class BankDebitSettingsViewModel
{
    /// <summary>
    /// Gets or sets the clearing time in banking days.
    /// </summary>
    public int ClearingDays { get; set; }

    /// <summary>
    /// Gets or sets how often a debit is presented again.
    /// </summary>
    public int MaxRepresentments { get; set; }

    /// <summary>
    /// Gets or sets how many banking days pass before a debit is presented again.
    /// </summary>
    public int RepresentmentDelayDays { get; set; }

    /// <summary>
    /// Gets or sets the largest debit, or nothing for no limit.
    /// </summary>
    public string MaxAmount { get; set; }

    /// <summary>
    /// Gets or sets what the payer's statement calls the debits.
    /// </summary>
    public string EntryDescription { get; set; }

    /// <summary>
    /// Gets or sets whether an authorization goes on after the payer's bank corrected the account's numbers.
    /// </summary>
    public bool KeepAuthorizationAfterCorrection { get; set; }

    /// <summary>
    /// Gets or sets how often the amounts of small deposits can be entered.
    /// </summary>
    public int CheckTries { get; set; }

    /// <summary>
    /// Gets or sets how many days there are to enter them.
    /// </summary>
    public int CheckDays { get; set; }

    /// <summary>
    /// Gets or sets how often one account number is checked within thirty days.
    /// </summary>
    public int MaxChecksPerAccount { get; set; }
}
