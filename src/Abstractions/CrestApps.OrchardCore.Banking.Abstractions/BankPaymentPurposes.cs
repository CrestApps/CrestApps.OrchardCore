namespace CrestApps.OrchardCore.Banking;

/// <summary>
/// What a bank payment is for, said by whoever asks for it. Each bank file format maps a purpose to its own code. Open: a
/// module can use its own purpose, which a format that doesn't know it writes with the code of any other payment.
/// </summary>
public static class BankPaymentPurposes
{
    /// <summary>
    /// Pay.
    /// </summary>
    public const string Payroll = "Payroll";

    /// <summary>
    /// A dividend.
    /// </summary>
    public const string Dividend = "Dividend";

    /// <summary>
    /// Rent or a lease.
    /// </summary>
    public const string Rent = "Rent";

    /// <summary>
    /// A bill payment.
    /// </summary>
    public const string Bill = "Bill";

    /// <summary>
    /// An expense paid back.
    /// </summary>
    public const string Expense = "Expense";

    /// <summary>
    /// A payment to a supplier.
    /// </summary>
    public const string Supplier = "Supplier";
}
