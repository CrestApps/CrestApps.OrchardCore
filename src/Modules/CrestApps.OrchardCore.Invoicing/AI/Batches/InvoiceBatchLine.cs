namespace CrestApps.OrchardCore.Invoicing.AI.Batches;

/// <summary>
/// An invoice of a prepared list, as it was shown.
/// </summary>
/// <param name="InvoiceId">The id of the invoice.</param>
/// <param name="Number">The number of the invoice, or <see langword="null"/> for a draft.</param>
/// <param name="Customer">Who it is billed to.</param>
/// <param name="Recipients">The addresses it is e-mailed to, or <see langword="null"/> when nothing is e-mailed.</param>
/// <param name="Amount">What is still due, or what a draft totals.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Fingerprint">What the line was decided from: it changes when the invoice does.</param>
internal sealed record InvoiceBatchLine(
    string InvoiceId,
    string Number,
    string Customer,
    string Recipients,
    decimal Amount,
    string Currency,
    string Fingerprint);
