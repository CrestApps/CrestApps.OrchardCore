using CrestApps.OrchardCore.MailingLists.Core.Indexes;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.MailingLists.Core.Sync;

/// <summary>
/// Sends a list's members to the provider it moved to, in the background: a subscribed or pending member is upserted,
/// and an unsubscribed one is unsubscribed (an address the provider has stops getting mail there). The changes wait in
/// the provider's outbox, which sends a batch of them together when the provider can.
/// </summary>
/// <remarks>
/// The step's data holds, for each list to send, by list id, where it sends (its provider and the place there, such as
/// a Mailchimp audience). The cursor is the list, that place and the last member done, so a list that moves again while
/// it is being sent starts over from its first member.
/// </remarks>
public sealed class MailingListProviderResyncStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "MailingLists.ProviderResync";

    private const int PageSize = 100;

    private readonly ISession _session;
    private readonly IMailingListManager _lists;
    private readonly IMailingListMemberStore _members;
    private readonly ILeasedWorkQueue<MailingListSyncItem> _queue;
    private readonly IDistributedLock _locks;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListProviderResyncStep"/> class.
    /// </summary>
    public MailingListProviderResyncStep(
        ISession session,
        IMailingListManager lists,
        IMailingListMemberStore members,
        ILeasedWorkQueue<MailingListSyncItem> queue,
        IDistributedLock locks,
        IClock clock)
    {
        _session = session;
        _lists = lists;
        _members = members;
        _queue = queue;
        _locks = locks;
        _clock = clock;
    }

    /// <inheritdoc/>
    public string Name
        => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var listId = context.Data.Keys.Order(StringComparer.Ordinal).FirstOrDefault();

        if (listId is null)
        {
            return true;
        }

        var key = listId + "|" + context.Data[listId];
        var (cursorKey, after) = ReadCursor(context.Cursor);

        if (!string.Equals(cursorKey, key, StringComparison.Ordinal))
        {
            after = 0;
        }

        var list = await _lists.FindByIdAsync(listId, cancellationToken);

        // A list that was deleted, or moved back to the site, has nothing to send.
        if (list is null || list.IsLocal())
        {
            return Done(context, listId);
        }

        var page = (await _session
            .Query<MailingListMember, MailingListMemberIndex>(index => index.ListId == listId && index.DocumentId > after, collection: MailingListsConstants.CollectionName)
            .OrderBy(index => index.DocumentId)
            .Take(PageSize)
            .ListAsync(cancellationToken)).ToList();

        foreach (var loaded in page)
        {
            await QueueAsync(list, loaded, cancellationToken);

            after = loaded.Id;
        }

        context.Cursor = key + ":" + after.ToString(System.Globalization.CultureInfo.InvariantCulture);

        return page.Count < PageSize && Done(context, listId);
    }

    // The list is done: the next run takes the next list, or the step ends.
    private static bool Done(ResumableStepContext context, string listId)
    {
        context.Data.Remove(listId);
        context.Cursor = null;

        return context.Data.Count == 0;
    }

    private async Task QueueAsync(MailingList list, MailingListMember loaded, CancellationToken cancellationToken)
    {
        var (locker, locked) = await _locks.TryAcquireLockAsync(MailingListMemberChanges.LockKey(loaded.ListId, loaded.NormalizedEmail), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));

        if (!locked)
        {
            throw new TimeoutException("A member is being changed; the step runs again.");
        }

        await using (locker)
        {
            var member = await _members.FindCommittedAsync(loaded, cancellationToken);

            MailingListPushKind? kind = member?.Status switch
            {
                MailingListMemberStatus.Subscribed or MailingListMemberStatus.Pending => MailingListPushKind.Upsert,
                // A member the site cleaned (its own sending bounced) is unsubscribed at the new place too, in case the
                // address is already there.
                MailingListMemberStatus.Unsubscribed or MailingListMemberStatus.Cleaned => MailingListPushKind.Unsubscribe,
                _ => null,
            };

            if (kind is null)
            {
                return;
            }

            // Queued without sending right away: the outbox's background task sends them in batches.
            await _queue.EnqueueAsync(new MailingListSyncItem
            {
                ListId = list.ItemId,
                MemberId = member.ItemId,
                Kind = kind.Value,
                CreatedUtc = _clock.UtcNow,
            }, cancellationToken);

            // The member's id at the old provider means nothing at the new one.
            member.ProviderMemberId = null;
            member.SyncState = MailingListSyncState.Pending;
            member.SyncError = null;

            await _session.SaveAsync(member, checkConcurrency: false, collection: MailingListsConstants.CollectionName, cancellationToken: cancellationToken);
            await _session.FlushAsync(cancellationToken);
        }
    }

    private static (string ListId, long After) ReadCursor(string cursor)
    {
        var colon = cursor?.LastIndexOf(':') ?? -1;

        return colon > 0 && long.TryParse(cursor[(colon + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var after)
            ? (cursor[..colon], after)
            : (null, 0);
    }
}
