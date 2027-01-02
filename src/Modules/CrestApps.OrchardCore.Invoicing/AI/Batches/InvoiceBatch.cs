namespace CrestApps.OrchardCore.Invoicing.AI.Batches;

/// <summary>
/// An exact list of invoices and what is done to each, kept with the token a person is asked about once.
/// </summary>
/// <param name="Action">What is done to each invoice.</param>
/// <param name="Lines">The invoices.</param>
internal sealed record InvoiceBatch(InvoiceBatchAction Action, IReadOnlyList<InvoiceBatchLine> Lines);
