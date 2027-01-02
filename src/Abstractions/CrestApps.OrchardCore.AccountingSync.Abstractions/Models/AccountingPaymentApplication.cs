namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// The share of a payment applied to one invoice.
/// </summary>
/// <param name="InvoiceExternalId">The invoice's id at the package.</param>
/// <param name="Amount">The amount applied.</param>
public sealed record AccountingPaymentApplication(string InvoiceExternalId, decimal Amount);
