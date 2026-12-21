namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// The transaction codes of entries to checking and savings accounts: credits, debits and their zero-amount test
/// entries (prenotes).
/// </summary>
public static class AchTransactionCodes
{
    /// <summary>
    /// A credit to a checking account.
    /// </summary>
    public const string CheckingCredit = "22";

    /// <summary>
    /// A prenote of a credit to a checking account.
    /// </summary>
    public const string CheckingCreditPrenote = "23";

    /// <summary>
    /// A debit of a checking account.
    /// </summary>
    public const string CheckingDebit = "27";

    /// <summary>
    /// A prenote of a debit of a checking account.
    /// </summary>
    public const string CheckingDebitPrenote = "28";

    /// <summary>
    /// A credit to a savings account.
    /// </summary>
    public const string SavingsCredit = "32";

    /// <summary>
    /// A prenote of a credit to a savings account.
    /// </summary>
    public const string SavingsCreditPrenote = "33";

    /// <summary>
    /// A debit of a savings account.
    /// </summary>
    public const string SavingsDebit = "37";

    /// <summary>
    /// A prenote of a debit of a savings account.
    /// </summary>
    public const string SavingsDebitPrenote = "38";

    /// <summary>
    /// Returns the transaction code of an entry.
    /// </summary>
    /// <param name="accountType">The kind of account.</param>
    /// <param name="isDebit">Whether the entry takes money from the account rather than sends it there.</param>
    /// <param name="isPrenote">Whether the entry is a zero-amount test of the account.</param>
    /// <returns>The two-digit code.</returns>
    public static string For(AchAccountType accountType, bool isDebit, bool isPrenote)
        => (accountType, isDebit, isPrenote) switch
        {
            (AchAccountType.Savings, false, false) => SavingsCredit,
            (AchAccountType.Savings, false, true) => SavingsCreditPrenote,
            (AchAccountType.Savings, true, false) => SavingsDebit,
            (AchAccountType.Savings, true, true) => SavingsDebitPrenote,
            (_, false, false) => CheckingCredit,
            (_, false, true) => CheckingCreditPrenote,
            (_, true, false) => CheckingDebit,
            _ => CheckingDebitPrenote,
        };

    /// <summary>
    /// Returns whether a code is one of the checking or savings codes this library knows.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> for 22, 23, 27, 28, 32, 33, 37 and 38.</returns>
    public static bool IsKnown(string code)
        => code is CheckingCredit or CheckingCreditPrenote or CheckingDebit or CheckingDebitPrenote
            or SavingsCredit or SavingsCreditPrenote or SavingsDebit or SavingsDebitPrenote;

    /// <summary>
    /// Returns whether a code is a debit or a debit prenote.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> for 27, 28, 37 and 38.</returns>
    public static bool IsDebit(string code)
        => code is CheckingDebit or CheckingDebitPrenote or SavingsDebit or SavingsDebitPrenote;

    /// <summary>
    /// Returns whether a code is a credit or a credit prenote.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> for 22, 23, 32 and 33.</returns>
    public static bool IsCredit(string code)
        => code is CheckingCredit or CheckingCreditPrenote or SavingsCredit or SavingsCreditPrenote;

    /// <summary>
    /// Returns whether a code is a prenote.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> for 23, 28, 33 and 38.</returns>
    public static bool IsPrenote(string code)
        => code is CheckingCreditPrenote or CheckingDebitPrenote or SavingsCreditPrenote or SavingsDebitPrenote;

    /// <summary>
    /// Returns the kind of account a code goes to.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The kind, or <see langword="null"/> for a code this library doesn't know.</returns>
    public static AchAccountType? AccountTypeOf(string code)
        => code switch
        {
            CheckingCredit or CheckingCreditPrenote or CheckingDebit or CheckingDebitPrenote => AchAccountType.Checking,
            SavingsCredit or SavingsCreditPrenote or SavingsDebit or SavingsDebitPrenote => AchAccountType.Savings,
            _ => null,
        };
}
