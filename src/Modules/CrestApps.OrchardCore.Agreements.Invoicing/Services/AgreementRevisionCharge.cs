using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// The automatic charge of a revision of an invoice of an agreement, which follows that of the invoice it revises.
/// </summary>
internal static class AgreementRevisionCharge
{
    /// <summary>
    /// Whether a revision never gets an automatic charge, because the invoice it revises lost its own: its payment was
    /// returned, it is collected again after it was written off, or someone took its charge off. It is told from the ledger
    /// as well, since billing may not have looked at that invoice since. Asked until billing has seen the revision issued,
    /// which is when its entry gets a number: from then on, what is written down about it counts.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="record">The billing of the agreement.</param>
    /// <param name="revision">The revision.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it doesn't.</returns>
    public static async Task<bool> IsLostAsync(IServiceProvider services, AgreementBillingRecord record, Invoice revision, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(revision.RevisionOfId) || await services.GetRequiredService<IInvoiceStore>().FindByIdAsync(revision.RevisionOfId, cancellationToken) is not { } invoice)
        {
            return false;
        }

        var entry = record.Invoices.Find(item => item.InvoiceId == invoice.ItemId);

        // It may be a revision itself, which billing hasn't seen issued yet.
        if (entry?.ChargeState == AgreementInvoiceChargeState.Left || !IsSeen(entry) && await IsLostAsync(services, record, invoice, cancellationToken))
        {
            return true;
        }

        if (entry is null
            || !entry.IsClosed && entry.ChargeState != AgreementInvoiceChargeState.Scheduled
            || invoice is not { Status: InvoiceStatus.Open, AmountDue: > 0m } && invoice.ReplacedById != revision.ItemId)
        {
            return false;
        }

        var owed = new List<Transaction>();

        foreach (var id in AgreementBillingPayments.TransactionsOf(invoice))
        {
            if (await services.GetRequiredService<ITransactionManager>().FindByIdAsync(id, cancellationToken) is { OutstandingAmount: > 0m } transaction)
            {
                owed.Add(transaction);
            }
        }

        // One that asked for nothing is closed as well, but lost nothing. Who cancels a charge clears how the debt
        // is collected as well; the charges of a day only drop the charge of a debt that was canceled, which is what becomes
        // of the debt once the revision is issued.
        return owed.Count > 0
            && (entry.IsClosed
                ? owed.Exists(IsOwedAgain)
                : owed.TrueForAll(transaction => transaction.AutoCharge is null && (transaction.AutoCollection is null || IsOwedAgain(transaction))));
    }

    /// <summary>
    /// Whether billing has seen an invoice issued, so that what it wrote down about it counts.
    /// </summary>
    /// <param name="entry">What it wrote down, if anything.</param>
    /// <returns>Whether it has.</returns>
    public static bool IsSeen(AgreementBillingInvoice entry)
        => !string.IsNullOrEmpty(entry?.Number);

    // A payment was taken back, or a write-off.
    private static bool IsOwedAgain(Transaction transaction)
        => transaction.Events.Any(reversal => !string.IsNullOrEmpty(reversal.ReversesEventId)
            && transaction.Events.Any(entry => entry.Id == reversal.ReversesEventId
                && (entry.Type == TransactionEventType.PaymentRecorded || entry.AdjustmentKind == TransactionAdjustmentKind.WriteOff)));
}
