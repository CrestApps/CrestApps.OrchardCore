using CrestApps.OrchardCore.Parties.Models;
using OrchardCore.ContentManagement;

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
