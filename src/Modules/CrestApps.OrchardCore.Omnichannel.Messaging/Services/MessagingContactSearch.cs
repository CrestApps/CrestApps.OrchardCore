using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.ViewModels;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Services;

/// <summary>
/// Finds contacts to message on a channel, for the composer. Matching by name is the same for every channel; the
/// channel adds matching by address and says which address of each contact to message.
/// </summary>
public sealed class MessagingContactSearch
{
    private const int MaxResults = 20;

    private readonly IMessagingChannelResolver _channelResolver;
    private readonly IOmnichannelContactTypeProvider _contactTypeProvider;
    private readonly IContentManager _contentManager;
    private readonly ISession _session;

    public MessagingContactSearch(
        IMessagingChannelResolver channelResolver,
        IOmnichannelContactTypeProvider contactTypeProvider,
        IContentManager contentManager,
        ISession session)
    {
        _channelResolver = channelResolver;
        _contactTypeProvider = contactTypeProvider;
        _contentManager = contentManager;
        _session = session;
    }

    /// <summary>
    /// Searches contacts by name, or by address on the channel, and returns those reachable on the channel.
    /// </summary>
    /// <param name="term">The term the user typed.</param>
    /// <param name="channelName">The channel the message will be sent on.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The matching contacts, each with the address to message them at.</returns>
    public async Task<IReadOnlyList<ContactSearchResult>> SearchAsync(string term, string channelName, CancellationToken cancellationToken)
    {
        var channel = _channelResolver.Get(channelName);

        if (channel is null || string.IsNullOrWhiteSpace(term) || term.Trim().Length < 2)
        {
            return [];
        }

        term = term.Trim();

        // A contact is a content item whose type carries the Omnichannel Contact part. Scope the search to those
        // content types rather than relying on a contact-index join, which only exists once a contact is indexed.
        var contactTypes = (await _contactTypeProvider.GetContactContentTypesAsync(cancellationToken)).ToArray();

        if (contactTypes.Length == 0)
        {
            return [];
        }

        var hits = new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase);

        // Name matches: the contact's display text (the tenant's title, e.g. first + last name).
        foreach (var item in await _session.Query<ContentItem, ContentItemIndex>(index =>
                    index.Latest && index.ContentType.IsIn(contactTypes) && index.DisplayText.Contains(term))
                .Take(MaxResults)
                .ListAsync(cancellationToken))
        {
            hits[item.ContentItemId] = item;
        }

        // Address matches, as the channel understands its addresses.
        var addressMatches = (await channel.SearchContactIdsByAddressAsync(term, contactTypes, MaxResults, cancellationToken))
            .Where(id => !hits.ContainsKey(id))
            .ToArray();

        if (addressMatches.Length > 0)
        {
            foreach (var item in await _contentManager.GetAsync(addressMatches, VersionOptions.Latest))
            {
                hits[item.ContentItemId] = item;
            }
        }

        var results = new List<ContactSearchResult>();

        foreach (var item in hits.Values.Take(MaxResults))
        {
            // A contact with no address on this channel cannot be messaged on it, so it is not offered.
            var addresses = channel.GetContactAddresses(item);
            var address = addresses.Count > 0 ? addresses[0] : null;

            if (string.IsNullOrEmpty(address))
            {
                continue;
            }

            var displayAddress = channel.FormatAddress(address);

            results.Add(new ContactSearchResult
            {
                Id = item.ContentItemId,
                Name = string.IsNullOrEmpty(item.DisplayText) ? displayAddress : item.DisplayText,
                Address = address,
                DisplayAddress = displayAddress,
            });
        }

