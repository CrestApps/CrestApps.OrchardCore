using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Deposits invoiced before the work: a prepayment invoice (<see cref="InvoiceKind.Prepayment"/>) asks for part of a
/// draft invoice's total first, and the final invoice deducts what was paid on it as a <see cref="DocumentLineKind.Deposit"/>
/// line, once.
/// </summary>
public interface IInvoicePrepaymentService
{
    /// <summary>
    /// Makes a draft prepayment invoice for a percent or an amount of a draft invoice's total, linked to it
    /// (<see cref="Invoice.RelatedInvoiceId"/>), billed to the same customer.
    /// </summary>
    /// <param name="invoiceId">The draft invoice the deposit is for.</param>
    /// <param name="percent">The percent of its total asked first, or <see langword="null"/>.</param>
    /// <param name="amount">The amount asked first, used when no percent is given.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<InvoiceCommandResult> RequestDepositAsync(string invoiceId, decimal? percent, decimal? amount, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the prepayment invoices a draft invoice can deduct: issued, paid at least in part, billed to the same
    /// customer (or asked from this invoice), and not deducted by any invoice that is not void.
    /// </summary>
    /// <param name="invoiceId">The draft invoice.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<Invoice>> ListDeductibleAsync(string invoiceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the prepayment invoices a new invoice of a customer could deduct: issued, paid at least in part, in the
    /// currency, and not deducted by any invoice that is not void. One paid for work that is still to be invoiced, on an
    /// estimate or a draft invoice, is left out: it comes off the invoice of that work. For an offer that promises the
    /// deduction before there is an invoice.
    /// </summary>
    /// <param name="billTo">The customer.</param>
    /// <param name="currency">The currency.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<Invoice>> ListAvailableAsync(PartyRef billTo, string currency, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells whether an invoice that is not void deducts a prepayment invoice.
    /// </summary>
    /// <param name="prepayment">The prepayment invoice.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> IsDeductedAsync(Invoice prepayment, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deducts what was paid on a prepayment invoice from a draft invoice, as a <see cref="DocumentLineKind.Deposit"/>
    /// line of a negative price, at most the draft's total. Refused when it was deducted already.
    /// </summary>
    /// <param name="invoiceId">The draft invoice.</param>
    /// <param name="prepaymentInvoiceId">The prepayment invoice.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<InvoiceCommandResult> DeductAsync(string invoiceId, string prepaymentInvoiceId, CancellationToken cancellationToken = default);
}
