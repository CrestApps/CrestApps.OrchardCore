using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Adds what was billed of an agreement on issued invoices, less what was credited on issued credit notes, to its
/// profitability. A draft, or an invoice that was voided or written off, brings nothing in.
/// </summary>
internal sealed class AgreementBillingProfitabilitySource : IAgreementProfitabilitySource
{
    private readonly AgreementBillingStore _records;
    private readonly ICreditNoteStore _creditNotes;
    private readonly IServiceProvider _services;

    public AgreementBillingProfitabilitySource(AgreementBillingStore records, ICreditNoteStore creditNotes, IServiceProvider services)
    {
        _records = records;
        _creditNotes = creditNotes;
        _services = services;
    }

    /// <inheritdoc/>
    public async Task ContributeAsync(Agreement agreement, AgreementProfitabilityInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(input);

        if (await _records.FindByIdAsync(agreement.ItemId, cancellationToken) is not { } record)
        {
            return;
        }

        input.Currency ??= record.Currency;

        var counts = new Dictionary<string, bool>(StringComparer.Ordinal);

        foreach (var charge in record.Charges.Where(charge => charge.InvoiceId is not null))
        {
            var document = charge.CreditNoteId ?? charge.InvoiceId;

            if (!counts.TryGetValue(document, out var isIssued))
            {
                isIssued = await IsStandingAsync(charge.InvoiceId, cancellationToken)
                    && (charge.CreditNoteId is null || await _creditNotes.FindByIdAsync(charge.CreditNoteId, cancellationToken) is { Status: CreditNoteStatus.Issued });
                counts[document] = isIssued;
            }

            if (!isIssued)
            {
                continue;
            }

            input.Revenue.Add(new ProfitabilityRevenue(charge.Kind.ToString(), charge.ServiceStart ?? charge.DueDate, charge.Amount, record.Currency, Billed: true));
        }
    }

    private async Task<bool> IsStandingAsync(string invoiceId, CancellationToken cancellationToken)
        => await AgreementBillingWork.StandingInvoiceAsync(_services, invoiceId, cancellationToken) is { Status: InvoiceStatus.Open };
}
