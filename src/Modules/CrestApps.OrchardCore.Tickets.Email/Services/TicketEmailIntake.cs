using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Attachments;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Takes the e-mails sent to an address mapped to a desk (<see cref="TicketEmailAddress"/>) away from the messaging
/// workspace and makes tickets of them. A reply joins its ticket by the signed reference it quotes, then by the
/// <c>In-Reply-To</c> and <c>References</c> headers, never by its subject; the id of an e-mail the site did not send counts
/// only for somebody the ticket knows. A new thread opens a ticket for the sender. Only the requester, the participants
/// and the people of the ticket's account write a public reply, and only its agents an agent reply, each when the
/// receiving side authenticated their domain (<see cref="TicketEmailSenders"/>); any other mail that names the ticket,
/// that of an agent whose account is disabled or locked out included, is an internal note with a warning, which
/// reopens nothing. A public reply to a ticket closed past its reopen window opens a follow-up (the ticket service's
/// rule). A new thread whose From domain was not authenticated opens a ticket with an unverified requester, never as
/// the user or contact the address belongs to. Copied addresses become participants only when they are people of the
/// ticket's account. Automatic mail opens nothing and is quarantined with its cause. A reply to a merged ticket goes
/// to the ticket it was merged into, and text longer than a ticket keeps is cut with a note. Mail the ticket service
/// refuses is quarantined with the reason; mail refused only because the ticket was busy is tried again from the
/// durable inbox.
/// </summary>
public sealed class TicketEmailIntake : IEmailInboundConsumer
{
    private readonly ICatalog<TicketEmailAddress> _mappings;
    private readonly IOmnichannelChannelEndpointManager _endpoints;
    private readonly ITicketService _tickets;
    private readonly ITicketEmailThreads _threads;
    private readonly TicketEmailReferences _references;
    private readonly IEmailQuarantine _quarantine;
    private readonly ITicketEmailPeople _people;
    private readonly TicketEmailSenders _senders;
    private readonly IServiceProvider _services;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailIntake"/> class.
    /// </summary>
    public TicketEmailIntake(
        ICatalog<TicketEmailAddress> mappings,
        IOmnichannelChannelEndpointManager endpoints,
        ITicketService tickets,
        ITicketEmailThreads threads,
        TicketEmailReferences references,
        IEmailQuarantine quarantine,
        ITicketEmailPeople people,
        TicketEmailSenders senders,
        IServiceProvider services,
        ILogger<TicketEmailIntake> logger,
        IStringLocalizer<TicketEmailIntake> stringLocalizer)
    {
        _mappings = mappings;
        _endpoints = endpoints;
        _tickets = tickets;
        _threads = threads;
        _references = references;
        _quarantine = quarantine;
        _people = people;
        _senders = senders;
        _services = services;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<bool> ConsumeAsync(OmnichannelMessage message, CancellationToken cancellationToken = default)
        => ReceiveAsync(message, released: false, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>
    /// The service desk takes every inbound e-mail to an address mapped to an enabled desk: it opens a ticket, adds a reply
    /// or a note, or holds an automatic one in the quarantine.
    /// </remarks>
    public async Task<bool> TakesAsync(OmnichannelMessage message, CancellationToken cancellationToken = default)
        => await FindMappingAsync(message, cancellationToken) is not null;

    /// <summary>
    /// Makes a ticket, a reply or a note of an e-mail sent to a mapped address.
    /// </summary>
    /// <param name="message">The e-mail, as the channel received it.</param>
    /// <param name="released">Whether a person released it from the quarantine, so being automatic no longer holds it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether the e-mail belonged to the service desk; <see langword="false"/> leaves it to the workspace.</returns>
    public async Task<bool> ReceiveAsync(OmnichannelMessage message, bool released, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (await FindMappingAsync(message, cancellationToken) is not { } found)
        {
            return false;
        }

        var (endpoint, mapping) = found;

        var metadata = message.GetEmailMetadata() ?? new EmailMessageMetadata();

        // An out-of-office, a bounce that slipped through, a list or bulk mail: a person did not write it, so it opens
        // nothing and is never answered, or two systems could write to each other forever. It waits for a person.
        if (metadata.IsAutoGenerated && !released)
        {
            await _quarantine.QuarantineAsync(new EmailQuarantineItem
            {
                AddressId = endpoint.ItemId,
                ServiceAddress = endpoint.Value,
                Sender = EmailAddresses.Normalize(message.CustomerAddress),
                SenderName = metadata.FromName,
                Subject = message.GetSubject(),
                MessageId = message.ProviderMessageId,
                Cause = EmailQuarantineCauses.AutomaticMail,
                Detail = "The e-mail was sent by a machine (an automatic reply or bulk mail), so it opened no ticket.",
                Source = "tickets",
                Holder = TicketsEmailConstants.QuarantineHolder,
            }, cancellationToken);

            return true;
        }

        var sender = EmailAddresses.Normalize(message.CustomerAddress);
        var subject = message.GetSubject();
        var body = message.Content;
        var (ticket, writer) = await FindTicketAsync(_references.Find(body, message.GetQuotedText(), subject), metadata, sender, cancellationToken);

        // A ticket keeps no more text than the timeline does; the rest of a longer e-mail is cut with a note, so the
        // e-mail still reaches its ticket.
        body = Fit(body);

        // Mail that names a ticket of another desk's address is still that ticket's.
        var (made, kind, refusal) = ticket is null
            ? await OpenTicketAsync(message, mapping, endpoint, metadata, sender, subject, body, cancellationToken)
            : await ReplyAsync(message, ticket, metadata, sender, writer, body, cancellationToken);

        if (refusal is not null)
        {
            // Someone else was changing the ticket: the durable inbox tries the e-mail again later.
            if (refusal.IsBusy)
            {
                throw new TimeoutException($"The e-mail could not reach its ticket now: {string.Join(" ", refusal.Errors)}");
            }

            // Anything else the ticket service refused waits in the quarantine with the reason, for a person to release
            // (once the cause is fixed) or dismiss; the e-mail is never dropped with only a log line.
            await _quarantine.QuarantineAsync(new EmailQuarantineItem
            {
                AddressId = endpoint.ItemId,
                ServiceAddress = endpoint.Value,
                Sender = sender,
                SenderName = metadata.FromName,
                Subject = subject,
                MessageId = message.ProviderMessageId,
                Cause = EmailQuarantineCauses.Refused,
                Detail = ticket is null
                    ? $"The e-mail could not open a ticket: {string.Join(" ", refusal.Errors)}"
                    : $"The e-mail could not be added to its ticket: {string.Join(" ", refusal.Errors)}",
                Source = "tickets",
                Holder = TicketsEmailConstants.QuarantineHolder,
            }, cancellationToken);

            return true;
        }

        // A note from nobody the ticket trusts is not part of its thread: the next answer does not reply to it, its id
        // leads nobody to the ticket, and whom it copies does not join (participants may write public replies).
        if (kind != TicketEmailKind.Note)
        {
            await _threads.RecordAsync(made.ContentItemId, endpoint.ItemId, message.ProviderMessageId, subject, outbound: false, cancellationToken);
            await AddParticipantsAsync(made, metadata, sender, endpoint.Value, cancellationToken);
        }

        foreach (var observer in _services.GetServices<ITicketEmailObserver>())
        {
            await observer.ReceivedAsync(made, endpoint.ItemId, sender, kind, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Gives the id of the ticket an e-mail opens: the same e-mail to the same address always opens the same one.
    /// </summary>
    /// <param name="addressId">The address it was sent to.</param>
    /// <param name="sender">Who sent it.</param>
    /// <param name="messageId">Its <c>Message-ID</c>.</param>
    /// <returns>The id, or <see langword="null"/> for an e-mail without a <c>Message-ID</c>.</returns>
    internal static string TicketIdOf(string addressId, string sender, string messageId)
        => string.IsNullOrWhiteSpace(messageId) ? null : StableIds.From("ticket-email", addressId, sender, messageId.Trim());

    /// <summary>
    /// Cuts a body longer than a ticket keeps, with a note that says so.
    /// </summary>
    /// <param name="body">The e-mail's text.</param>
    /// <returns>The text the ticket keeps.</returns>
    internal static string Fit(string body)
    {
        if (string.IsNullOrEmpty(body) || body.Trim().Length <= TimelineConstants.MaxBodyLength)
        {
            return body;
        }

        var note = $"\n\n[The rest of the e-mail was cut: a ticket keeps up to {TimelineConstants.MaxBodyLength} characters.]";

        return string.Concat(body.Trim().AsSpan(0, TimelineConstants.MaxBodyLength - note.Length), note);
    }

    // The ticket an e-mail names and who its sender is there: by the signed reference, then by the thread headers. The id
    // of an e-mail the site sent leads to its ticket like the reference. The id of one it received was chosen by its
    // sender and is known to whoever they copied, so it counts only for somebody the ticket knows, such as a customer who
    // replies to their own first message.
    private async Task<(ContentItem Ticket, TicketEmailSender Writer)> FindTicketAsync(string referencedId, EmailMessageMetadata metadata, string sender, CancellationToken cancellationToken)
    {
        var referenced = await OpenThreadAsync(referencedId, sender, cancellationToken);

        if (referenced.Ticket is not null)
        {
            return referenced;
        }

        var messageIds = new[] { metadata.InReplyTo }.Concat((metadata.References ?? []).Reverse());

        // An e-mail names many e-mails of one thread, so what its sender is to a ticket is looked up once. A ticket passed
        // over for one it received is not done with: one the site sent may follow, which leads there whoever writes.
        Dictionary<string, (ContentItem Ticket, TicketEmailSender Writer)> opened = new(StringComparer.Ordinal);

        await foreach (var message in _threads.FindMessagesAsync(messageIds, cancellationToken))
        {
            if (!opened.TryGetValue(message.TicketId, out var found))
            {
                found = await OpenThreadAsync(message.TicketId, sender, cancellationToken);
                opened[message.TicketId] = found;
            }

            if (found.Ticket is not null && (message.IsOutbound || found.Writer.Role != TicketEmailSenderRole.Unknown))
            {
                return found;
            }
        }

        return default;
    }

    // A reply to a ticket merged into another goes to the ticket it was merged into, as the ticket pages send people. A
    // merge takes the requester along as a participant, but not one kept by name only, so whoever wrote on a merged
    // ticket still does on the one it went into.
    private async Task<(ContentItem Ticket, TicketEmailSender Writer)> OpenThreadAsync(string ticketId, string sender, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(ticketId) || await _tickets.GetAsync(ticketId) is not { } ticket)
        {
            return default;
        }

        List<ContentItem> merged = [];

        while (merged.Count < 10
            && ticket.GetOrCreate<TicketPart>()?.MergedIntoId is { Length: > 0 } targetId
            && await _tickets.GetAsync(targetId) is { } target)
        {
            merged.Add(ticket);
            ticket = target;
        }

        var writer = await _senders.FindAsync(ticket, sender, cancellationToken);

        for (var index = merged.Count - 1; index >= 0 && writer.Role is TicketEmailSenderRole.Unknown or TicketEmailSenderRole.Unconfirmed; index--)
        {
            var before = await _senders.FindAsync(merged[index], sender, cancellationToken);

            if (before.Role is TicketEmailSenderRole.Requester or TicketEmailSenderRole.Person)
            {
                writer = before with { Role = TicketEmailSenderRole.Person };
            }
            else if (before.Role == TicketEmailSenderRole.Unconfirmed)
            {
                writer = before;
            }
        }

        return (ticket, writer);
    }

    private async Task<(ContentItem Ticket, TicketEmailKind Kind, TicketResult Refusal)> OpenTicketAsync(
        OmnichannelMessage message,
        TicketEmailAddress mapping,
        OmnichannelChannelEndpoint endpoint,
        EmailMessageMetadata metadata,
        string sender,
        string subject,
        string body,
        CancellationToken cancellationToken)
    {
        // The ticket is saved before its thread is: when the site stops in between, the durable inbox hands the same e-mail
        // over again, and nothing leads it to the ticket yet. The ticket's id is made from the e-mail, so the ticket it
        // opened is found, and the rest of the intake goes on with it.
        var ticketId = TicketIdOf(endpoint.ItemId, sender, message.ProviderMessageId);

        if (ticketId is not null && await _tickets.GetAsync(ticketId) is { } opened)
        {
            return (opened, TicketEmailKind.NewTicket, null);
        }

        var contentManager = _services.GetRequiredService<IContentManager>();
        var ticket = await contentManager.NewAsync(string.IsNullOrEmpty(mapping.TicketType) ? TicketsConstants.DefaultContentType : mapping.TicketType);

        ticket.ContentItemId = ticketId ?? ticket.ContentItemId;

        var (requester, unverified) = await ResolveRequesterAsync(mapping, sender, metadata.FromName, metadata.IsFromDomainAuthenticated, cancellationToken);
        var attachmentIds = await CopyFilesAsync(message, ticket.ContentItemId, requester, cancellationToken);

        var created = await _tickets.CreateAsync(new TicketCreateRequest
        {
            Ticket = ticket,
            ContentType = ticket.ContentType,
            Subject = string.IsNullOrWhiteSpace(subject) ? sender : subject.Trim(),
            Body = string.IsNullOrWhiteSpace(body) && attachmentIds.Count == 0 ? subject : body,
            AttachmentIds = attachmentIds,
            DeskId = mapping.DeskId,
            Requester = requester,
            RequesterContact = new ContactInfo { Name = metadata.FromName, Email = sender },
            Channel = TicketsEmailConstants.Channel,
            RequesterUnverified = unverified,
        }, cancellationToken);

        if (!created.Succeeded)
        {
            _logger.LogWarning(
                "An e-mail to address '{AddressId}' could not open a ticket: {Errors}",
                endpoint.ItemId.SanitizeLogValue(),
                string.Join("; ", created.Errors).SanitizeLogValue());

            return (null, default, created);
        }

        return (created.Ticket, TicketEmailKind.NewTicket, null);
    }

    private async Task<(ContentItem Ticket, TicketEmailKind Kind, TicketResult Refusal)> ReplyAsync(
        OmnichannelMessage message,
        ContentItem ticket,
        EmailMessageMetadata metadata,
        string sender,
        TicketEmailSender writer,
        string body,
        CancellationToken cancellationToken)
    {
        // Somebody the ticket knows writes on it only when the receiving side vouched for the sender's domain: anybody can
        // type a customer's or an agent's address into From, and anybody may hold the reference of a forwarded e-mail.
        // The rest is an internal note under the address alone, with a warning, so it never reopens the ticket, reaches
        // the requester or passes for the person it names.
        var warning = Warn(writer, metadata);
        var isNote = warning is not null;
        var isAgent = !isNote && writer.Role == TicketEmailSenderRole.Agent;
        var author = isNote ? default : writer.Party;

        var attachmentIds = await CopyFilesAsync(message, ticket.ContentItemId, author, cancellationToken);
        var reply = new TicketReply
        {
            Body = isNote ? Fit($"(Unverified sender {sender}) {body}") : body,
            IsInternal = isNote,
            Author = author,
            AuthorName = isNote || string.IsNullOrWhiteSpace(metadata.FromName) ? sender : metadata.FromName,
            FromRequester = !isNote && !isAgent,
            Channel = TicketsEmailConstants.Channel,
            AttachmentIds = attachmentIds,
            Properties = string.IsNullOrEmpty(message.ProviderMessageId)
                ? []
                : new Dictionary<string, string> { [TicketsEmailConstants.MessageIdProperty] = message.ProviderMessageId },
        };

        if (isNote)
        {
            reply.Properties[TimelineConstants.Properties.Notice] = warning;
        }

        var result = await _tickets.ReplyAsync(ticket.ContentItemId, reply, cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning(
                "An e-mail reply to ticket '{TicketId}' could not be added: {Errors}",
                ticket.ContentItemId.SanitizeLogValue(),
                string.Join("; ", result.Errors).SanitizeLogValue());

            return (null, default, result);
        }

        // A reply to a ticket closed past its reopen window opened a follow-up, which the thread continues on.
        var kind = !string.Equals(result.Ticket.ContentItemId, ticket.ContentItemId, StringComparison.Ordinal)
            ? TicketEmailKind.FollowUp
            : isNote ? TicketEmailKind.Note : isAgent ? TicketEmailKind.AgentReply : TicketEmailKind.Reply;

        return (result.Ticket, kind, null);
    }

    // Why an e-mail that names a ticket is not a reply to it, for the agents, or null when it is one.
    private string Warn(TicketEmailSender writer, EmailMessageMetadata metadata)
    {
        if (writer.Role == TicketEmailSenderRole.Unknown)
        {
            return S["Unverified sender: this address isn't on the ticket"].Value;
        }

        if (!metadata.IsFromDomainAuthenticated)
        {
            return S["Unverified sender: the check of the sending domain didn't pass"].Value;
        }

        return writer.Role switch
        {
            TicketEmailSenderRole.BlockedAgent => S["The agent's account is disabled or locked out"].Value,
            TicketEmailSenderRole.Unconfirmed => S["Unverified sender: the account hasn't confirmed this e-mail address"].Value,
            _ => null,
        };
    }

    // The address an inbound e-mail was sent to and its enabled desk mapping, or null when the e-mail isn't the desk's.
    private async Task<(OmnichannelChannelEndpoint Endpoint, TicketEmailAddress Mapping)?> FindMappingAsync(OmnichannelMessage message, CancellationToken cancellationToken)
    {
        if (message is null || !message.IsInbound || !string.Equals(message.Channel, EmailChannelConstants.ChannelName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var endpoint = await _endpoints.GetByServiceAddressAsync(EmailChannelConstants.ChannelName, message.ServiceAddress, cancellationToken);
        var mapping = endpoint is null
            ? null
            : (await _mappings.GetAllAsync(cancellationToken)).FirstOrDefault(candidate => candidate.Enabled && string.Equals(candidate.AddressId, endpoint.ItemId, StringComparison.Ordinal));

        return mapping is null ? null : (endpoint, mapping);
    }

    // The requester is whoever the sender is to the site: a user who confirmed the address, else a contact, else a new
    // contact when the address allows it, else only a name and an address, unverified, which the ticket's e-mails treat
    // with care. An account whose address nobody confirmed may name somebody else's address, so it is nobody's.
    // Mail whose From domain the receiving side did not vouch for (DMARC, or the domain's DKIM signature, failed or was
    // not reported) may come from anyone who typed a customer's address: it names nobody, files under no account and
    // makes no contact, and the ticket shows the agents it is unverified.
    private async Task<(PartyRef Requester, bool Unverified)> ResolveRequesterAsync(TicketEmailAddress mapping, string sender, string name, bool fromDomainAuthenticated, CancellationToken cancellationToken)
    {
        if (!fromDomainAuthenticated)
        {
            return (default, true);
        }

        if (await _people.FindUserAsync(sender, cancellationToken) is { IsConfirmed: true } user)
        {
            return (new PartyRef(PartyKinds.User, user.UserId), false);
        }

        if (await _people.FindContactIdAsync(sender, cancellationToken) is { Length: > 0 } contactId)
        {
            return (new PartyRef(PartyKinds.Contact, contactId), false);
        }

        if (mapping.CreateContacts && await _people.CreateContactAsync(sender, name, cancellationToken) is { Length: > 0 } created)
        {
            return (new PartyRef(PartyKinds.Contact, created), false);
        }

        return (default, true);
    }

    // Copied addresses join the ticket only when they are people of its account, so a reply copying an outsider never
    // shows them the ticket.
    private async Task AddParticipantsAsync(ContentItem ticket, EmailMessageMetadata metadata, string sender, string ownAddress, CancellationToken cancellationToken)
    {
        var part = ticket.GetOrCreate<TicketPart>();

        if (string.IsNullOrEmpty(part?.AccountId) || metadata.Cc is not { Count: > 0 })
        {
            return;
        }

        var participants = new List<PartyRef>();

        foreach (var copied in metadata.Cc.Select(EmailAddresses.Normalize).Where(address => !string.IsNullOrEmpty(address)).Distinct(StringComparer.Ordinal))
        {
            if (string.Equals(copied, sender, StringComparison.Ordinal) || string.Equals(copied, EmailAddresses.Normalize(ownAddress), StringComparison.Ordinal))
            {
                continue;
            }

            if (await _people.FindAccountPersonAsync(part.AccountId, copied, cancellationToken) is { } person)
            {
                participants.Add(person);
            }
        }

        var added = participants.Where(party => party != part.Requester && !part.Participants.Contains(party)).Distinct().ToList();

        if (added.Count == 0)
        {
            return;
        }

        await _tickets.EditAsync(ticket.ContentItemId, item =>
        {
            var current = item.GetOrCreate<TicketPart>();

            foreach (var party in added.Where(party => !current.Participants.Contains(party)))
            {
                current.Participants.Add(party);
            }

            item.Apply(current);

            return Task.FromResult(true);
        }, TicketActor.Site, cancellationToken);
    }

    // The e-mail's files are kept on the ticket, in the attachment store, when the Attachments feature is on.
    private async Task<List<string>> CopyFilesAsync(OmnichannelMessage message, string ticketId, PartyRef uploadedBy, CancellationToken cancellationToken)
    {
        var files = message.GetAttachments();

        if (files.Count == 0
            || _services.GetService<IAttachmentService>() is not { } attachments
            || _services.GetService<IMessagingAttachmentStore>() is not { } store)
        {
            return [];
        }

        var uploads = new List<AttachmentUpload>();

        foreach (var file in files)
        {
            var content = await store.ReadAsync(file.Id, cancellationToken);

            if (content is { Length: > 0 })
            {
                uploads.Add(new AttachmentUpload
                {
                    Owner = new RecordRef(TicketsConstants.RecordKind, ticketId),
                    FileName = string.IsNullOrWhiteSpace(file.FileName) ? "attachment" : file.FileName,
                    DeclaredContentType = file.ContentType,
                    Content = content,
                    UploadedBy = uploadedBy,
                });
            }
        }

        if (uploads.Count == 0)
        {
            return [];
        }

        var result = await attachments.AddAsync(uploads, cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning("Some files of an e-mail were not kept on ticket '{TicketId}': {Errors}", ticketId.SanitizeLogValue(), string.Join("; ", result.Errors).SanitizeLogValue());
        }

        return result.Attachments.Select(attachment => attachment.ItemId).ToList();
    }
}

/// <summary>
/// What an e-mail did to a ticket.
/// </summary>
public enum TicketEmailKind
{
    /// <summary>
    /// It opened a ticket.
    /// </summary>
    NewTicket,

    /// <summary>
    /// It was a public reply from the requester's side: the requester, a participant or a person of the account.
    /// </summary>
    Reply,

    /// <summary>
    /// It was an agent's reply.
    /// </summary>
    AgentReply,

    /// <summary>
    /// It named the ticket, but came from an address the ticket doesn't know or the receiving side did not vouch for, or
    /// from an agent whose account is disabled or locked out, so it became an internal note with a warning.
    /// </summary>
    Note,

    /// <summary>
    /// It replied to a ticket closed past its reopen window and opened a follow-up.
    /// </summary>
    FollowUp,
}

/// <summary>
/// Hears when an e-mail is added to a ticket; workflows start from it.
/// </summary>
public interface ITicketEmailObserver
{
    /// <summary>
    /// An e-mail opened a ticket or was added to one.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="addressId">The address the e-mail was sent to.</param>
    /// <param name="sender">The sender.</param>
    /// <param name="kind">What the e-mail did.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task ReceivedAsync(ContentItem ticket, string addressId, string sender, TicketEmailKind kind, CancellationToken cancellationToken = default);
}
