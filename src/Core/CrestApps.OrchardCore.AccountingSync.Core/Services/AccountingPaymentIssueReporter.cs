using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using YesSql;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Puts money of the accounting package that an invoice of the site doesn't show in the payment issues, where a person
/// finishes it: a payment that could not be recorded on its invoice, and one recorded here that the package voided. Each
/// is reported once per payment and invoice, however often the payment is checked; what was reported is kept on the sync
/// log entry of the invoice. The payment issues come with Checkout: without it, only the sync log tells.
/// </summary>
public sealed class AccountingPaymentIssueReporter
{
    private readonly IServiceScopeFactory _scopeFactory;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingPaymentIssueReporter"/> class.
    /// </summary>
    /// <param name="scopeFactory">The scope factory.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AccountingPaymentIssueReporter(IServiceScopeFactory scopeFactory, IStringLocalizer<AccountingPaymentIssueReporter> stringLocalizer)
    {
        _scopeFactory = scopeFactory;
        S = stringLocalizer;
    }

    /// <summary>
    /// Reports money of the package that pays nothing on the invoice it was applied to there. Call it under the
    /// payment's lock.
    /// </summary>
    /// <param name="provider">The accounting package.</param>
    /// <param name="invoiceEntry">The sync log entry of the invoice's export.</param>
    /// <param name="invoice">The invoice, or <see langword="null"/> when it is gone.</param>
    /// <param name="payment">The payment.</param>
    /// <param name="amount">The money that pays nothing.</param>
    /// <param name="reason">Why it was not recorded, or <see langword="null"/> when the invoice owed less.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public Task ReportNotAppliedAsync(
        IAccountingProvider provider,
        AccountingSyncEntry invoiceEntry,
        Invoice invoice,
        AccountingPayment payment,
        decimal amount,
        string reason,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(invoiceEntry);
        ArgumentNullException.ThrowIfNull(payment);

        return ReportAsync(invoiceEntry, new PaymentIssue
        {
            Kind = PaymentIssueKinds.PaymentNotApplied,
            Message = S["A payment recorded in {0} for invoice {1} is not on the invoice here, or not all of it. If the invoice shows the same money already, such as an online payment, resolve this. Otherwise refund it, or keep it as the customer's credit.", provider.DisplayName, NumberOf(invoiceEntry, invoice)].Value,
            Error = reason ?? S["The payment was more than the invoice still owed."].Value,
            ProviderKey = provider.Name,
            ProviderReference = payment.ExternalId,
            Amount = amount,
            Currency = string.IsNullOrEmpty(payment.Currency) ? invoice?.Currency ?? invoiceEntry.Currency : payment.Currency,
        }, invoice, cancellationToken);
    }

    /// <summary>
    /// Reports a payment that is recorded on an invoice and that the package voided or deleted since. Call it under the
    /// payment's lock.
    /// </summary>
    /// <param name="provider">The accounting package.</param>
    /// <param name="invoiceEntry">The sync log entry of the invoice's export.</param>
    /// <param name="invoice">The invoice.</param>
    /// <param name="paymentId">The payment's id at the package.</param>
    /// <param name="recorded">The payment as the ledger has it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public Task ReportRemovedAsync(
        IAccountingProvider provider,
        AccountingSyncEntry invoiceEntry,
        Invoice invoice,
        string paymentId,
        TransactionEvent recorded,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(invoiceEntry);
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(recorded);

        return ReportAsync(invoiceEntry, new PaymentIssue
        {
            Kind = PaymentIssueKinds.PaymentReturned,
            Message = S["A payment recorded on invoice {0} was voided in {1}, or taken off the invoice there. If the money was not kept, reverse the payment on the invoice, so it is owed again.", NumberOf(invoiceEntry, invoice), provider.DisplayName].Value,
            ProviderKey = provider.Name,
            ProviderReference = paymentId,
            Amount = recorded.Amount,
            Currency = invoice.Currency,
        }, invoice, cancellationToken);
    }

    private async Task ReportAsync(AccountingSyncEntry invoiceEntry, PaymentIssue issue, Invoice invoice, CancellationToken cancellationToken)
    {
        // A scope of its own, so the entry is read as it is now, and the issue is saved whatever else failed.
        await using var scope = _scopeFactory.CreateAsyncScope();

        var services = scope.ServiceProvider;

        if (services.GetService<IPaymentIssueRecorder>() is not { } recorder)
        {
            return;
        }

        var reported = $"{issue.Kind}:{issue.ProviderReference}";
        var current = await services.GetRequiredService<AccountingSyncEntryStore>().FindByIdAsync(invoiceEntry.ItemId, cancellationToken);

        if (current is null || current.ReportedPaymentIssues?.Contains(reported) == true)
        {
            return;
        }

        var hasLedger = !string.IsNullOrEmpty(invoice?.TransactionId);

        issue.ReferenceType = hasLedger ? TransactionsConstants.ReferenceTypes.Transaction : InvoicingConstants.InvoiceReferenceType;
        issue.ReferenceId = hasLedger ? invoice.TransactionId : invoiceEntry.LocalId;

        if (!await recorder.RecordAsync(issue, cancellationToken))
        {
            // Not kept, so the next check of the payment tries again.
            return;
        }

        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

        await services.GetRequiredService<ILeasedWorkQueue<AccountingSyncEntry>>().UpdateAsync(invoiceEntry.ItemId, entry =>
        {
            if (entry.ReportedPaymentIssues?.Contains(reported) == true)
            {
                return false;
            }

            entry.ReportedPaymentIssues = [.. entry.ReportedPaymentIssues ?? [], reported];

            return true;
        }, cancellationToken);
    }

    private static string NumberOf(AccountingSyncEntry invoiceEntry, Invoice invoice)
        => invoice?.Number ?? invoiceEntry.LocalNumber ?? invoiceEntry.LocalId;
}
