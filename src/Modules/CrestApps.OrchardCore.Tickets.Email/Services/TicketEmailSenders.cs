using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Tells what a sender's address is to a ticket, so only its requester, its participants, the people of its account and
/// its agents write on it by e-mail.
/// </summary>
public sealed class TicketEmailSenders
{
    private readonly ITicketEmailPeople _people;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailSenders"/> class.
    /// </summary>
    /// <param name="people">Who the addresses are to the site.</param>
    public TicketEmailSenders(ITicketEmailPeople people)
    {
        _people = people;
    }

    /// <summary>
    /// Finds what an address is to a ticket.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="address">The sender's address, in its canonical form.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The sender's role and party.</returns>
    public async Task<TicketEmailSender> FindAsync(ContentItem ticket, string address, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        if (string.IsNullOrEmpty(address))
        {
            return default;
        }

        var part = ticket.GetOrCreate<TicketPart>();
        var user = await _people.FindUserAsync(address, cancellationToken);
        var userParty = user is null ? default : new PartyRef(PartyKinds.User, user.UserId);
        var mayReply = user is not null && await _people.CanReplyAsync(user.UserId, ticket, cancellationToken);
        var contactParty = await _people.FindContactIdAsync(address, cancellationToken) is { Length: > 0 } contactId
            ? new PartyRef(PartyKinds.Contact, contactId)
            : default;

        // Asked first, so an agent who may no longer sign in is not let in as a participant or a person of the account.
        if (mayReply && !user.CanSignIn)
        {
            return new TicketEmailSender(TicketEmailSenderRole.BlockedAgent, userParty);
        }

        // An account whose address nobody confirmed may name somebody else's address, so it makes the sender nobody. The
        // address on the ticket itself is the one its e-mails go to, whoever the requester is to the site.
        List<PartyRef> parties = [];

        if (user is { IsConfirmed: true })
        {
            parties.Add(userParty);
        }

        if (!contactParty.IsEmpty)
        {
            parties.Add(contactParty);
        }

        if (string.Equals(EmailAddresses.Normalize(part.RequesterContact?.Email), address, StringComparison.Ordinal)
            || parties.Contains(part.Requester))
        {
            return new TicketEmailSender(TicketEmailSenderRole.Requester, part.Requester);
        }

        if (mayReply && userParty != part.Requester)
        {
            return new TicketEmailSender(TicketEmailSenderRole.Agent, userParty);
        }

        foreach (var party in parties)
        {
            if (part.Participants.Contains(party))
            {
                return new TicketEmailSender(TicketEmailSenderRole.Person, party);
            }
        }

        if (await _people.FindAccountPersonAsync(part.AccountId, address, cancellationToken) is { } person)
        {
            return new TicketEmailSender(TicketEmailSenderRole.Person, person);
        }

        // Told apart from a stranger, so the agents learn that confirming the address is what is missing.
        return user is { IsConfirmed: false }
            && (part.Requester == userParty
                || part.Participants.Contains(userParty)
                || await _people.IsAccountMemberAsync(part.AccountId, user.UserId, cancellationToken))
            ? new TicketEmailSender(TicketEmailSenderRole.Unconfirmed, userParty)
            : default;
    }
}
