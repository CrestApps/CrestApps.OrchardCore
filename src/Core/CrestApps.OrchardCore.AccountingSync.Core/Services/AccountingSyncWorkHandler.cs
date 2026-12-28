using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Does what one entry of the sync log asks: sends the document to the accounting package, or brings its payments back. A
/// try that fails for a reason that may pass is tried again with a growing delay, and given up after the queue's attempts;
/// a try that can't start, such as for a mapping not made yet, waits without using up an attempt.
/// </summary>
public sealed class AccountingSyncWorkHandler : ILeasedWorkSettledHandler<AccountingSyncEntry>
{
    /// <summary>
    /// The most entries one run of the queue sends, so <b>Sync Now</b> doesn't hold a request for a long backlog. The
    /// background task runs several times.
    /// </summary>
    public const int MaxPerRun = 20;

    private readonly ILeasedWorkQueue<AccountingSyncEntry> _queue;
    private readonly ISession _session;
    private readonly ISiteService _siteService;
    private readonly IEnumerable<IAccountingProvider> _providers;
    private readonly AccountingDocumentExporter _exporter;
    private readonly AccountingPaymentImporter _importer;
    private readonly IEnumerable<IAccountingSyncObserver> _observers;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingSyncWorkHandler"/> class.
    /// </summary>
    /// <param name="queue">The queue, which is the sync log.</param>
    /// <param name="session">The session of the entry's scope.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="providers">The accounting packages whose features are on.</param>
    /// <param name="exporter">Sends documents.</param>
    /// <param name="importer">Brings payments back.</param>
    /// <param name="observers">Who is told of each entry that completes or fails.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public AccountingSyncWorkHandler(
        ILeasedWorkQueue<AccountingSyncEntry> queue,
        ISession session,
        ISiteService siteService,
        IEnumerable<IAccountingProvider> providers,
        AccountingDocumentExporter exporter,
        AccountingPaymentImporter importer,
        IEnumerable<IAccountingSyncObserver> observers,
        IClock clock,
        ILogger<AccountingSyncWorkHandler> logger)
    {
        _queue = queue;
        _session = session;
        _siteService = siteService;
        _providers = providers;
        _exporter = exporter;
        _importer = importer;
        _observers = observers;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<LeasedWorkOutcome> HandleAsync(AccountingSyncEntry work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        var step = await RunStepAsync(work, cancellationToken);

        // The mappings made for customers and items created at the package are kept whatever comes after, so a failed try
        // never creates them again.
        await _session.SaveChangesAsync(cancellationToken);

        switch (step.Outcome)
        {
            case AccountingSyncStepOutcome.Done:
                await SaveResultAsync(work, step, cancellationToken);

                return LeasedWorkOutcome.Done;

            case AccountingSyncStepOutcome.Wait:
                return LeasedWorkOutcome.Wait(step.Error);

            default:
                return step.CanRetry
                    ? throw new InvalidOperationException(step.Error)
                    : LeasedWorkOutcome.GiveUp(step.Error);
        }
    }

    /// <inheritdoc/>
    public async Task SettledAsync(AccountingSyncEntry work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        foreach (var observer in _observers)
        {
            try
            {
                await (work.Status == LeasedWorkItemStatus.Completed
                    ? observer.CompletedAsync(work, cancellationToken)
                    : observer.FailedAsync(work, cancellationToken));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "An accounting sync observer failed.");
            }
        }
    }

    private async Task<AccountingSyncStep> RunStepAsync(AccountingSyncEntry entry, CancellationToken cancellationToken)
    {
        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();

        // An entry is sent to the package it was queued for, never to one chosen later.
        var provider = _providers.FirstOrDefault(provider => string.Equals(provider.Name, entry.ProviderName, StringComparison.Ordinal));

        if (provider is null)
        {
            return AccountingSyncStep.Wait($"The accounting package '{entry.ProviderName}' is not enabled.");
        }

        if (!string.Equals(settings.ProviderName, entry.ProviderName, StringComparison.Ordinal))
        {
            return AccountingSyncStep.Wait($"The accounting package '{provider.DisplayName}' is not the one chosen in the settings.");
        }

        if (await provider.GetNotReadyReasonAsync(cancellationToken) is { Length: > 0 } reason)
        {
            return AccountingSyncStep.Wait(reason);
        }

        return entry.Kind switch
        {
            AccountingSyncConstants.EntryKinds.Invoice => await _exporter.ExportInvoiceAsync(provider, settings, entry, cancellationToken),
            AccountingSyncConstants.EntryKinds.CreditNote => await _exporter.ExportCreditNoteAsync(provider, settings, entry, cancellationToken),
            AccountingSyncConstants.EntryKinds.InvoiceVoid => await _exporter.ExportInvoiceVoidAsync(provider, entry, cancellationToken),
            AccountingSyncConstants.EntryKinds.DeferredRevenueRelease => await _exporter.ExportReleaseAsync(provider, settings, entry, cancellationToken),
            AccountingSyncConstants.EntryKinds.Payment => await _importer.ImportAsync(provider, entry, cancellationToken),
            _ => AccountingSyncStep.Fail($"The accounting sync entry kind '{entry.Kind}' is not known.", canRetry: false),
        };
    }

    private async Task SaveResultAsync(AccountingSyncEntry work, AccountingSyncStep step, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        // Written before the runner completes the entry, and only while this claim holds: a stop in between sends the
        // entry again with the same idempotency key, which gives back the same record.
        await _queue.UpdateAsync(work.ItemId, entry =>
        {
            if (entry.FenceToken != work.FenceToken || !string.Equals(entry.OwnerToken, work.OwnerToken, StringComparison.Ordinal))
            {
                return false;
            }

            Apply(entry, step, now);

            return true;
        }, cancellationToken);

        Apply(work, step, now);
    }

    private static void Apply(AccountingSyncEntry entry, AccountingSyncStep step, DateTime now)
    {
        entry.ExternalId = step.ExternalId ?? entry.ExternalId;
        entry.ExternalNumber = step.ExternalNumber ?? entry.ExternalNumber;
        entry.Amount = step.Amount ?? entry.Amount;
        entry.InvoiceIds = step.InvoiceIds ?? entry.InvoiceIds;
        entry.Message = step.Message;
        entry.CompletedUtc ??= now;
    }
}
