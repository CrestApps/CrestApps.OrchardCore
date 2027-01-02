namespace CrestApps.OrchardCore.Invoicing.AI.Batches;

/// <summary>
/// What is done to every invoice of a prepared list.
/// </summary>
internal enum InvoiceBatchAction
{
    /// <summary>
    /// The customer is e-mailed a reminder of what is still due.
    /// </summary>
    Remind,

    /// <summary>
    /// The draft is issued.
    /// </summary>
    Issue,

    /// <summary>
    /// The draft is issued and e-mailed to the customer.
    /// </summary>
    IssueAndSend,
}
