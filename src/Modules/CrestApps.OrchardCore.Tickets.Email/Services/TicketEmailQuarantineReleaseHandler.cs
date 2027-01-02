using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using YesSql;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Releases the automatic e-mails the service desk quarantined: the e-mail, kept by the channel, is taken in again as if a
/// person had written it, so it opens or joins its ticket.
/// </summary>
public sealed class TicketEmailQuarantineReleaseHandler : IEmailQuarantineReleaseHandler
{
    private readonly ISession _session;
    private readonly Lazy<TicketEmailIntake> _intake;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailQuarantineReleaseHandler"/> class.
    /// </summary>
    /// <param name="session">The YesSql session the e-mail is read with.</param>
    /// <param name="intake">The ticket email intake, resolved when used.</param>
    public TicketEmailQuarantineReleaseHandler(ISession session, Lazy<TicketEmailIntake> intake)
    {
        _session = session;
        _intake = intake;
    }

    /// <inheritdoc/>
    public string Holder => TicketsEmailConstants.QuarantineHolder;

    /// <inheritdoc/>
    public async Task<bool> ReleaseAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (string.IsNullOrEmpty(item.MessageId))
        {
            return false;
        }

        var messageId = item.MessageId;
        var serviceAddress = item.ServiceAddress;
        var message = await _session.Query<OmnichannelMessage, OmnichannelMessageIndex>(
                index => index.ProviderMessageId == messageId && index.ServiceAddress == serviceAddress && index.Channel == EmailChannelConstants.ChannelName && index.IsInbound,
                collection: OmnichannelConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return message is not null
            && await _intake.Value.ReceiveAsync(message, released: true, cancellationToken);
    }
}
