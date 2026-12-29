using System.Globalization;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Queues records for the accounting package. Each entry is created under a lock named by its key and committed in a
/// session of its own before the lock is let go, after checking no entry has the key: two requests that ask for the same
/// document at once queue it once. The entry is sent right after the request; the sync's background task sends whatever
/// is still due.
/// </summary>
public sealed class DefaultAccountingSyncService : IAccountingSyncService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    // Documents issued this recently are looked at on every run, for one whose request stopped before it queued it.
    private static readonly TimeSpan _recentlyIssued = TimeSpan.FromDays(7);

    // How many issued documents are checked at once.
    private const int MissedBatchSize = 200;

    private readonly ILeasedWorkQueue<AccountingSyncEntry> _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDistributedLock _distributedLock;
    private readonly ISiteService _siteService;
    private readonly IInvoiceManager _invoices;
    private readonly IInvoiceStore _issuedInvoices;
    private readonly ICreditNoteStore _creditNotes;
    private readonly AccountingBackfillState _backfill;
    private readonly IEnumerable<IPrepaidRevenueSource> _prepaidSources;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultAccountingSyncService"/> class.
    /// </summary>
    public DefaultAccountingSyncService(
        ILeasedWorkQueue<AccountingSyncEntry> queue,
        IServiceScopeFactory scopeFactory,
        IDistributedLock distributedLock,
        ISiteService siteService,
        IInvoiceManager invoices,
        IInvoiceStore issuedInvoices,
        ICreditNoteStore creditNotes,
        AccountingBackfillState backfill,
        IEnumerable<IPrepaidRevenueSource> prepaidSources,
        ILocalClock localClock,
        IClock clock,
        ILogger<DefaultAccountingSyncService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _distributedLock = distributedLock;
        _siteService = siteService;
        _invoices = invoices;
        _issuedInvoices = issuedInvoices;
        _creditNotes = creditNotes;
        _backfill = backfill;
        _prepaidSources = prepaidSources;
        _localClock = localClock;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<AccountingSyncEntry> ExportInvoiceAsync(string invoiceId, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();

        if (!settings.HasProvider() || !settings.ExportInvoices || string.IsNullOrEmpty(invoiceId))
        {
            return null;
        }

        var invoice = await _invoices.FindByIdAsync(invoiceId, cancellationToken);

        if (invoice is null || invoice.Status is InvoiceStatus.Draft or InvoiceStatus.PendingApproval || !IsInRange(settings, invoice.IssueDate))
        {
            return null;
        }

        return await QueueAsync(new AccountingSyncEntry
        {
            Key = AccountingSyncKeys.Export(settings.ProviderName, AccountingSyncConstants.EntryKinds.Invoice, invoice.ItemId),
            ProviderName = settings.ProviderName,
            Direction = AccountingSyncDirection.Export,
            Kind = AccountingSyncConstants.EntryKinds.Invoice,
            LocalId = invoice.ItemId,
            LocalNumber = invoice.Number,
            Amount = invoice.Totals?.Total,
            Currency = invoice.Currency,
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<AccountingSyncEntry> ExportCreditNoteAsync(string creditNoteId, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();

        if (!settings.HasProvider() || !settings.ExportCreditNotes || string.IsNullOrEmpty(creditNoteId))
        {
            return null;
        }

        var creditNote = await _creditNotes.FindByIdAsync(creditNoteId, cancellationToken);

        if (creditNote is null || creditNote.Status == CreditNoteStatus.Draft || !IsInRange(settings, creditNote.IssueDate))
        {
            return null;
        }

        return await QueueAsync(new AccountingSyncEntry
        {
            Key = AccountingSyncKeys.Export(settings.ProviderName, AccountingSyncConstants.EntryKinds.CreditNote, creditNote.ItemId),
            ProviderName = settings.ProviderName,
            Direction = AccountingSyncDirection.Export,
            Kind = AccountingSyncConstants.EntryKinds.CreditNote,
            LocalId = creditNote.ItemId,
            LocalNumber = creditNote.Number,
            Amount = creditNote.Totals?.Total,
            Currency = creditNote.Currency,
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<AccountingSyncEntry> ExportInvoiceVoidAsync(string invoiceId, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();

        if (!settings.HasProvider() || !settings.ExportInvoices || string.IsNullOrEmpty(invoiceId))
        {
            return null;
        }

        var invoice = await _invoices.FindByIdAsync(invoiceId, cancellationToken);

        if (invoice is null || invoice.Status != InvoiceStatus.Void)
        {
            return null;
        }

        return await QueueAsync(new AccountingSyncEntry
        {
            Key = AccountingSyncKeys.Export(settings.ProviderName, AccountingSyncConstants.EntryKinds.InvoiceVoid, invoice.ItemId),
            ProviderName = settings.ProviderName,
            Direction = AccountingSyncDirection.Export,
            Kind = AccountingSyncConstants.EntryKinds.InvoiceVoid,
            LocalId = invoice.ItemId,
            LocalNumber = invoice.Number,
            Amount = invoice.Totals?.Total,
            Currency = invoice.Currency,
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<AccountingSyncEntry> ImportPaymentsAsync(string providerName, AccountingWebhookChange change, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(providerName);
        ArgumentNullException.ThrowIfNull(change);

        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();

        if (!settings.ImportPayments || string.IsNullOrEmpty(change.ExternalId))
        {
            return null;
        }

        return await QueueAsync(new AccountingSyncEntry
        {
            Key = AccountingSyncKeys.PaymentCheck(providerName, change),
            ProviderName = providerName,
            Direction = AccountingSyncDirection.Import,
            Kind = AccountingSyncConstants.EntryKinds.Payment,
            ExternalId = change.ExternalId,
            ExternalKind = change.Kind,
            ChangeId = change.ChangeId,
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<int> ExportPrepaidUsageAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();

        if (!settings.HasProvider() || !settings.ExportPrepaidUsage)
        {
            return 0;
        }

        // The usage of every period that ended in the last three months: a period already exported has its entry, so it is
        // left as it is, and a day the task didn't run is caught up.
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var queued = 0;

        foreach (var source in _prepaidSources)
        {
            foreach (var usage in await source.ListUsageAsync(today.AddDays(-92), today.AddDays(-1), cancellationToken))
            {
                if (usage.Amount <= 0m || string.IsNullOrEmpty(usage.Key))
                {
                    continue;
                }

                var key = AccountingSyncKeys.Release(settings.ProviderName, usage.Key);

                if (!IsInRange(settings, usage.PeriodEnd) || await ExistsAsync(key, cancellationToken))
                {
                    continue;
                }

                var entry = await QueueAsync(new AccountingSyncEntry
                {
                    Key = key,
                    ProviderName = settings.ProviderName,
                    Direction = AccountingSyncDirection.Export,
                    Kind = AccountingSyncConstants.EntryKinds.DeferredRevenueRelease,
                    LocalId = usage.AgreementId,
                    LocalNumber = string.IsNullOrEmpty(usage.EntitlementName) ? usage.AgreementNumber : $"{usage.AgreementNumber} {usage.EntitlementName}",
                    PartyId = usage.PartyId,
                    Amount = usage.Amount,
                    Currency = usage.Currency,
                    PeriodStart = usage.PeriodStart,
                    PeriodEnd = usage.PeriodEnd,
                    Message = string.Create(CultureInfo.InvariantCulture, $"Prepaid usage of {usage.AgreementNumber} {usage.EntitlementName}: {usage.Used:0.##} {usage.Unit} used and {usage.Expired:0.##} expired, {usage.PeriodStart:yyyy-MM-dd} to {usage.PeriodEnd:yyyy-MM-dd}."),
                }, cancellationToken);

                if (entry is not null)
                {
                    queued++;
                }
            }
        }

        return queued;
    }

    /// <inheritdoc/>
    public async Task<int> QueueMissedDocumentsAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();

        if (!settings.HasProvider() || !(settings.ExportInvoices || settings.ExportCreditNotes))
        {
            return 0;
        }

        var now = _clock.UtcNow;
        var checksAll = _backfill.NeedsFullCheck(settings, now);
        var fromUtc = checksAll ? IssuedFromUtc(settings) : now - _recentlyIssued;
        var queued = 0;

        if (settings.ExportInvoices)
        {
            queued += await QueueMissedAsync(
                (skip, take) => _issuedInvoices.ListIssuedAsync(fromUtc, skip, take, cancellationToken),
                invoice => invoice.IsVoid
                    ? [(AccountingSyncConstants.EntryKinds.Invoice, ExportInvoiceAsync), (AccountingSyncConstants.EntryKinds.InvoiceVoid, ExportInvoiceVoidAsync)]
                    : [(AccountingSyncConstants.EntryKinds.Invoice, ExportInvoiceAsync)],
                settings,
                AccountingSyncConstants.MaxMissedDocumentsPerRun,
                cancellationToken);
        }

        if (settings.ExportCreditNotes)
        {
            queued += await QueueMissedAsync(
                (skip, take) => _creditNotes.ListIssuedAsync(fromUtc, skip, take, cancellationToken),
                _ => [(AccountingSyncConstants.EntryKinds.CreditNote, ExportCreditNoteAsync)],
                settings,
                AccountingSyncConstants.MaxMissedDocumentsPerRun - queued,
                cancellationToken);
        }

        if (checksAll && queued < AccountingSyncConstants.MaxMissedDocumentsPerRun)
        {
            _backfill.Checked(settings, now);
        }

        return queued;
    }

    // Goes through every issued document from the first, batch by batch, and queues the exports the log has no entry of.
    private async Task<int> QueueMissedAsync(
        Func<int, int, Task<IReadOnlyList<IssuedDocument>>> listAsync,
        Func<IssuedDocument, IReadOnlyList<(string Kind, Func<string, CancellationToken, Task<AccountingSyncEntry>> ExportAsync)>> exportsOf,
        AccountingSyncSettings settings,
        int max,
        CancellationToken cancellationToken)
    {
        var queued = 0;

        for (var skip = 0; queued < max; skip += MissedBatchSize)
        {
            var documents = await listAsync(skip, MissedBatchSize);
            var exports = documents
                .SelectMany(document => exportsOf(document).Select(export => (document.ItemId, export.ExportAsync, Key: AccountingSyncKeys.Export(settings.ProviderName, export.Kind, document.ItemId))))
                .ToList();
            var existing = await ExistingKeysAsync([.. exports.Select(export => export.Key)], cancellationToken);

            foreach (var export in exports.Where(export => !existing.Contains(export.Key)))
            {
                // Null for a document out of range, by the day on it.
                if (await export.ExportAsync(export.ItemId, cancellationToken) is not null && ++queued >= max)
                {
                    break;
                }
            }

            if (documents.Count < MissedBatchSize)
            {
                break;
            }
        }

        return queued;
    }

    // The day on a document can be after the day it was issued, but not by more than a year; the export checks it exactly.
    private static DateTime? IssuedFromUtc(AccountingSyncSettings settings)
        => settings.ExportFrom is { } from && from > DateOnly.MinValue.AddYears(1) ? from.AddYears(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) : null;

    private async Task<IReadOnlySet<string>> ExistingKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AccountingSyncEntryStore>().ListExistingKeysAsync(keys, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> RetryAsync(string entryId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(entryId))
        {
            return false;
        }

        var retried = await _queue.UpdateAsync(entryId, entry =>
        {
            // A claimed entry is being sent; a completed one is done. Only one that waits or was given up goes back.
            if (entry.Status is LeasedWorkItemStatus.Completed or LeasedWorkItemStatus.Claimed)
            {
                return false;
            }

            entry.Status = LeasedWorkItemStatus.Pending;
            entry.AttemptCount = 0;
            entry.NextAttemptUtc = _clock.UtcNow;

            return true;
        }, cancellationToken);

        if (retried is null)
        {
            return false;
        }

        ScheduleRun(entryId);

        return true;
    }

    /// <summary>
    /// Creates an entry unless one has its key, under the key's lock and in a session of its own, then asks for it to be
    /// sent after the request.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The new entry, or the one that had the key.</returns>
    internal async Task<AccountingSyncEntry> QueueAsync(AccountingSyncEntry entry, CancellationToken cancellationToken)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(AccountingSyncKeys.QueueLock(entry.Key), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            throw new TimeoutException($"The accounting sync entry '{entry.Key}' could not be queued: another request is queuing it.");
        }

        await using (locker)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            var services = scope.ServiceProvider;

            if (await services.GetRequiredService<AccountingSyncEntryStore>().FindByKeyAsync(entry.Key, cancellationToken) is { } existing)
            {
                return existing;
            }

            entry.CreatedUtc = _clock.UtcNow;

            await services.GetRequiredService<ILeasedWorkQueue<AccountingSyncEntry>>().EnqueueAsync(entry, cancellationToken);
            await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("Queued the accounting sync entry {EntryKey}.", entry.Key.SanitizeLogValue());
        }

        ScheduleRun(entry.ItemId);

        return entry;
    }

    private async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AccountingSyncEntryStore>().FindByKeyAsync(key, cancellationToken) is not null;
    }

    private static bool IsInRange(AccountingSyncSettings settings, DateOnly? issueDate)
        => settings.ExportFrom is not { } from || issueDate is not { } date || date >= from;

    private static void ScheduleRun(string entryId)
    {
        // Sent once the request is over, so a slow accounting package never holds it up.
        if (ShellScope.Current is not null)
        {
            ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<LeasedWorkRunner<AccountingSyncEntry>>().RunAsync([entryId]));
        }
    }
}
