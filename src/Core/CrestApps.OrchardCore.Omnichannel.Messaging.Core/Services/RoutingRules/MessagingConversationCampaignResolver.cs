using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services.RoutingRules;

/// <summary>
/// Finds the campaign a conversation belongs to when nothing recorded one on it.
/// </summary>
internal interface IMessagingConversationCampaignResolver
{
    /// <summary>
    /// Finds the campaign of the contact's latest campaign activity on any channel.
    /// </summary>
    /// <param name="conversation">The conversation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The campaign's identifier, or <see langword="null"/> when the contact has no campaign activity.</returns>
    Task<string> ResolveAsync(MessagingConversation conversation, CancellationToken cancellationToken = default);
}

/// <summary>
/// The default <see cref="IMessagingConversationCampaignResolver"/>. A campaign reaches its contacts through activities,
/// such as a dialer's calls, while the text that follows one (a workflow's "sorry we missed you", say) and the contact's
/// reply carry no campaign. The contact's most recently worked campaign activity is the campaign the contact is
/// answering, whatever channel the activity was on.
/// </summary>
internal sealed class MessagingConversationCampaignResolver : IMessagingConversationCampaignResolver
{
    private readonly ISession _session;
    private readonly IMessagingChannelResolver _channelResolver;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessagingConversationCampaignResolver"/> class.
    /// </summary>
    /// <param name="session">The YesSql session the activities are read from.</param>
    /// <param name="channelResolver">The messaging channels, which find every contact the address belongs to.</param>
    public MessagingConversationCampaignResolver(ISession session, IMessagingChannelResolver channelResolver)
    {
        _session = session;
        _channelResolver = channelResolver;
    }

    /// <inheritdoc/>
    public async Task<string> ResolveAsync(MessagingConversation conversation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conversation);

        var contactIds = await GetContactIdsAsync(conversation, cancellationToken);

        if (contactIds.Count == 0)
        {
            return null;
        }

        // The activity worked last is the one the contact is answering; one never worked yet (a dialer's queued call)
        // counts from when it was created, after any that were.
        var completed = await _session.Query<OmnichannelActivity, OmnichannelActivityIndex>(
                index => index.ContactContentItemId.IsIn(contactIds) &&
                    index.CampaignId != null &&
                    index.CompletedUtc != null,
                collection: OmnichannelConstants.CollectionName)
            .OrderByDescending(index => index.CompletedUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (!string.IsNullOrEmpty(completed?.CampaignId))
        {
            return completed.CampaignId;
        }

        var latest = await _session.Query<OmnichannelActivity, OmnichannelActivityIndex>(
                index => index.ContactContentItemId.IsIn(contactIds) &&
                    index.CampaignId != null,
                collection: OmnichannelConstants.CollectionName)
            .OrderByDescending(index => index.CreatedUtc)
            .FirstOrDefaultAsync(cancellationToken);

        return string.IsNullOrEmpty(latest?.CampaignId) ? null : latest.CampaignId;
    }

    // The same number can belong to more than one contact (a lead and the customer it became, say), and the activity may
    // be on any of them, so every contact the address matches is read, not only the one the conversation shows.
    private async Task<IReadOnlyList<string>> GetContactIdsAsync(MessagingConversation conversation, CancellationToken cancellationToken)
    {
        var ids = new List<string>();

        if (!string.IsNullOrEmpty(conversation.ContactContentItemId))
        {
            ids.Add(conversation.ContactContentItemId);
        }

        var channel = _channelResolver.Get(conversation.Channel);

        if (channel is not null && !string.IsNullOrEmpty(conversation.ContactAddress))
        {
            foreach (var id in await channel.FindContactIdsAsync(conversation.ContactAddress, cancellationToken))
            {
                if (!string.IsNullOrEmpty(id) && !ids.Contains(id, StringComparer.Ordinal))
                {
                    ids.Add(id);
                }
            }
        }

        return ids;
    }
}
