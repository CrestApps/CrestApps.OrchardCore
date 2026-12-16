using System.Security.Claims;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.ViewModels;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Services;

// The customers the inbox lists outside its page of conversations: the open customer kept on an unread-only list,
// and the agent's favorites.
public sealed partial class MessagingWorkspaceBuilder
{
    // Opening a conversation marks it read, which would drop it out of an unread-only list while the agent is still
    // answering it; the open customer keeps their row until the agent moves on. The query is the list's own but for being
    // read, so a customer the tab, the filters or the search leave out stays out.
    private async Task KeepSelectedGroupAsync(List<InboxRowGrouping.CustomerGroup> groups, ClaimsPrincipal user, string selectedCustomerKey, MessagingInboxQuery query, CancellationToken cancellationToken)
    {
        if (groups.Any(group => string.Equals(group.CustomerKey, selectedCustomerKey, StringComparison.Ordinal)))
        {
            return;
        }

        (query.CustomerKey, query.UnreadOnly) = (selectedCustomerKey, false);

        if (await FindSelectedGroupAsync(user, query, cancellationToken) is not { } selected)
        {
            return;
        }

        var selectedUtc = selected.Latest.LastMessageUtc ?? selected.Latest.CreatedUtc;
        var index = groups.FindIndex(group => (group.Latest.LastMessageUtc ?? group.Latest.CreatedUtc) < selectedUtc);

        groups.Insert(index < 0 ? groups.Count : index, selected);
    }

    // The customer's conversations the query finds and the user may view, as one inbox row.
    private async Task<InboxRowGrouping.CustomerGroup> FindSelectedGroupAsync(ClaimsPrincipal user, MessagingInboxQuery query, CancellationToken cancellationToken)
    {
        var visible = new List<MessagingConversation>();

        foreach (var conversation in await _conversationStore.QueryAsync(query, cancellationToken))
        {
            if (await AuthorizeAsync(user, conversation, ConversationOperation.View))
            {
                visible.Add(conversation);
            }
        }

        var groups = InboxRowGrouping.Group(visible);

        return groups.Count > 0 ? groups[0] : null;
    }

    private async Task<MessagingConversation> FindFavoriteConversationAsync(ClaimsPrincipal user, MessagingFavorite favorite, CancellationToken cancellationToken)
    {
        var candidates = (await _conversationStore.GetForCustomerAsync(favorite.CustomerKey, cancellationToken))?.ToList() ?? [];

        // A customer starred by their number, who has since been linked to a contact, is found by the number.
        if (candidates.Count == 0 && !string.IsNullOrEmpty(favorite.Channel) && !string.IsNullOrEmpty(favorite.ContactAddress))
        {
            var byAddress = await _conversationStore.FindByContactAsync(favorite.Channel, favorite.ContactAddress, cancellationToken);

            if (byAddress is not null)
            {
                candidates.Add(byAddress);
            }
        }

        foreach (var conversation in candidates.OrderByDescending(item => item.LastMessageUtc ?? item.CreatedUtc))
        {
            if (await AuthorizeAsync(user, conversation, ConversationOperation.View))
            {
                return conversation;
            }
        }

        return null;
    }

    // The starred customers, named by their contact record as it reads now, and by the name they were starred under
    // when the record is gone.
    private async Task<IList<FavoriteViewModel>> BuildFavoritesAsync(IReadOnlyList<MessagingFavorite> favorites, string selectedCustomerKey)
    {
        if (favorites.Count == 0)
        {
            return [];
        }

        var contactIds = favorites
            .Select(favorite => favorite.ContactContentItemId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var contacts = contactIds.Length == 0
            ? new Dictionary<string, ContentItem>(StringComparer.Ordinal)
            : (await _contentManager.GetAsync(contactIds, VersionOptions.Latest))
                .Where(item => item is not null)
                .GroupBy(item => item.ContentItemId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        var result = new List<FavoriteViewModel>();

        foreach (var favorite in favorites)
        {
            var channel = _channelResolver.Get(favorite.Channel);
            var addressDisplay = channel?.FormatAddress(favorite.ContactAddress) ?? favorite.ContactAddress;
            var contactName = !string.IsNullOrEmpty(favorite.ContactContentItemId) && contacts.TryGetValue(favorite.ContactContentItemId, out var contact)
                ? contact.DisplayText
                : null;

            result.Add(new FavoriteViewModel
            {
                Favorite = favorite,
                Name = !string.IsNullOrWhiteSpace(contactName)
                    ? contactName
                    : !string.IsNullOrWhiteSpace(favorite.DisplayName) ? favorite.DisplayName : addressDisplay,
                AddressDisplay = addressDisplay,
                ChannelIconCssClass = channel?.IconCssClass,
                IsSelected = !string.IsNullOrEmpty(selectedCustomerKey) &&
                    string.Equals(favorite.CustomerKey, selectedCustomerKey, StringComparison.Ordinal),
            });
        }

        return result;
    }
}
