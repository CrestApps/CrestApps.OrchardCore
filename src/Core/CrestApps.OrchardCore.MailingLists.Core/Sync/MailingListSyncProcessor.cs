using System.Diagnostics;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.MailingLists.Core.Sync;

/// <summary>
/// Sends the member changes of the provider outbox to the lists' providers. Each change is claimed from the leased queue
/// and sent in a scope of its own; a failure the provider says can pass is tried again with a back-off, and after the
/// last attempt, or a refusal, the member is marked "not synced" with the provider's error. A change whose provider is
/// not registered (its feature is off) or not set up waits without using up an attempt, the member shows why, and the
/// change goes out once the provider is back.
/// </summary>
public sealed class MailingListSyncProcessor
{
    private const int MaxErrorLength = 1_000;

    private static readonly TimeSpan _lease = TimeSpan.FromMinutes(5);
    private static readonly Func<int, TimeSpan> _backoff = LeasedWorkBackoff.Exponential(TimeSpan.FromMinutes(1), TimeSpan.FromHours(6));

    private readonly ILeasedWorkQueue<MailingListSyncItem> _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MailingListsOptions _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListSyncProcessor"/> class.
    /// </summary>
    /// <param name="queue">The provider outbox.</param>
    /// <param name="scopeFactory">The scope factory, for a scope per change.</param>
    /// <param name="options">The mailing lists options, for the batch size and the attempts.</param>
    /// <param name="logger">The logger.</param>
    public MailingListSyncProcessor(
        ILeasedWorkQueue<MailingListSyncItem> queue,
        IServiceScopeFactory scopeFactory,
        IOptions<MailingListsOptions> options,
        ILogger<MailingListSyncProcessor> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Gets how many changes one batch claims.
    /// </summary>
    public int BatchSize
        => Math.Max(1, _options.SyncBatchSize);

    /// <summary>
    /// Sends one batch of the changes that are due, oldest first.
    /// </summary>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>What the batch did.</returns>
    public async Task<MailingListSyncBatchResult> RunBatchAsync(CancellationToken cancellationToken = default)
    {
        var claimed = await _queue.ClaimDueAsync(BatchSize, _lease, cancellationToken);
        var sent = 0;
        var retried = 0;
        var waiting = 0;
        var abandoned = 0;

        // Upserts of one list go together to a provider that takes many members in one call; what it doesn't take, and
        // every other change, goes one by one.
        var settled = await SettleBatchesAsync(claimed, cancellationToken);
        sent += settled.Count(outcome => outcome.Value == SyncOutcome.Sent);
        retried += settled.Count(outcome => outcome.Value == SyncOutcome.Retried);
        abandoned += settled.Count(outcome => outcome.Value == SyncOutcome.Abandoned);

        foreach (var item in claimed.Where(item => !settled.ContainsKey(item.ItemId)))
        {
            switch (await SettleAsync(item, cancellationToken))
            {
                case SyncOutcome.Sent:
                    sent++;
                    break;

                case SyncOutcome.Retried:
                    retried++;
                    break;

                case SyncOutcome.Waiting:
                    waiting++;
                    break;

                default:
                    abandoned++;
                    break;
            }
        }

        return new MailingListSyncBatchResult(claimed.Count, sent, retried, abandoned, waiting);
    }

    /// <summary>
    /// Sends one change when it is still due and no other worker claimed it, right after the request that queued it.
    /// </summary>
    /// <param name="itemId">The change's id.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>A task that completes when the change was tried.</returns>
    public async Task RunAsync(string itemId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            return;
        }

        var item = await _queue.TryClaimAsync(itemId, _lease, cancellationToken);

        if (item is not null)
        {
            await SettleAsync(item, cancellationToken);
        }
    }

