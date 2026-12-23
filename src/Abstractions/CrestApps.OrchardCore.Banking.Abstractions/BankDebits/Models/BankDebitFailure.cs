namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// Why a debit ended without the money, which decides what whoever asked for it may do next.
/// </summary>
public enum BankDebitFailure
{
    /// <summary>
    /// It did not fail.
    /// </summary>
    None,

    /// <summary>
    /// The account had too little money each time the debit was presented.
    /// </summary>
    InsufficientFunds,

    /// <summary>
    /// The account is closed, does not exist or is no longer verified: another account is needed.
    /// </summary>
    AccountUnusable,

    /// <summary>
    /// The account holder revoked the authorization or says there was none: nothing more may be debited on it.
    /// </summary>
    AuthorizationRevoked,

    /// <summary>
    /// Another reason, which a person looks at.
    /// </summary>
    Other,

    /// <summary>
    /// The authorization names another account than the one its payment method stands for, so nobody knows which one the
    /// account holder meant. Staff correct it.
    /// </summary>
    AuthorizationMismatch,

    /// <summary>
    /// The balance was settled another way, or less is owed than the debit takes. Nothing was collected. The debit is never
    /// made smaller: whoever asked for it decides whether to ask for the rest.
    /// </summary>
    NoLongerOwed,
}
