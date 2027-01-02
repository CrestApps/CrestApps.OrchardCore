using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Adds what was billed of an agreement from the billing review, such as the time and expenses its terms don't cover,
/// to its profitability: each billable item on an issued invoice, at its line's amount without tax, less what issued
/// credit notes gave back of it, on the day of the work or expense. A draft, an invoice that was voided or written off,
/// and an item taken off its invoice bring nothing in. The agreement's own charges (recurring lines, milestones,
/// overage) aren't billable items: <see cref="AgreementBillingProfitabilitySource"/> adds those.
/// </summary>
internal sealed class AgreementBillableItemsProfitabilitySource : IAgreementProfitabilitySource
{
    private const int PageSize = 200;

    private readonly ICreditNoteStore _creditNotes;
    private readonly IInvoiceManager _invoices;
    private readonly IBillingReviewService _review;

    public AgreementBillableItemsProfitabilitySource(ICreditNoteStore creditNotes, IInvoiceManager invoices, IBillingReviewService review = null)
    {
        _creditNotes = creditNotes;
        _invoices = invoices;
        _review = review;
    }

    /// <inheritdoc/>
    public async Task ContributeAsync(Agreement agreement, AgreementProfitabilityInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(input);

        // The billing review comes with Invoicing Billing, which Agreement Billing doesn't need.
        if (_review is null)
        {
            return;
        }

        var query = new BillingReviewQuery
        {
            AgreementId = agreement.ItemId,
            From = input.PeriodStart,
            Through = input.PeriodEnd,
            States = [BillableReviewState.Posted],
        };
        var billed = new Dictionary<string, (string Currency, IReadOnlyDictionary<string, decimal> Lines)>(StringComparer.Ordinal);
        var counted = new HashSet<string>(StringComparer.Ordinal);

        for (var page = 1; ; page++)
        {
            var result = await _review.PageAsync(query, page, PageSize, cancellationToken);

            foreach (var item in result.Items.Where(item => item.IsBilled && !string.IsNullOrEmpty(item.InvoiceLineId)))
            {
                if (!billed.TryGetValue(item.InvoiceId, out var invoice))
                {
                    billed[item.InvoiceId] = invoice = await ReadInvoiceAsync(item.InvoiceId, cancellationToken);
                }

                // A line counts once, however many items it was made from.
                if (!invoice.Lines.TryGetValue(item.InvoiceLineId, out var amount) || !counted.Add(item.InvoiceLineId))
                {
                    continue;
                }

                input.Currency ??= invoice.Currency;
                input.Revenue.Add(new ProfitabilityRevenue(item.Kind.ToString(), item.Date, amount, invoice.Currency, Billed: true));
            }

            if (result.Items.Count == 0 || page * PageSize >= result.Count)
            {
                return;
            }
        }
    }

    // What each line of an issued invoice brought in without tax, less what was credited of it; nothing for an invoice
    // that doesn't stand.
    private async Task<(string Currency, IReadOnlyDictionary<string, decimal> Lines)> ReadInvoiceAsync(string invoiceId, CancellationToken cancellationToken)
    {
        var lines = new Dictionary<string, decimal>(StringComparer.Ordinal);

        if (await AgreementBillingWork.StandingInvoiceAsync(_invoices, invoiceId, cancellationToken) is not { Status: InvoiceStatus.Open } invoice)
        {
            return (null, lines);
        }

        foreach (var line in invoice.Lines.Where(line => !string.IsNullOrEmpty(line.Id)))
        {
            lines[line.Id] = line.Net - line.DocumentDiscount;
        }

        foreach (var creditNote in await _creditNotes.ListByInvoiceAsync(invoice.ItemId, cancellationToken))
        {
            if (creditNote.Status != CreditNoteStatus.Issued)
            {
                continue;
            }

            foreach (var line in creditNote.Lines.Where(line => !string.IsNullOrEmpty(line.CreditedLineId) && lines.ContainsKey(line.CreditedLineId)))
            {
                lines[line.CreditedLineId] -= line.Net - line.DocumentDiscount;
            }
        }

        return (invoice.Currency, lines);
    }
}
