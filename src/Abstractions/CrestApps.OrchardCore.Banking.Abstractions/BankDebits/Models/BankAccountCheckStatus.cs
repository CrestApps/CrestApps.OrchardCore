namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// Where the check of a bank account by small deposits stands.
/// </summary>
public enum BankAccountCheckStatus
{
    /// <summary>
    /// The deposits are recorded and not in a bank file yet.
    /// </summary>
    Sending,

    /// <summary>
    /// The deposits were written to a bank file, and the account holder reports the amounts when they see them.
    /// </summary>
    Sent,

    /// <summary>
    /// The account holder reported the right amounts.
    /// </summary>
    Passed,

    /// <summary>
    /// Every try was wrong.
    /// </summary>
    Failed,

    /// <summary>
    /// The time to report the amounts ended.
    /// </summary>
    Expired,

    /// <summary>
    /// A deposit came back, or never reached the bank.
    /// </summary>
    Returned,
}