        return results;
    }

    /// <summary>
    /// Reads what an agent typed in the workspace's search box into what the inbox query matches: the contacts and leads
    /// whose name contains it, and what the customer's address must contain. A term too short to search matches
    /// nothing here, so the list stays whole and the page narrows its own rows.
    /// </summary>
    /// <param name="search">The text from the search box.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The search to apply to the inbox query.</returns>
    public async Task<MessagingInboxSearchTerms> ResolveInboxSearchAsync(string search, CancellationToken cancellationToken)
    {
        var term = MessagingInboxSearch.Normalize(search);

        if (!MessagingInboxSearch.IsSearchable(term))
        {
            return new MessagingInboxSearchTerms(term, false, [], []);
        }

        var contactIds = await FindContactIdsByNameAsync(term, MessagingInboxSearch.MaxContacts, cancellationToken);

        return new MessagingInboxSearchTerms(term, true, contactIds, MessagingInboxSearch.AddressTerms(term));
    }

    /// <summary>
    /// Finds the contacts and leads whose name contains the term, on every channel, so the inbox search can match the
    /// conversations held with them.
    /// </summary>
    /// <param name="term">The term the user typed.</param>
    /// <param name="maxResults">The most contacts to return.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The identifiers of the matching contacts.</returns>
    public async Task<IReadOnlyList<string>> FindContactIdsByNameAsync(string term, int maxResults, CancellationToken cancellationToken)
    {
        term = term?.Trim();

        if (string.IsNullOrEmpty(term) || maxResults <= 0)
        {
            return [];
        }

        var contactTypes = (await _contactTypeProvider.GetContactContentTypesAsync(cancellationToken) ?? []).ToArray();

        if (contactTypes.Length == 0)
        {
            return [];
        }

        var indexes = await _session.QueryIndex<ContentItemIndex>(index =>
                index.Latest && index.ContentType.IsIn(contactTypes) && index.DisplayText.Contains(term))
            .Take(maxResults)
            .ListAsync(cancellationToken);

        return indexes
            .Select(index => index.ContentItemId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Reads the term as an address on the channel, so a composer can message an address that is not in the contacts.
    /// The term must already be written the way the channel needs a typed address; it is never reshaped into one.
    /// </summary>
    /// <param name="term">The term the user typed.</param>
    /// <param name="channelName">The channel the message will be sent on.</param>
    /// <returns>The address, with no contact id; <see langword="null"/> when the term is not a valid typed address on the channel.</returns>
    public ContactSearchResult GetAddress(string term, string channelName)
    {
        var channel = _channelResolver.Get(channelName);
        var address = term?.Trim();

        if (channel is null || string.IsNullOrEmpty(address) || !channel.IsValidNewAddress(address))
        {
            return null;
        }

        var displayAddress = channel.FormatAddress(address);

        return new ContactSearchResult
        {
            Name = displayAddress,
            Address = address,
            DisplayAddress = displayAddress,
        };
    }

    /// <summary>
    /// Finds the addresses that no contact owns on the channel and that are not written the way the channel needs a
    /// typed address, so a send refuses them. A contact's stored address is held only to the channel's own rule.
    /// </summary>
    /// <param name="addresses">The addresses as they were typed or picked.</param>
    /// <param name="channelName">The channel the message will be sent on.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The refused addresses, in the order given; empty when the channel is unknown.</returns>
    public async Task<IReadOnlyList<string>> FindInvalidNewAddressesAsync(
        IEnumerable<string> addresses,
        string channelName,
        CancellationToken cancellationToken)
    {
        var channel = _channelResolver.Get(channelName);
        var invalid = new List<string>();

        if (channel is null)
        {
            return invalid;
        }

        foreach (var address in addresses ?? [])
        {
            if (string.IsNullOrWhiteSpace(address) || channel.IsValidNewAddress(address.Trim()))
            {
                continue;
            }

            var normalized = channel.NormalizeAddress(address);

            if (string.IsNullOrEmpty(normalized) || (await channel.FindContactIdsAsync(normalized, cancellationToken)).Count == 0)
            {
                invalid.Add(address.Trim());
            }
        }

        return invalid;
    }

    /// <summary>
    /// Finds the contact that owns an exact address on the channel, so a composer opened for that address can show
    /// the contact in its To line rather than as a bare address.
    /// </summary>
    /// <param name="address">The address, in any format the channel accepts.</param>
    /// <param name="channelName">The channel the message will be sent on.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The contact, messaged at the requested address; <see langword="null"/> when no contact owns it.</returns>
    public async Task<ContactSearchResult> FindByAddressAsync(string address, string channelName, CancellationToken cancellationToken)
    {
        var channel = _channelResolver.Get(channelName);
        var normalized = channel?.NormalizeAddress(address);

        if (string.IsNullOrEmpty(normalized))
        {
            return null;
        }

        var contactIds = await channel.FindContactIdsAsync(normalized, cancellationToken);

        if (contactIds.Count == 0)
        {
            return null;
        }

        var contact = await _contentManager.GetAsync(contactIds[0], VersionOptions.Latest);

        if (contact is null)
        {
            return null;
        }

        var displayAddress = channel.FormatAddress(normalized);

        // The contact is messaged at the address asked for, not at their preferred one: the agent chose that number.
        return new ContactSearchResult
        {
            Id = contact.ContentItemId,
            Name = string.IsNullOrEmpty(contact.DisplayText) ? displayAddress : contact.DisplayText,
            Address = normalized,
            DisplayAddress = displayAddress,
        };
    }
}
