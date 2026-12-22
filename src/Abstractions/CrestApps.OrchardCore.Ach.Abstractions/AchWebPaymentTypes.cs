namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// The payment type codes a WEB entry carries in its discretionary data.
/// </summary>
public static class AchWebPaymentTypes
{
    /// <summary>
    /// A debit the consumer authorized to repeat, such as each invoice of an agreement.
    /// </summary>
    public const string Recurring = "R";

    /// <summary>
    /// A debit the consumer authorized once.
    /// </summary>
    public const string Single = "S";
}
