using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Sends the invoice of an agreement that isn't charged because reminders are paused, and writes down that an automatic
/// charge was given up, because no payment method is left or it was declined for good. That tells it from one someone took
/// off: only the first is charged once there is a payment method again.
/// </summary>
internal sealed class AgreementChargesHandler : TransactionEventHandlerBase
{
    private readonly IServiceProvider _services;

    public AgreementChargesHandler(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public override async Task AutoChargeAbandonedAsync(Transaction transaction, string reason, CancellationToken cancellationToken = default)
    {
        if (await InvoiceTransactionLink.FindInvoiceAsync(_services.GetRequiredService<IInvoiceStore>(), transaction, cancellationToken) is not { } invoice)
        {
            return;
        }

        foreach (var agreementId in AgreementInvoicesObserver.AgreementsOf(invoice))
        {
            if (await _services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken) is not { } record
                || record.Invoices.Find(item => item.InvoiceId == invoice.ItemId) is not { ChargeState: not AgreementInvoiceChargeState.Left } entry)
            {
                continue;
            }

            entry.ChargeState = AgreementInvoiceChargeState.Awaiting;
            entry.RetriesCharge = false;

            // A part of a payment schedule is put back on its own, not the whole invoice.
            if (InvoiceTransactionLink.IsScheduledPayment(transaction) && !entry.StoppedTransactionIds.Contains(transaction.ItemId))
            {
                entry.StoppedTransactionIds.Add(transaction.ItemId);
            }

            await AgreementBillingWork.SaveAsync(_services, record, cancellationToken);
        }

        await AgreementInvoicesObserver.LookAgain(invoice);
    }

    /// <inheritdoc/>
    public override async Task AutoChargeHeldAsync(Transaction transaction, string reason, CancellationToken cancellationToken = default)
    {
        // The customer was to be charged and isn't, so the invoice itself is how they know of it; a reminder it is not. One
        // with days to credit asks for too much, and one that is no longer charged at all is sent by billing.
        if (await AgreementChargeHold.FindAsync(_services, transaction, cancellationToken) is (AgreementChargeHoldKind.Paused, { Status: InvoiceStatus.Open, AmountDue: > 0, SentUtc: null } invoice))
        {
            await AgreementBillingPayments.SendAsync(_services, invoice.ItemId, cancellationToken);
        }
    }
}
