using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Has billing look at the agreement of an invoice whose automatic charge waits, and writes down that such a charge was
/// given up, because no payment method is left or it was declined for good. That tells it from one someone took off: only the
/// first is charged once there is a payment method again. It also looks at the agreement when a payment is taken back.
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
    public override Task ReversedAsync(Transaction transaction, TransactionEvent reversal, TransactionEvent reversed, CancellationToken cancellationToken = default)
    {
        // A bank may return a payment weeks after it cleared: the invoice is owed again, so the agreement may be overdue. The
        // invoice isn't read here, as a command on it may be what takes the entry back, such as reinstating it.
        AgreementInvoicesObserver.LookAgain(services => InvoiceTransactionLink.FindInvoiceAsync(services.GetRequiredService<IInvoiceStore>(), transaction));

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task AutoChargeHeldAsync(Transaction transaction, string reason, CancellationToken cancellationToken = default)
    {
        // The customer was to be charged and isn't, so the invoice itself is how they know of it; a reminder it is not. Billing
        // sends it, or takes the charge off when the agreement no longer has it charged. The hourly run does when this is lost.
        if (await InvoiceTransactionLink.FindInvoiceAsync(_services.GetRequiredService<IInvoiceStore>(), transaction, cancellationToken) is { } invoice)
        {
            await AgreementInvoicesObserver.LookAgain(invoice);
        }
    }
}
