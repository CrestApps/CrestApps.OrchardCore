using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Who the people of an e-mail are to the site: users, agents, contacts and the people of an account.
/// </summary>
public interface ITicketEmailPeople
{
    /// <summary>
    /// Finds the user with an e-mail address.
    /// </summary>
    /// <param name="email">The address, in its canonical form.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The user, or <see langword="null"/>.</returns>
    Task<TicketEmailUser> FindUserAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Determines whether a user may reply on a ticket, which makes them one of its agents.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="ticket">The ticket.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when the user may reply.</returns>
    Task<bool> CanReplyAsync(string userId, ContentItem ticket, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the contact with an e-mail address.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The contact's content item id, or <see langword="null"/>.</returns>
    Task<string> FindContactIdAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a new contact of an unknown sender.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <param name="name">The sender's name, if any.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The contact's content item id, or <see langword="null"/> when contacts cannot be made on the site.</returns>
    Task<string> CreateContactAsync(string email, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the person of an account with an e-mail address: one of its contacts, or a user who is a member of it and
    /// confirmed the address.
    /// </summary>
    /// <param name="accountId">The account.</param>
    /// <param name="email">The address.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The person, or <see langword="null"/> when nobody of the account has the address.</returns>
    Task<PartyRef?> FindAccountPersonAsync(string accountId, string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user is a member of an account, whether or not they confirmed their address.
    /// </summary>
    /// <param name="accountId">The account.</param>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether the user is a member.</returns>
    Task<bool> IsAccountMemberAsync(string accountId, string userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The default <see cref="ITicketEmailPeople"/>, on Orchard Core's users, the Omnichannel contacts and the Accounts module
/// when it is on.
/// </summary>
public sealed class TicketEmailPeople : ITicketEmailPeople
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailPeople"/> class.
    /// </summary>
    /// <param name="services">The services, for the users, contacts and accounts when their features are on.</param>
    public TicketEmailPeople(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public async Task<TicketEmailUser> FindUserAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(email) || _services.GetService<UserManager<IUser>>() is not { } users)
        {
            return null;
        }

        var user = await users.FindByEmailAsync(email);

        return user is null
            ? null
            : new TicketEmailUser(
                await users.GetUserIdAsync(user),
                IsConfirmed: await users.IsEmailConfirmedAsync(user),
                CanSignIn: user is not User { IsEnabled: false } && !await users.IsLockedOutAsync(user));
    }

    /// <inheritdoc/>
    public async Task<bool> CanReplyAsync(string userId, ContentItem ticket, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId)
            || _services.GetService<UserManager<IUser>>() is not { } users
            || _services.GetService<IUserClaimsPrincipalFactory<IUser>>() is not { } principals
            || await users.FindByIdAsync(userId) is not { } user)
        {
            return false;
        }

        var principal = await principals.CreateAsync(user);

        return await _services.GetRequiredService<ITicketAccessService>().CanAsync(principal, ticket, TicketOperation.Reply, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<string> FindContactIdAsync(string email, CancellationToken cancellationToken = default)
        => _services.GetService<IMessagingContactResolver>() is { } contacts
            ? await contacts.ResolveContactContentItemIdAsync(EmailChannelConstants.ChannelName, email, cancellationToken)
            : null;

    /// <inheritdoc/>
    public async Task<string> CreateContactAsync(string email, string name, CancellationToken cancellationToken = default)
    {
        if (_services.GetService<IOmnichannelContactTypeProvider>() is not { } types
            || _services.GetService<IContactMethodsWriter>() is not { } writer
            || (await types.GetContactContentTypesAsync(cancellationToken)).FirstOrDefault() is not { } contentType)
        {
            return null;
        }

        var contentManager = _services.GetRequiredService<IContentManager>();
        var contact = await contentManager.NewAsync(contentType);

        contact.DisplayText = string.IsNullOrWhiteSpace(name) ? email : name.Trim();

        if (!await writer.TrySetEmailAddressAsync(contact, email))
        {
            return null;
        }

        await contentManager.CreateAsync(contact, VersionOptions.Published);

        return contact.ContentItemId;
    }

    /// <inheritdoc/>
    public async Task<PartyRef?> FindAccountPersonAsync(string accountId, string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(accountId) || string.IsNullOrEmpty(email))
        {
            return null;
        }

        if (_services.GetService<IAccountContactFinder>() is { } finder && await finder.FindContactByEmailAsync(accountId, email, cancellationToken) is { Length: > 0 } contactId)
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
            && _services.GetService<IPartyMembershipService>() is { } membership
            && await membership.IsMemberAsync(new PartyRef(PartyKinds.Account, accountId), userId, cancellationToken);
}
