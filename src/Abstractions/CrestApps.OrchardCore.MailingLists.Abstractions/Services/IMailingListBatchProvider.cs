using CrestApps.OrchardCore.MailingLists.Models;

namespace CrestApps.OrchardCore.MailingLists.Services;

/// <summary>
/// Lets a mailing list provider take many members in one call, such as an import or a list that moved to the provider.
/// A provider that has it implements it next to <see cref="IMailingListProvider"/>; the provider's outbox then sends a
/// batch of upserts of one list together and every other change one by one.
/// </summary>
public interface IMailingListBatchProvider
{
    /// <summary>
    /// Gets the most members one call takes.
    /// </summary>
    int MaxBatchSize { get; }

    /// <summary>
    /// Sends the members of one list. A provider may take only some of them, such as addresses it doesn't have yet: the
    /// ones it gives no result for are sent one by one with <see cref="IMailingListProvider.PushAsync"/>.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="members">The members, at most <see cref="MaxBatchSize"/>.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The result of each member it took, by member id.</returns>
    Task<IReadOnlyDictionary<string, MailingListPushResult>> UpsertBatchAsync(MailingList list, IReadOnlyList<MailingListMember> members, CancellationToken cancellationToken = default);
}
