using System.Net;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Sends the requester e-mails of a ticket that came in by e-mail from the address it came to, in its thread: the
/// <c>In-Reply-To</c> and <c>References</c> of the thread's latest e-mail, the subject it replied to, and the ticket's
/// signed reference at the end, so the requester's answer threads back to the ticket whatever their mail client keeps.
/// The acknowledgement is marked as an automatic reply, so the requester's own autoresponder does not answer it. When the
/// address cannot send it (no transport, a refusal), the e-mail goes the usual way, with the reference added.
/// </summary>
public sealed class TicketEmailRoute : ITicketRequesterEmailRoute
{
    private readonly ITicketEmailThreads _threads;
    private readonly TicketEmailReferences _references;
    private readonly ICatalog<TicketEmailAddress> _mappings;
    private readonly IOmnichannelChannelEndpointManager _endpoints;
    private readonly IEnumerable<IEmailTransport> _transports;
    private readonly IEmailSuppressionList _suppressions;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailRoute"/> class.
    /// </summary>
    public TicketEmailRoute(
        ITicketEmailThreads threads,
        TicketEmailReferences references,
        ICatalog<TicketEmailAddress> mappings,
        IOmnichannelChannelEndpointManager endpoints,
        IEnumerable<IEmailTransport> transports,
        IEmailSuppressionList suppressions,
        ILogger<TicketEmailRoute> logger)
    {
        _threads = threads;
        _references = references;
        _mappings = mappings;
        _endpoints = endpoints;
        _transports = transports;
        _suppressions = suppressions;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<bool> TrySendAsync(TicketEmailOutboxItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (string.IsNullOrEmpty(item.TicketId) || !EmailAddresses.IsUsable(EmailAddresses.Normalize(item.To)))
        {
            return false;
        }

        var thread = await _threads.GetThreadAsync(item.TicketId, cancellationToken);

        if (thread is null)
        {
            return false;
        }

        // The reference goes on every e-mail of the ticket, whichever way it leaves.
        var reference = _references.Create(item.TicketId);

        if (item.Html?.Contains(reference, StringComparison.Ordinal) != true)
        {
            item.Html += $"<p style=\"color:#8a8a8a;font-size:11px\">{WebUtility.HtmlEncode(reference)}</p>";
        }

        var mapping = (await _mappings.GetAllAsync(cancellationToken)).FirstOrDefault(candidate => candidate.Enabled && string.Equals(candidate.AddressId, thread.AddressId, StringComparison.Ordinal));
        var endpoint = mapping is null ? null : await _endpoints.FindByIdAsync(thread.AddressId, cancellationToken);

        if (endpoint is null || await _suppressions.FindAsync(item.To, cancellationToken) is not null)
        {
            return false;
        }

        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();
        var transport = EmailTransportSelection.Select(_transports, endpoint);

        if (transport is null)
        {
            return false;
        }

        var message = new EmailTransportMessage
        {
            FromAddress = endpoint.Value,
            FromName = settings.SenderName,
            ToAddress = item.To,
            // An answer replies to the requester's own subject; a notice (received, solved) keeps its own.
            Subject = string.Equals(item.Kind, TicketsConstants.EmailKinds.Reply, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(thread.Subject)
                ? ReplySubject(thread.Subject)
                : item.Subject,
            HtmlBody = item.Html,
            TextBody = EmailHtmlToText.Convert(item.Html),
            MessageId = $"{UniqueId.GenerateId()}@{Domain(endpoint.Value)}",
            InReplyTo = thread.LastMessageId,
            References = [.. thread.References],
        };

        // The acknowledgement is automatic: an autoresponder that honours the header leaves it unanswered.
        if (string.Equals(item.Kind, TicketsConstants.EmailKinds.Received, StringComparison.Ordinal))
        {
            message.Headers["Auto-Submitted"] = "auto-replied";
        }

        var result = await transport.SendAsync(message, settings, cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning(
                "The e-mail of ticket '{TicketId}' could not be sent from its address '{AddressId}' and goes the usual way.",
                item.TicketId.SanitizeLogValue(),
                endpoint.ItemId.SanitizeLogValue());

            return false;
        }

        // A transport that cannot set the Message-ID (Orchard Core's e-mail service) reports the one it used, if any.
        var sentId = result.ProviderMessageId ?? (transport.SupportsHeaders ? message.MessageId : null);

        await _threads.RecordAsync(item.TicketId, endpoint.ItemId, sentId, thread.Subject, outbound: true, cancellationToken);

        return true;
    }

    private static string ReplySubject(string subject)
        => subject.TrimStart().StartsWith("Re:", StringComparison.OrdinalIgnoreCase) ? subject.Trim() : $"Re: {subject.Trim()}";

    private static string Domain(string address)
    {
        var at = address?.LastIndexOf('@') ?? -1;

        return at > 0 && at < address.Length - 1 ? address[(at + 1)..] : "localhost";
    }
}
