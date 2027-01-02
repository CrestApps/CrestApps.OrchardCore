namespace CrestApps.OrchardCore.Banking.EftOrigination.ViewModels;

/// <summary>
/// The EFT originator card on one of the business's bank accounts.
/// </summary>
public class BankAccountEftOriginatorViewModel
{
    /// <summary>
    /// Gets or sets the bank account.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the originator, if the account has one.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the originator's name.
    /// </summary>
    public string ProfileName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the originator is on.
    /// </summary>
    public bool IsEnabled { get; set; }
}
