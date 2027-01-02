namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Why an invoice, in the right state for an action, still can't be acted on from a chat.
/// </summary>
internal enum InvoiceActionProblem
{
    /// <summary>
    /// Nothing is in the way.
    /// </summary>
    None,

    /// <summary>
    /// Issuing it charges the customer's saved payment method.
    /// </summary>
    ChargesWhenIssued,

    /// <summary>
    /// It revises another invoice, which issuing it voids.
    /// </summary>
    RevisesAnother,

    /// <summary>
    /// Something was paid on it.
    /// </summary>
    Paid,

    /// <summary>
    /// A credit note was issued for it.
    /// </summary>
    Credited,

    /// <summary>
    /// It is split into a payment schedule, and its parts hold the debt.
    /// </summary>
    HasSchedule,
}