    private async Task<SyncOutcome> SettleAsync(MailingListSyncItem item, CancellationToken cancellationToken)
    {
        string providerName = null;
        MailingListPushResult result;

        try
        {
            // A scope of its own: what one change commits, or fails to commit, never reaches the next.
            await using var scope = _scopeFactory.CreateAsyncScope();

            var services = scope.ServiceProvider;
            var list = await services.GetRequiredService<IMailingListManager>().FindByIdAsync(item.ListId, cancellationToken);

            if (list is null || list.IsLocal())
            {
                // The list is gone or kept on the site now: nothing is left to send.
                await _queue.CompleteAsync(item, cancellationToken: cancellationToken);

                return SyncOutcome.Sent;
            }

            var members = services.GetRequiredService<IMailingListMemberStore>();
            var member = item.Kind == MailingListPushKind.Erase ? Erased(item) : await members.FindByIdAsync(item.MemberId, cancellationToken);

            if (member is null)
            {
                await _queue.CompleteAsync(item, cancellationToken: cancellationToken);

                return SyncOutcome.Sent;
            }

            var provider = services.GetRequiredService<IMailingListProviderResolver>().Find(list.GetProviderName());

            providerName = provider?.Name ?? list.GetProviderName();

            // A provider whose feature is off, or that is not set up, can't take the change yet. The change waits without
            // using up an attempt, an erasure included, and goes out once the provider is back.
            if (provider is null)
            {
                return await WaitAsync(item, MailingListSyncWaits.ProviderMissing(providerName), cancellationToken);
            }

            if (!await provider.IsConfiguredAsync(cancellationToken))
            {
                return await WaitAsync(item, MailingListSyncWaits.ProviderNotConfigured(providerName), cancellationToken);
            }

            // A list not set up at its provider yet, such as one with no Mailchimp audience chosen, can't take the change
            // either; it goes out once the list is set up. An erasure has nothing to erase there, and it isn't kept waiting
            // with the erased person's address.
            if (string.IsNullOrWhiteSpace(provider.GetDestination(list)))
            {
                if (item.Kind == MailingListPushKind.Erase)
                {
                    await _queue.CompleteAsync(item, cancellationToken: cancellationToken);

                    return SyncOutcome.Sent;
                }

                return await WaitAsync(item, MailingListSyncWaits.ListNotSetUp(providerName), cancellationToken);
            }

            result = await provider.PushAsync(list, member, item.Kind, cancellationToken) ?? MailingListPushResult.Failure("The provider gave no answer.", canRetry: true);

            if (result.Succeeded)
            {
                await _queue.CompleteAsync(item, cancellationToken: cancellationToken);

                if (item.Kind != MailingListPushKind.Erase)
                {
                    await MarkAsync(item.MemberId, MailingListSyncState.Synced, error: null, result.ProviderMemberId, cancellationToken);
                }

                return SyncOutcome.Sent;
            }

            return await FailAsync(item, providerName, result, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "The mailing list change {ItemId} could not be sent to its provider and is tried again.", item.ItemId.SanitizeLogValue());

            return await FailAsync(item, providerName, MailingListPushResult.Failure(exception.Message, canRetry: true), cancellationToken);
        }
    }

