using System.Net;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Sends the requester e-mails of a ticket that came in by e-mail from the address it came to, in its thread: the
/// <c>In-Reply-To</c> and <c>References</c> of the thread's latest e-mail, the subject it replied to, and the ticket's
/// signed reference at the end, so the requester's answer threads back to the ticket whatever their mail client keeps.
/// They go through the e-mail channel's <see cref="IEmailDispatcher"/>, so the address's suppression list, pauses, limits
/// and delivery log hold for them. Every notice but an agent's reply is automatic: it is marked so, and held back while
/// the address is paused or at its limit. A suppressed or refused requester gets no e-mail at all; when the address
/// itself cannot send (no transport, a server that is down), the e-mail goes the usual way, with the reference added.
/// </summary>
public sealed class TicketEmailRoute : ITicketRequesterEmailRoute
{
    private readonly ITicketEmailThreads _threads;
    private readonly TicketEmailReferences _references;
    private readonly ICatalog<TicketEmailAddress> _mappings;
    private readonly IOmnichannelChannelEndpointManager _endpoints;
    private readonly IEmailDispatcher _dispatcher;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailRoute"/> class.
    /// </summary>
    public TicketEmailRoute(
        ITicketEmailThreads threads,
        TicketEmailReferences references,
        ICatalog<TicketEmailAddress> mappings,
        IOmnichannelChannelEndpointManager endpoints,
        IEmailDispatcher dispatcher,
        ILogger<TicketEmailRoute> logger)
    {
        _threads = threads;
        _references = references;
        _mappings = mappings;
        _endpoints = endpoints;
        _dispatcher = dispatcher;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<TicketEmailRouteResult> TrySendAsync(TicketEmailOutboxItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (string.IsNullOrEmpty(item.TicketId) || !EmailAddresses.IsUsable(EmailAddresses.Normalize(item.To)))
        {
            return TicketEmailRouteResult.NotTaken;
        }

        var thread = await _threads.GetThreadAsync(item.TicketId, cancellationToken);

        if (thread is null)
        {
            return TicketEmailRouteResult.NotTaken;
        }

        // The reference goes on every e-mail of the ticket, whichever way it leaves.
        var reference = _references.Create(item.TicketId);

        if (item.Html?.Contains(reference, StringComparison.Ordinal) != true)
        {
            item.Html += $"<p style=\"color:#8a8a8a;font-size:11px\">{WebUtility.HtmlEncode(reference)}</p>";
        }

        var mapping = (await _mappings.GetAllAsync(cancellationToken)).FirstOrDefault(candidate => candidate.Enabled && string.Equals(candidate.AddressId, thread.AddressId, StringComparison.Ordinal));
        var endpoint = mapping is null ? null : await _endpoints.FindByIdAsync(thread.AddressId, cancellationToken);

        if (endpoint is null)
        {
            return TicketEmailRouteResult.NotTaken;
        }

        var isReply = string.Equals(item.Kind, TicketsConstants.EmailKinds.Reply, StringComparison.Ordinal);

        // The dispatcher threads the e-mail under the one it answers: the thread's latest.
        var latest = new OmnichannelMessage { Channel = OmnichannelConstants.Channels.Email };
        latest.Put(new EmailMessageMetadata { MessageId = thread.LastMessageId, References = [.. thread.References] });

        var result = await _dispatcher.SendAsync(new MessagingOutboundMessage
        {
            ServiceAddress = endpoint.Value,
            ContactAddress = item.To,
            Purpose = PurposeOf(item.Kind),
            ReplyTo = latest,
            // An answer replies to the requester's own subject; a notice (received, solved) keeps its own.
            Subject = isReply && !string.IsNullOrWhiteSpace(thread.Subject) ? ReplySubject(thread.Subject) : item.Subject,
            HtmlBody = item.Html,
        }, cancellationToken);

        if (result.Succeeded)
        {
            await _threads.RecordAsync(item.TicketId, endpoint.ItemId, result.ProviderMessageId, thread.Subject, outbound: true, cancellationToken);

            return TicketEmailRouteResult.Sent;
        }

        if (result.IsDeferred)
        {
            return TicketEmailRouteResult.Held(result.RetryAfterUtc.Value, result.GetErrorText());
        }

        if (string.Equals(result.ErrorCode, OmnichannelConstants.MessagingErrorCodes.RecipientRejected, StringComparison.Ordinal))
        {
            return TicketEmailRouteResult.Refused(result.GetErrorText());
        }

        _logger.LogWarning(
            "The e-mail of ticket '{TicketId}' could not be sent from its address '{AddressId}' and goes the usual way.",
            item.TicketId.SanitizeLogValue(),
            endpoint.ItemId.SanitizeLogValue());

        return TicketEmailRouteResult.NotTaken;
    }

    // An agent's reply is a person's, never held back; the acknowledgement answers whoever wrote in, and the other notices
    // are the site's own.
    private static MessagingOutboundPurpose PurposeOf(string kind)
        => kind switch
        {
            TicketsConstants.EmailKinds.Reply => MessagingOutboundPurpose.Reply,
            TicketsConstants.EmailKinds.Received => MessagingOutboundPurpose.AutoReply,
            _ => MessagingOutboundPurpose.Automation,
        };

    private static string ReplySubject(string subject)
        => subject.TrimStart().StartsWith("Re:", StringComparison.OrdinalIgnoreCase) ? subject.Trim() : $"Re: {subject.Trim()}";
}
