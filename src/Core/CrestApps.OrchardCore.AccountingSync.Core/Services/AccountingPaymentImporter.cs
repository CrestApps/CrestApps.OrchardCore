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
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Brings payments recorded at the accounting package to the site's invoices. Each payment is recorded on an invoice
/// once: under a lock named by the payment and the invoice, the invoice's ledger is read afresh and the payment is
/// skipped when a payment with its reference is there already, so a webhook delivered twice, two checks of the same
/// payment, or a check retried after a stop never record it twice. Only invoices the sync sent are touched. A payment
/// that can't be recorded on its invoice, or that the package voided after it was recorded here, becomes a payment issue
/// once: the ledger is corrected by a person.
/// </summary>
public sealed class AccountingPaymentImporter
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly AccountingSyncEntryStore _entries;
    private readonly AccountingPaymentIssueReporter _issues;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingPaymentImporter"/> class.
    /// </summary>
    public AccountingPaymentImporter(
        AccountingSyncEntryStore entries,
        AccountingPaymentIssueReporter issues,
        IServiceScopeFactory scopeFactory,
        IDistributedLock distributedLock,
        IClock clock,
        ILogger<AccountingPaymentImporter> logger)
    {
        _entries = entries;
        _issues = issues;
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
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(entry);

        var changedInvoice = string.Equals(entry.ExternalKind, AccountingSyncConstants.ChangeKinds.Invoice, StringComparison.Ordinal)
            ? await _entries.FindExportByExternalIdAsync(provider.Name, AccountingSyncConstants.EntryKinds.Invoice, entry.ExternalId, cancellationToken)
            : null;

        // Read before the package is asked, so a payment another check records meanwhile is not taken for one that is gone.
        var recordedBefore = changedInvoice is null ? [] : await ListRecordedPaymentsAsync(provider, changedInvoice.LocalId, cancellationToken);

        var result = await provider.GetPaymentsAsync(new AccountingWebhookChange(entry.ExternalKind, entry.ExternalId, entry.ChangeId), cancellationToken);

        if (result is not { Succeeded: true })
        {
            return AccountingSyncStep.Fail(result?.Error ?? "The accounting package gave no answer.", result?.CanRetry ?? true);
        }

        var recorded = 0;
        var already = 0;
        var notOurs = 0;
        var refused = new List<string>();
        var removed = new HashSet<(string PaymentId, string InvoiceId)>();
        var invoiceIds = new HashSet<string>(StringComparer.Ordinal);
        var total = 0m;

        foreach (var payment in result.Payments)
        {
            if (payment.Voided || string.IsNullOrEmpty(payment.ExternalId))
            {
                if (!await ReportRemovedEverywhereAsync(provider, payment.ExternalId, payment.Applications, removed, cancellationToken))
                {
                    notOurs++;
                }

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

                var (outcome, error, applied) = await RecordAsync(provider, entry, payment, application, invoiceEntry, cancellationToken);

                switch (outcome)
                {
                    case PaymentOutcome.Recorded:
                        recorded++;
                        total += applied;
                        invoiceIds.Add(invoiceEntry.LocalId);
                        break;

                    case PaymentOutcome.Already:
                        already++;
                        invoiceIds.Add(invoiceEntry.LocalId);
                        break;

                    default:
                        refused.Add(error);
                        break;
                }
            }
        }

        if (result.Payments.Count == 0 && string.Equals(entry.ExternalKind, AccountingSyncConstants.ChangeKinds.Payment, StringComparison.Ordinal))
        {
            // The package no longer has the payment.
            await ReportRemovedEverywhereAsync(provider, entry.ExternalId, [], removed, cancellationToken);
        }

        if (changedInvoice is not null)
        {
            var present = result.Payments.Where(payment => !payment.Voided).Select(payment => payment.ExternalId).ToHashSet(StringComparer.Ordinal);

            foreach (var paymentId in recordedBefore.Where(paymentId => !present.Contains(paymentId)))
            {
                await ReportRemovedAsync(provider, paymentId, changedInvoice, removed, cancellationToken);
            }
        }

        var message = string.Create(
            CultureInfo.InvariantCulture,
            $"{recorded} payment(s) recorded, {already} recorded before, {notOurs} not on an invoice the sync sent.");

        if (removed.Count > 0)
        {
            message += string.Create(CultureInfo.InvariantCulture, $" {removed.Count} recorded before and voided or removed in {provider.DisplayName} since: reverse what was not kept on the invoice.");
        }

        if (refused.Count > 0)
        {
            message += " Not recorded: " + string.Join(" ", refused);
        }

        return AccountingSyncStep.Done(message, amount: total, invoiceIds: invoiceIds.Count == 0 ? null : [.. invoiceIds]);
    }

    private async Task<(PaymentOutcome Outcome, string Error, decimal Applied)> RecordAsync(
        IAccountingProvider provider,
        AccountingSyncEntry entry,
        AccountingPayment payment,
        AccountingPaymentApplication application,
        AccountingSyncEntry invoiceEntry,
        CancellationToken cancellationToken)
    {
        await using var locker = await LockPaymentAsync(provider, payment.ExternalId, invoiceEntry.LocalId);

        var (outcome, error, invoice, unapplied) = await RecordLockedAsync(provider, entry, payment, application, invoiceEntry.LocalId, cancellationToken);

        if (outcome == PaymentOutcome.Refused)
        {
            await _issues.ReportNotAppliedAsync(provider, invoiceEntry, invoice, payment, application.Amount, error, cancellationToken);
        }
        else if (unapplied > 0m)
        {
            await _issues.ReportNotAppliedAsync(provider, invoiceEntry, invoice, payment, unapplied, reason: null, cancellationToken);
        }

        return (outcome, error, application.Amount - unapplied);
    }

    private async Task<(PaymentOutcome Outcome, string Error, Invoice Invoice, decimal Unapplied)> RecordLockedAsync(
        IAccountingProvider provider,
        AccountingSyncEntry entry,
        AccountingPayment payment,
        AccountingPaymentApplication application,
        string invoiceId,
        CancellationToken cancellationToken)
    {
        // A scope of its own, so the ledger is read as it is now and not from what this scope read before.
        await using var scope = _scopeFactory.CreateAsyncScope();

        var services = scope.ServiceProvider;
        var (invoice, transaction) = await LoadLedgerAsync(services, invoiceId, cancellationToken);

        if (string.IsNullOrEmpty(invoice?.TransactionId))
        {
            return Refuse($"The invoice of payment {payment.ExternalId} is gone.");
        }

        if (transaction is null)
        {
            return Refuse($"The ledger of invoice {invoice.Number} is gone.");
        }

        var reference = AccountingSyncKeys.PaymentReference(provider.Name, payment.ExternalId);

        if (transaction.Events.Any(change => change.Type == TransactionEventType.PaymentRecorded && string.Equals(change.Reference, reference, StringComparison.Ordinal)))
        {
            return (PaymentOutcome.Already, null, invoice, 0m);
        }

        if (invoice.Status != InvoiceStatus.Open)
        {
            return Refuse($"Invoice {invoice.Number} is not open, so payment {payment.ExternalId} was not recorded on it.");
        }

        if (!string.IsNullOrEmpty(payment.Currency) && !string.Equals(payment.Currency, invoice.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return Refuse($"Payment {payment.ExternalId} is in {payment.Currency}, invoice {invoice.Number} in {invoice.Currency}.");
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
            return Refuse($"Payment {payment.ExternalId} on invoice {invoice.Number}: {string.Join(" ", recorded.Errors)}");
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Recorded the payment {PaymentId} of {Provider} on the invoice {InvoiceId}.", payment.ExternalId.SanitizeLogValue(), provider.Name, invoiceId.SanitizeLogValue());
        }

        foreach (var observer in services.GetServices<IAccountingSyncObserver>())
        {
            try
            {
                await observer.PaymentImportedAsync(entry, payment, invoiceId, application.Amount - recorded.UnappliedAmount, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "An accounting sync observer failed.");
            }
        }

        return (PaymentOutcome.Recorded, null, invoice, recorded.UnappliedAmount);

        (PaymentOutcome Outcome, string Error, Invoice Invoice, decimal Unapplied) Refuse(string reason)
            => (PaymentOutcome.Refused, reason, invoice, 0m);
    }

    private async Task<bool> ReportRemovedEverywhereAsync(
        IAccountingProvider provider,
        string paymentId,
        IEnumerable<AccountingPaymentApplication> applications,
        HashSet<(string PaymentId, string InvoiceId)> removed,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(paymentId))
        {
            return false;
        }

        var invoiceEntries = new Dictionary<string, AccountingSyncEntry>(StringComparer.Ordinal);

        foreach (var application in applications)
        {
            if (await _entries.FindExportByExternalIdAsync(provider.Name, AccountingSyncConstants.EntryKinds.Invoice, application.InvoiceExternalId, cancellationToken) is { } invoiceEntry)
            {
                invoiceEntries[invoiceEntry.ItemId] = invoiceEntry;
            }
        }

        foreach (var invoiceId in await _entries.ListInvoiceIdsOfPaymentAsync(provider.Name, paymentId, cancellationToken))
        {
            if (await _entries.FindByKeyAsync(AccountingSyncKeys.Export(provider.Name, AccountingSyncConstants.EntryKinds.Invoice, invoiceId), cancellationToken) is { } invoiceEntry)
            {
                invoiceEntries[invoiceEntry.ItemId] = invoiceEntry;
            }
        }

        var found = false;

        foreach (var invoiceEntry in invoiceEntries.Values)
        {
            found |= await ReportRemovedAsync(provider, paymentId, invoiceEntry, removed, cancellationToken);
        }

        return found;
    }

    private async Task<bool> ReportRemovedAsync(
        IAccountingProvider provider,
        string paymentId,
        AccountingSyncEntry invoiceEntry,
        HashSet<(string PaymentId, string InvoiceId)> removed,
        CancellationToken cancellationToken)
    {
        await using var locker = await LockPaymentAsync(provider, paymentId, invoiceEntry.LocalId);
        await using var scope = _scopeFactory.CreateAsyncScope();

        var (invoice, transaction) = await LoadLedgerAsync(scope.ServiceProvider, invoiceEntry.LocalId, cancellationToken);
        var reference = AccountingSyncKeys.PaymentReference(provider.Name, paymentId);

        if (transaction is null || ListStandingPayments(transaction).FirstOrDefault(payment => string.Equals(payment.Reference, reference, StringComparison.Ordinal)) is not { } recorded)
        {
            // Never recorded here, or a person reversed it already.
            return false;
        }

        await _issues.ReportRemovedAsync(provider, invoiceEntry, invoice, paymentId, recorded, cancellationToken);

        removed.Add((paymentId, invoiceEntry.LocalId));

        return true;
    }

    private async Task<IReadOnlyList<string>> ListRecordedPaymentsAsync(IAccountingProvider provider, string invoiceId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var (_, transaction) = await LoadLedgerAsync(scope.ServiceProvider, invoiceId, cancellationToken);

        return transaction is null
            ? []
            : ListStandingPayments(transaction)
                .Select(payment => AccountingSyncKeys.PaymentIdOf(provider.Name, payment.Reference))
                .Where(paymentId => paymentId is not null)
                .Distinct(StringComparer.Ordinal)
                .ToList();
    }

    private async Task<ILocker> LockPaymentAsync(IAccountingProvider provider, string paymentId, string invoiceId)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(AccountingSyncKeys.PaymentLock(provider.Name, paymentId, invoiceId), _lockTimeout, _lockExpiration);

        return locked ? locker : throw new TimeoutException($"The payment '{paymentId}' is being recorded by another request.");
    }

    private static async Task<(Invoice Invoice, Transaction Transaction)> LoadLedgerAsync(IServiceProvider services, string invoiceId, CancellationToken cancellationToken)
    {
        var invoice = await services.GetRequiredService<IInvoiceManager>().FindByIdAsync(invoiceId, cancellationToken);

        return string.IsNullOrEmpty(invoice?.TransactionId)
            ? (invoice, null)
            : (invoice, await services.GetRequiredService<ITransactionManager>().FindByIdAsync(invoice.TransactionId, cancellationToken));
    }

    // The recorded payments nobody took back.
    private static IEnumerable<TransactionEvent> ListStandingPayments(Transaction transaction)
    {
        var reversed = transaction.Events
            .Where(change => !string.IsNullOrEmpty(change.ReversesEventId))
            .Select(change => change.ReversesEventId)
            .ToHashSet(StringComparer.Ordinal);

        return transaction.Events.Where(change => change.Type == TransactionEventType.PaymentRecorded && (change.Id is null || !reversed.Contains(change.Id)));
    }

    private enum PaymentOutcome
    {
        Recorded,
        Already,
        Refused,
    }
}