    private async Task<Dictionary<string, SyncOutcome>> SettleBatchesAsync(IReadOnlyCollection<MailingListSyncItem> claimed, CancellationToken cancellationToken)
    {
        var settled = new Dictionary<string, SyncOutcome>(StringComparer.Ordinal);

        foreach (var group in claimed.Where(item => item.Kind == MailingListPushKind.Upsert).GroupBy(item => item.ListId, StringComparer.Ordinal))
        {
            var items = group.ToList();

            if (items.Count < 2)
            {
                continue;
            }

            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();

                var services = scope.ServiceProvider;
                var list = await services.GetRequiredService<IMailingListManager>().FindByIdAsync(group.Key, cancellationToken);

                if (list is null || list.IsLocal()
                    || services.GetRequiredService<IMailingListProviderResolver>().Find(list.GetProviderName()) is not { } provider
                    || provider is not IMailingListBatchProvider batchProvider
                    || string.IsNullOrWhiteSpace(provider.GetDestination(list))
                    || !await provider.IsConfiguredAsync(cancellationToken))
                {
                    continue;
                }

                var store = services.GetRequiredService<IMailingListMemberStore>();

                foreach (var chunk in items.Chunk(Math.Max(1, batchProvider.MaxBatchSize)))
                {
                    var members = new List<MailingListMember>(chunk.Length);

                    foreach (var item in chunk)
                    {
                        if (await store.FindByIdAsync(item.MemberId, cancellationToken) is { } member)
                        {
                            members.Add(member);
                        }
                    }

                    var results = await batchProvider.UpsertBatchAsync(list, members, cancellationToken);

                    foreach (var item in chunk)
                    {
                        if (results.TryGetValue(item.MemberId, out var result))
                        {
                            settled[item.ItemId] = await RecordAsync(item, provider.Name, result, cancellationToken);
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The changes the batch didn't settle go one by one, which retries them as usual.
                _logger.LogWarning(exception, "A batch of mailing list changes could not be sent to the provider; they are sent one by one.");
            }
        }

        return settled;
    }

    private async Task<SyncOutcome> RecordAsync(MailingListSyncItem item, string providerName, MailingListPushResult result, CancellationToken cancellationToken)
    {
        if (!result.Succeeded)
        {
            return await FailAsync(item, providerName, result, cancellationToken);
        }

        await _queue.CompleteAsync(item, cancellationToken: cancellationToken);
        await MarkAsync(item.MemberId, MailingListSyncState.Synced, error: null, result.ProviderMemberId, cancellationToken);

        return SyncOutcome.Sent;
    }

    private async Task<SyncOutcome> WaitAsync(MailingListSyncItem item, string reason, CancellationToken cancellationToken)
    {
        var status = await _queue.RetryAsync(item, reason, _ => MailingListSyncWaits.Delay, countAttempt: false, cancellationToken: cancellationToken);

        // A lost claim (the lease ran out and another worker took the change) is settled by that worker.
        if (status is not null && item.Kind != MailingListPushKind.Erase)
        {
            await MarkAsync(item.MemberId, MailingListSyncState.Pending, reason, providerMemberId: null, cancellationToken);
        }

        return SyncOutcome.Waiting;
    }

    private async Task<SyncOutcome> FailAsync(MailingListSyncItem item, string providerName, MailingListPushResult result, CancellationToken cancellationToken)
    {
        var error = ErrorText(result.Error);
        var lastAttempt = item.AttemptCount + 1 >= Math.Max(1, _options.SyncMaxAttempts);
        var retry = result.CanRetry && !lastAttempt;

        MailingListsTelemetry.SyncFailures.Add(1, new TagList
        {
            { MailingListsTelemetry.ProviderTag, string.IsNullOrEmpty(providerName) ? "unknown" : providerName },
            { "retry", retry },
        });

        if (retry)
        {
            var status = await _queue.RetryAsync(item, error, _backoff, cancellationToken: cancellationToken);

            if (status != LeasedWorkItemStatus.DeadLettered)
            {
                return SyncOutcome.Retried;
            }
        }
        else
        {
            await _queue.AbandonAsync(item, error, cancellationToken: cancellationToken);
        }

        if (item.Kind != MailingListPushKind.Erase)
        {
            await MarkAsync(item.MemberId, MailingListSyncState.Failed, error, providerMemberId: null, cancellationToken);
        }

        _logger.LogWarning("The mailing list change {ItemId} was given up after {Attempts} attempts: {Error}", item.ItemId.SanitizeLogValue(), item.AttemptCount + 1, error.SanitizeLogValue());

        return SyncOutcome.Abandoned;
    }

    // Records how the change went on the member. The member is read in a scope of its own, under the member's lock, and
    // only the sync fields change: the copy read before the push is from then, and a change committed while the
    // provider answered (an unsubscribe, a confirmation) would otherwise be saved over.
    private async Task MarkAsync(string memberId, MailingListSyncState state, string error, string providerMemberId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var members = scope.ServiceProvider.GetRequiredService<IMailingListMemberStore>();

        if (await members.FindByIdAsync(memberId, cancellationToken) is not { } found)
        {
            return;
        }

        try
        {
            await using var locker = await MailingListMemberLocks.AcquireAsync(scope.ServiceProvider.GetRequiredService<IDistributedLock>(), found.ListId, found.NormalizedEmail);

            if (await members.FindCommittedAsync(found, cancellationToken) is not { } member
                || (member.SyncState == state
                    && string.Equals(member.SyncError, error, StringComparison.Ordinal)
                    && (string.IsNullOrEmpty(providerMemberId) || string.Equals(member.ProviderMemberId, providerMemberId, StringComparison.Ordinal))))
            {
                // Deleted meanwhile, or a change that waits again for the same reason: the member stays as it is.
                return;
            }

            member.SyncState = state;
            member.SyncError = error;

            if (!string.IsNullOrEmpty(providerMemberId))
            {
                member.ProviderMemberId = providerMemberId;
            }

            await members.UpdateAsync(member, cancellationToken);
            await members.SaveChangesAsync(cancellationToken);
        }
        catch (TimeoutException)
        {
            // Another change of the member is running; it queues its own push, which records the state again.
            _logger.LogWarning("The sync state of mailing list member {MemberId} was not recorded: another change of the member is running.", memberId.SanitizeLogValue());
        }
    }

    private static MailingListMember Erased(MailingListSyncItem item)
        => string.IsNullOrEmpty(item.Email)
            ? null
            : new MailingListMember
            {
                ItemId = item.MemberId,
                ListId = item.ListId,
                NormalizedEmail = item.Email,
                Contact = new ContactInfo { Email = item.Email },
                ProviderMemberId = item.ProviderMemberId,
                Status = MailingListMemberStatus.Unsubscribed,
            };

    private static string ErrorText(string error)
    {
        var text = string.IsNullOrWhiteSpace(error) ? "The provider did not take the change." : error.Trim();

        return text.Length > MaxErrorLength ? text[..MaxErrorLength] : text;
    }

    private enum SyncOutcome
    {
        Sent,
        Retried,
        Waiting,
        Abandoned,
    }
}
