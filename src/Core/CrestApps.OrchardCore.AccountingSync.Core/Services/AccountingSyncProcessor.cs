using CrestApps.Core.Support;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Sends the sync log's entries: claims each under a lease, does what it asks in a scope of its own, and settles it. A
/// try that fails for a reason that may pass is retried with a growing delay, and given up after the queue's attempts; a
/// try that can't start, such as for a mapping not made yet, waits without using up an attempt.
/// </summary>
public sealed class AccountingSyncProcessor
{
    private const int MaxErrorLength = 1_000;

    private static readonly TimeSpan _lease = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _waitDelay = TimeSpan.FromMinutes(5);
    private static readonly Func<int, TimeSpan> _backoff = LeasedWorkBackoff.Exponential(TimeSpan.FromMinutes(1), TimeSpan.FromHours(6));

    private readonly ILeasedWorkQueue<AccountingSyncEntry> _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingSyncProcessor"/> class.
    /// </summary>
    /// <param name="queue">The queue.</param>
    /// <param name="scopeFactory">The scope factory.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public AccountingSyncProcessor(
        ILeasedWorkQueue<AccountingSyncEntry> queue,
        IServiceScopeFactory scopeFactory,
        IClock clock,
        ILogger<AccountingSyncProcessor> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Sends the entries that are due, up to a batch.
    /// </summary>
    /// <param name="batchSize">The most entries to send.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many entries were claimed.</returns>
    public async Task<int> RunDueAsync(int batchSize = 20, CancellationToken cancellationToken = default)
    {
        var claimed = await _queue.ClaimDueAsync(Math.Max(1, batchSize), _lease, cancellationToken);

        foreach (var entry in claimed)
        {
            await SettleAsync(entry, cancellationToken);
        }

        return claimed.Count;
    }

    /// <summary>
    /// Sends one entry, when it is due and no one else is sending it.
    /// </summary>
    /// <param name="entryId">The entry's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome, or <see langword="null"/> when the entry was not claimed.</returns>
    public async Task<AccountingSyncStepOutcome?> RunAsync(string entryId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(entryId))
        {
            return null;
        }

        var entry = await _queue.TryClaimAsync(entryId, _lease, cancellationToken);

        return entry is null ? null : await SettleAsync(entry, cancellationToken);
    }

    private async Task<AccountingSyncStepOutcome> SettleAsync(AccountingSyncEntry entry, CancellationToken cancellationToken)
    {
        AccountingSyncStep step;

        try
        {
            // A scope of its own: what one entry commits, or fails to commit, never reaches the next.
            await using var scope = _scopeFactory.CreateAsyncScope();

            step = await RunStepAsync(scope.ServiceProvider, entry, cancellationToken);

            // The mappings the step made for customers and items created at the package are kept whatever came after.
            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "The accounting sync entry {EntryId} failed and is tried again.", entry.ItemId.SanitizeLogValue());

            step = AccountingSyncStep.Fail(exception.Message, canRetry: true);
        }

        switch (step.Outcome)
        {
            case AccountingSyncStepOutcome.Done:
                if (await _queue.CompleteAsync(entry, done => Apply(done, step, _clock.UtcNow), cancellationToken))
                {
                    Apply(entry, step, _clock.UtcNow);
                    await NotifyAsync((observer, token) => observer.CompletedAsync(entry, token), cancellationToken);
                }

                return AccountingSyncStepOutcome.Done;

            case AccountingSyncStepOutcome.Wait:
                await _queue.RetryAsync(entry, Trim(step.Error), _ => _waitDelay, countAttempt: false, cancellationToken: cancellationToken);

                return AccountingSyncStepOutcome.Wait;

            default:
                var failed = !step.CanRetry
                    ? await _queue.AbandonAsync(entry, Trim(step.Error), cancellationToken: cancellationToken)
                    : await _queue.RetryAsync(entry, Trim(step.Error), _backoff, cancellationToken: cancellationToken) == LeasedWorkItemStatus.DeadLettered;

                if (failed)
                {
                    entry.Status = LeasedWorkItemStatus.DeadLettered;
                    entry.LastError = Trim(step.Error);
                    _logger.LogWarning("The accounting sync entry {EntryId} was given up: {Error}", entry.ItemId.SanitizeLogValue(), entry.LastError.SanitizeLogValue());
                    await NotifyAsync((observer, token) => observer.FailedAsync(entry, token), cancellationToken);
                }

                return AccountingSyncStepOutcome.Failed;
        }
    }

    private static async Task<AccountingSyncStep> RunStepAsync(IServiceProvider services, AccountingSyncEntry entry, CancellationToken cancellationToken)
    {
        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<AccountingSyncSettings>();

        // An entry is sent to the package it was queued for, never to one chosen later.
        var provider = services.GetServices<IAccountingProvider>().FirstOrDefault(provider => string.Equals(provider.Name, entry.ProviderName, StringComparison.Ordinal));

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

        var exporter = services.GetRequiredService<AccountingDocumentExporter>();

        return entry.Kind switch
        {
            AccountingSyncConstants.EntryKinds.Invoice => await exporter.ExportInvoiceAsync(provider, settings, entry, cancellationToken),
            AccountingSyncConstants.EntryKinds.CreditNote => await exporter.ExportCreditNoteAsync(provider, settings, entry, cancellationToken),
            AccountingSyncConstants.EntryKinds.InvoiceVoid => await exporter.ExportInvoiceVoidAsync(provider, entry, cancellationToken),
            AccountingSyncConstants.EntryKinds.DeferredRevenueRelease => await exporter.ExportReleaseAsync(provider, settings, entry, cancellationToken),
            AccountingSyncConstants.EntryKinds.Payment => await services.GetRequiredService<AccountingPaymentImporter>().ImportAsync(provider, entry, cancellationToken),
            _ => AccountingSyncStep.Fail($"The accounting sync entry kind '{entry.Kind}' is not known.", canRetry: false),
        };
    }

    private async Task NotifyAsync(Func<IAccountingSyncObserver, CancellationToken, Task> notify, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        foreach (var observer in scope.ServiceProvider.GetServices<IAccountingSyncObserver>())
        {
            try
            {
                await notify(observer, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "An accounting sync observer failed.");
            }
        }
    }

    private static void Apply(AccountingSyncEntry entry, AccountingSyncStep step, DateTime now)
    {
        entry.ExternalId = step.ExternalId ?? entry.ExternalId;
        entry.ExternalNumber = step.ExternalNumber ?? entry.ExternalNumber;
        entry.Amount = step.Amount ?? entry.Amount;
        entry.Message = step.Message;
        entry.LastError = null;
        entry.Status = LeasedWorkItemStatus.Completed;
        entry.CompletedUtc ??= now;
    }

    private static string Trim(string error)
        => string.IsNullOrEmpty(error) || error.Length <= MaxErrorLength ? error : error[..MaxErrorLength];
}
