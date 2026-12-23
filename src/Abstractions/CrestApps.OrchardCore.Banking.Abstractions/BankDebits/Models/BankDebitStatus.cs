namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// Where a bank debit stands.
/// </summary>
public enum BankDebitStatus
{
    /// <summary>
    /// It waits for a bank file. No money moves.
    /// </summary>
    Created,

    /// <summary>
    /// It is in a bank file that is not recorded as sent.
    /// </summary>
    Batched,

    /// <summary>
    /// Its bank file was sent, and the day the money moves has not come.
    /// </summary>
    Transmitted,

    /// <summary>
    /// The money moved, and the bank can still return it within the clearing time.
    /// </summary>
    Settling,

    /// <summary>
    /// The clearing time passed without a return. The bank can still return it later, such as when the account holder says they never authorized it.
    /// </summary>
    Cleared,

    /// <summary>
    /// The bank returned it and it is not presented again.
    /// </summary>
    Returned,

    /// <summary>
    /// It ended without having been sent.
    /// </summary>
    Canceled,
}
