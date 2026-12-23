namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// What happened to a debit.
/// </summary>
public enum BankDebitChangeKind
{
    /// <summary>
    /// It was made.
    /// </summary>
    Created,

    /// <summary>
    /// It was put in a bank file.
    /// </summary>
    Batched,

    /// <summary>
    /// Its bank file was rejected or not sent, so it waits for another one.
    /// </summary>
    Unbatched,

    /// <summary>
    /// Its bank file was sent.
    /// </summary>
    Transmitted,

    /// <summary>
    /// The clearing time passed without a return.
    /// </summary>
    Cleared,

    /// <summary>
    /// The bank returned it for insufficient funds and it is presented once more.
    /// </summary>
    Represented,

    /// <summary>
    /// The bank returned it and it is not presented again.
    /// </summary>
    Returned,

    /// <summary>
    /// It ended without having been sent.
    /// </summary>
    Canceled,

    /// <summary>
    /// A person recorded that they dealt with it.
    /// </summary>
    Reviewed,
}
