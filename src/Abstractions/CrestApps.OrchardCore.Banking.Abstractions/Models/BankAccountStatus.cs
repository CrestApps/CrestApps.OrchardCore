namespace CrestApps.OrchardCore.Banking.Models;

/// <summary>
/// Where a bank account is in its verification. <see cref="BankAccountStatuses.Transitions"/> says which moves are
/// allowed.
/// </summary>
public enum BankAccountStatus
{
    /// <summary>
    /// Entered, or its number changed, and not checked yet, or to be checked again. What is to be paid from the account waits
    /// for the check, so only give this status to an account nobody knows anything bad about. A number that is known not to
    /// work is <see cref="Failed"/>.
    /// </summary>
    Unverified,

    /// <summary>
    /// A check was started, such as a zero-amount test entry, and no answer came back yet.
    /// </summary>
    VerificationSent,

    /// <summary>
    /// Checked: payments can go to it.
    /// </summary>
    Verified,

    /// <summary>
    /// The check failed, the bank returned a payment, or the number no longer works. What is to be paid from the account ends
    /// instead of waiting. It can be checked or linked again, or get other numbers.
    /// </summary>
    Failed,

    /// <summary>
    /// No longer used. A closed account never opens again; add a new one instead.
    /// </summary>
    Closed,
}
