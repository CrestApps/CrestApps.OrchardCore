using System.Globalization;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Brings payments recorded at the accounting package to the site's invoices. Each payment is recorded on an invoice
/// once: under a lock named by the payment and the invoice, the invoice's ledger is read afresh and the payment is
/// skipped when a payment with its reference is there already, so a webhook delivered twice, two checks of the same
/// payment, or a check retried after a stop never record it twice. Only invoices the sync sent are touched.
/// </summary>
public sealed class AccountingPaymentImporter
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly AccountingSyncEntryStore _entries;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingPaymentImporter"/> class.
    /// </summary>
    public AccountingPaymentImporter(
        AccountingSyncEntryStore entries,
        IServiceScopeFactory scopeFactory,
        IDistributedLock distributedLock,
        IClock clock,
        ILogger<AccountingPaymentImporter> logger)
    {
        _entries = entries;
        _scopeFactory = scopeFactory;
        _distributedLock = distributedLock;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Reads the payments a change is about and records those applied to invoices the sync sent.
    /// </summary>
    /// <param name="provider">The accounting package.</param>
    /// <param name="entry">The payment check.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the try came to.</returns>
    public async Task<AccountingSyncStep> ImportAsync(IAccountingProvider provider, AccountingSyncEntry entry, CancellationToken cancellationToken)
    {
        var result = await provider.GetPaymentsAsync(new AccountingWebhookChange(entry.ExternalKind, entry.ExternalId, entry.ChangeId), cancellationToken);

        if (result is not { Succeeded: true })
        {
            return AccountingSyncStep.Fail(result?.Error ?? "The accounting package gave no answer.", result?.CanRetry ?? true);
        }

        var recorded = 0;
        var already = 0;
        var notOurs = 0;
        var refused = new List<string>();
        var total = 0m;

        foreach (var payment in result.Payments)
        {
            // A payment deleted or voided at the package is not reversed here: a person reverses it on the invoice.
            if (payment.Voided || string.IsNullOrEmpty(payment.ExternalId))
            {
                notOurs++;

                continue;
            }

            foreach (var application in payment.Applications.Where(application => application.Amount > 0m))
            {
                var invoiceEntry = await _entries.FindExportByExternalIdAsync(provider.Name, AccountingSyncConstants.EntryKinds.Invoice, application.InvoiceExternalId, cancellationToken);

                if (invoiceEntry is null)
                {
                    notOurs++;

                    continue;
                }

                var (outcome, error) = await RecordAsync(provider, entry, payment, application, invoiceEntry.LocalId, cancellationToken);

                switch (outcome)
                {
                    case PaymentOutcome.Recorded:
                        recorded++;
                        total += application.Amount;
                        break;

                    case PaymentOutcome.Already:
                        already++;
                        break;

                    default:
                        refused.Add(error);
                        break;
                }
            }
        }

        var message = string.Create(
            CultureInfo.InvariantCulture,
            $"{recorded} payment(s) recorded, {already} recorded before, {notOurs} not on an invoice the sync sent.");

        if (refused.Count > 0)
        {
            message += " Not recorded: " + string.Join(" ", refused);
        }

        return AccountingSyncStep.Done(message, amount: total);
    }

    private async Task<(PaymentOutcome Outcome, string Error)> RecordAsync(
        IAccountingProvider provider,
        AccountingSyncEntry entry,
        AccountingPayment payment,
        AccountingPaymentApplication application,
        string invoiceId,
        CancellationToken cancellationToken)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(AccountingSyncKeys.PaymentLock(provider.Name, payment.ExternalId, invoiceId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            throw new TimeoutException($"The payment '{payment.ExternalId}' is being recorded by another request.");
        }

        await using (locker)
        {
            // A scope of its own, so the ledger is read as it is now and not from what this scope read before.
            await using var scope = _scopeFactory.CreateAsyncScope();

            var services = scope.ServiceProvider;
            var invoice = await services.GetRequiredService<IInvoiceManager>().FindByIdAsync(invoiceId, cancellationToken);

            if (invoice is null || string.IsNullOrEmpty(invoice.TransactionId))
            {
                return (PaymentOutcome.Refused, $"The invoice of payment {payment.ExternalId} is gone.");
            }

            var reference = AccountingSyncKeys.PaymentReference(provider.Name, payment.ExternalId);
            var transaction = await services.GetRequiredService<ITransactionManager>().FindByIdAsync(invoice.TransactionId, cancellationToken);

            if (transaction is null)
            {
                return (PaymentOutcome.Refused, $"The ledger of invoice {invoice.Number} is gone.");
            }

            if (transaction.Events.Any(change => change.Type == TransactionEventType.PaymentRecorded && string.Equals(change.Reference, reference, StringComparison.Ordinal)))
            {
                return (PaymentOutcome.Already, null);
            }

            if (invoice.Status != InvoiceStatus.Open)
            {
                return (PaymentOutcome.Refused, $"Invoice {invoice.Number} is not open, so payment {payment.ExternalId} was not recorded on it.");
            }

            if (!string.IsNullOrEmpty(payment.Currency) && !string.Equals(payment.Currency, invoice.Currency, StringComparison.OrdinalIgnoreCase))
            {
                return (PaymentOutcome.Refused, $"Payment {payment.ExternalId} is in {payment.Currency}, invoice {invoice.Number} in {invoice.Currency}.");
            }

            var now = _clock.UtcNow;
            var received = payment.ReceivedDate is { } date ? date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc) : now;

            var recorded = await services.GetRequiredService<ITransactionCommandService>().RecordPaymentAsync(invoice.TransactionId, new TransactionPaymentRequest
            {
                Amount = application.Amount,
                PaymentMethod = string.IsNullOrWhiteSpace(payment.Method) ? provider.DisplayName : payment.Method,
                ReceivedUtc = received > now ? now : received,
                Reference = reference,
                Note = string.IsNullOrWhiteSpace(payment.Reference)
                    ? $"Recorded in {provider.DisplayName}."
                    : $"Recorded in {provider.DisplayName} as {payment.Reference}.",
            }, cancellationToken);

            if (!recorded.Succeeded)
            {
                return (PaymentOutcome.Refused, $"Payment {payment.ExternalId} on invoice {invoice.Number}: {string.Join(" ", recorded.Errors)}");
            }

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Recorded the payment {PaymentId} of {Provider} on the invoice {InvoiceId}.", payment.ExternalId.SanitizeLogValue(), provider.Name, invoiceId.SanitizeLogValue());
            }

            foreach (var observer in services.GetServices<IAccountingSyncObserver>())
            {
                try
                {
                    await observer.PaymentImportedAsync(entry, payment, invoiceId, application.Amount, cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogError(exception, "An accounting sync observer failed.");
                }
            }

            return (PaymentOutcome.Recorded, null);
        }
    }

    private enum PaymentOutcome
    {
        Recorded,
        Already,
        Refused,
    }
}
