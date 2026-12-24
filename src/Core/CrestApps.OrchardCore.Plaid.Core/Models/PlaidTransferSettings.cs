namespace CrestApps.OrchardCore.Plaid.Models;

/// <summary>
/// The site's Plaid Transfer settings, on the Plaid settings page.
/// </summary>
public class PlaidTransferSettings
{
    /// <summary>
    /// Gets or sets whether money goes by Same Day ACH instead of standard ACH. Same Day ACH costs more and has a lower
    /// limit per transfer.
    /// </summary>
    public bool SameDayAch { get; set; }

    /// <summary>
    /// Gets or sets whether a bank account that was not linked through Plaid Link is sent to by its account and routing
    /// numbers, through <c>/transfer/migrate_account</c>. Plaid turns that endpoint on for an account on request.
    /// </summary>
    public bool SendToAccountsEnteredByNumber { get; set; }

    /// <summary>
    /// Gets or sets the Plaid Ledger the money leaves from, or <see langword="null"/> for the default ledger.
    /// </summary>
    public string LedgerId { get; set; }

    /// <summary>
    /// Gets or sets how many days before a batch's arrival date it may be sent at the earliest. Plaid sends a transfer
    /// at once, so a batch for a later day would pay early.
    /// </summary>
    public int MaxDaysEarly { get; set; } = 3;
}
