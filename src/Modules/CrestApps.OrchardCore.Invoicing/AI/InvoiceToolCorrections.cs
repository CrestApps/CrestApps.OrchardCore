using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Says how an invoice that is no longer a draft is corrected, for the tools that only change drafts.
/// </summary>
internal static class InvoiceToolCorrections
{
    /// <summary>
    /// Says why an invoice can't be changed and what to do instead.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <returns>The sentence, in lower case to follow what was not done.</returns>
    public static string Describe(Invoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var name = string.IsNullOrEmpty(invoice.Number) ? "the invoice" : $"invoice {invoice.Number}";

        // What ReviseAsync refuses for good: an invoice that bills kept work or took over the debt of a purchase.
        var canRevise = invoice.AmountPaid == 0m &&
            invoice.AmountCredited == 0m &&
            invoice.Kind == InvoiceKind.Standard &&
            invoice.BilledItems.Count == 0 &&
            string.IsNullOrEmpty(invoice.ReplacedById) &&
            string.IsNullOrEmpty(invoice.InstallmentPlanId) &&
            invoice.SourceType is not (InvoicingConstants.OrderReferenceType or InvoicingConstants.RenewalReferenceType or InvoicingConstants.CheckoutDebtReferenceType);

        return invoice.Status switch
        {
            InvoiceStatus.PendingApproval => $"{name} is waiting for approval. Once it is rejected with decideInvoiceApproval it is a draft again.",
            InvoiceStatus.Open when canRevise => $"{name} was issued, and an issued invoice never changes. Replace it with reviseInvoice, or take an amount off with previewCreditNote and issueCreditNote.",
            InvoiceStatus.Open => $"{name} was issued, and an issued invoice never changes. Take an amount off with previewCreditNote and issueCreditNote, or bill more on a new invoice.",
            _ => $"{name} is closed, and a closed invoice never changes. Draft a new one with draftInvoice.",
        };
    }
}
