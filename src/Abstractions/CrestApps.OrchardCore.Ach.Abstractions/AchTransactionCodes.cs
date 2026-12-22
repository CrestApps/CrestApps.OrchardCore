namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// The transaction codes of entries to checking and savings accounts: credits, debits, their zero-amount test entries
/// (prenotes), and the entries of a bank's return file that send a credit or a debit back.
/// </summary>
public static class AchTransactionCodes
{
    /// <summary>
    /// A return, or a notification of change, of a credit to a checking account. Only a return file holds it.
    /// </summary>
    public const string CheckingCreditReturn = "21";

    /// <summary>
    /// A credit to a checking account.
    /// </summary>
    public const string CheckingCredit = "22";

    /// <summary>
    /// A prenote of a credit to a checking account.
    /// </summary>
    public const string CheckingCreditPrenote = "23";

    /// <summary>
    /// A return, or a notification of change, of a debit of a checking account. Only a return file holds it.
    /// </summary>
    public const string CheckingDebitReturn = "26";

    /// <summary>
    /// A debit of a checking account.
    /// </summary>
    public const string CheckingDebit = "27";

    /// <summary>
    /// A prenote of a debit of a checking account.
    /// </summary>
    public const string CheckingDebitPrenote = "28";

    /// <summary>
    /// A return, or a notification of change, of a credit to a savings account. Only a return file holds it.
    /// </summary>
    public const string SavingsCreditReturn = "31";

    /// <summary>
    /// A credit to a savings account.
    /// </summary>
    public const string SavingsCredit = "32";

    /// <summary>
    /// A prenote of a credit to a savings account.
    /// </summary>
    public const string SavingsCreditPrenote = "33";

    /// <summary>
    /// A return, or a notification of change, of a debit of a savings account. Only a return file holds it.
    /// </summary>
    public const string SavingsDebitReturn = "36";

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
    /// Returns whether a code is one of the checking or savings codes an originator sends.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> for 22, 23, 27, 28, 32, 33, 37 and 38.</returns>
    public static bool IsKnown(string code)
        => code is CheckingCredit or CheckingCreditPrenote or CheckingDebit or CheckingDebitPrenote
            or SavingsCredit or SavingsCreditPrenote or SavingsDebit or SavingsDebitPrenote;

    /// <summary>
    /// Returns whether an entry with this code counts as a debit in a file's totals: a debit, a debit prenote or the
    /// return of a debit.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> for 26, 27, 28, 36, 37 and 38.</returns>
    public static bool IsDebit(string code)
        => code is CheckingDebit or CheckingDebitPrenote or CheckingDebitReturn
            or SavingsDebit or SavingsDebitPrenote or SavingsDebitReturn;

    /// <summary>
    /// Returns whether an entry with this code counts as a credit in a file's totals: a credit, a credit prenote or the
    /// return of a credit.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> for 21, 22, 23, 31, 32 and 33.</returns>
    public static bool IsCredit(string code)
        => code is CheckingCredit or CheckingCreditPrenote or CheckingCreditReturn
            or SavingsCredit or SavingsCreditPrenote or SavingsCreditReturn;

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
    /// <returns>The kind, or <see langword="null"/> for a code an originator doesn't send, such as a return code.</returns>
    public static AchAccountType? AccountTypeOf(string code)
        => code switch
        {
            CheckingCredit or CheckingCreditPrenote or CheckingDebit or CheckingDebitPrenote => AchAccountType.Checking,
            SavingsCredit or SavingsCreditPrenote or SavingsDebit or SavingsDebitPrenote => AchAccountType.Savings,
            _ => null,
        };
}
