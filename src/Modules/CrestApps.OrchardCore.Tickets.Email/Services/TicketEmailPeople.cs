using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Identity;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// The default <see cref="ITicketEmailPeople"/>, on Orchard Core's users, the Omnichannel contacts and the Accounts module
/// when it is on.
/// </summary>
public sealed class TicketEmailPeople : ITicketEmailPeople
{
    private readonly IContentManager _contentManager;
    private readonly ITicketAccessService _access;
    private readonly UserPrincipals _principals;
    private readonly UserManager<IUser> _users;
    private readonly IMessagingContactResolver _contacts;
    private readonly IOmnichannelContactTypeProvider _contactTypes;
    private readonly IContactMethodsWriter _contactMethods;
    private readonly IAccountContactFinder _accountContacts;
    private readonly IPartyMembershipService _memberships;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailPeople"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="access">The ticket access service.</param>
    /// <param name="principals">Who a user is to the access checks.</param>
    /// <param name="users">The user manager, or <see langword="null"/> when its feature is off.</param>
    /// <param name="contacts">The messaging contact resolver, or <see langword="null"/> when its feature is off.</param>
    /// <param name="contactTypes">The omnichannel contact type provider, or <see langword="null"/> when its feature is off.</param>
    /// <param name="contactMethods">The contact methods writer, or <see langword="null"/> when its feature is off.</param>
    /// <param name="accountContacts">The account contact finder, or <see langword="null"/> when its feature is off.</param>
    /// <param name="memberships">The party membership service, or <see langword="null"/> when its feature is off.</param>
    public TicketEmailPeople(
        IContentManager contentManager,
        ITicketAccessService access,
        UserPrincipals principals,
        UserManager<IUser> users = null,
        IMessagingContactResolver contacts = null,
        IOmnichannelContactTypeProvider contactTypes = null,
        IContactMethodsWriter contactMethods = null,
        IAccountContactFinder accountContacts = null,
        IPartyMembershipService memberships = null)
    {
        _contentManager = contentManager;
        _access = access;
        _users = users;
        _principals = principals;
        _contacts = contacts;
        _contactTypes = contactTypes;
        _contactMethods = contactMethods;
        _accountContacts = accountContacts;
        _memberships = memberships;
    }

    /// <inheritdoc/>
    public async Task<TicketEmailUser> FindUserAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(email) || _users is null)
        {
            return null;
        }

        var user = await _users.FindByEmailAsync(email);

        return user is null
            ? null
            : new TicketEmailUser(
                await _users.GetUserIdAsync(user),
                IsConfirmed: await _users.IsEmailConfirmedAsync(user),
                CanSignIn: user is not User { IsEnabled: false } && !await _users.IsLockedOutAsync(user));
    }

    /// <inheritdoc/>
    public async Task<bool> CanReplyAsync(string userId, ContentItem ticket, CancellationToken cancellationToken = default)
        => await _principals.FindEnabledAsync(userId) is { } principal
            && await _access.CanAsync(principal, ticket, TicketOperation.Reply, cancellationToken);

    /// <inheritdoc/>
    public async Task<string> FindContactIdAsync(string email, CancellationToken cancellationToken = default)
        => _contacts is not null
            ? await _contacts.ResolveContactContentItemIdAsync(EmailChannelConstants.ChannelName, email, cancellationToken)
            : null;

    /// <inheritdoc/>
    public async Task<string> CreateContactAsync(string email, string name, CancellationToken cancellationToken = default)
    {
        if (_contactTypes is null
            || _contactMethods is null
            || (await _contactTypes.GetContactContentTypesAsync(cancellationToken)).FirstOrDefault() is not { } contentType)
        {
            return null;
        }

        var contact = await _contentManager.NewAsync(contentType);

        contact.DisplayText = string.IsNullOrWhiteSpace(name) ? email : name.Trim();

        if (!await _contactMethods.TrySetEmailAddressAsync(contact, email))
        {
            return null;
        }

        await _contentManager.CreateAsync(contact, VersionOptions.Published);

        return contact.ContentItemId;
    }

    /// <inheritdoc/>
    public async Task<PartyRef?> FindAccountPersonAsync(string accountId, string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(accountId) || string.IsNullOrEmpty(email))
        {
            return null;
        }

        if (_accountContacts is not null && await _accountContacts.FindContactByEmailAsync(accountId, email, cancellationToken) is { Length: > 0 } contactId)
        {
            return new PartyRef(PartyKinds.Contact, contactId);
        }

        return await FindUserAsync(email, cancellationToken) is { IsConfirmed: true } user && await IsAccountMemberAsync(accountId, user.UserId, cancellationToken)
            ? new PartyRef(PartyKinds.User, user.UserId)
            : null;
    }

    /// <inheritdoc/>
    public async Task<bool> IsAccountMemberAsync(string accountId, string userId, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(accountId)
            && !string.IsNullOrEmpty(userId)
            && _memberships is not null
            && await _memberships.IsMemberAsync(new PartyRef(PartyKinds.Account, accountId), userId, cancellationToken);
}
