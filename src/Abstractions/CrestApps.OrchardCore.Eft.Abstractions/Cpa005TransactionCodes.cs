namespace CrestApps.OrchardCore.Eft;

/// <summary>
/// The transaction codes of Payments Canada Standard 007 a business most often sends. They say what a payment is for. Codes
/// for governments and between banks are left out.
/// </summary>
public static class Cpa005TransactionCodes
{
    /// <summary>
    /// A payroll deposit.
    /// </summary>
    public const string Payroll = "200";

    /// <summary>
    /// A dividend.
    /// </summary>
    public const string Dividend = "250";

    /// <summary>
    /// Rent or a lease.
    /// </summary>
    public const string Rent = "400";

    /// <summary>
    /// A bill payment.
    /// </summary>
    public const string BillPayment = "430";

    /// <summary>
    /// Any other payment.
    /// </summary>
    public const string Miscellaneous = "450";

    /// <summary>
    /// An expense payment.
    /// </summary>
    public const string Expense = "452";

    /// <summary>
    /// A payment to a supplier.
    /// </summary>
    public const string AccountsPayable = "460";

    /// <summary>
    /// Returns whether a code has the form of a transaction code: three digits, 200 or more. The bank decides which ones
    /// a business may use.
    /// </summary>
    /// <param name="value">The code.</param>
    /// <returns><see langword="true"/> when it has that form.</returns>
    public static bool IsValid(string value)
        => value is { Length: 3 } && value.All(char.IsAsciiDigit) && value[0] >= '2';
}
