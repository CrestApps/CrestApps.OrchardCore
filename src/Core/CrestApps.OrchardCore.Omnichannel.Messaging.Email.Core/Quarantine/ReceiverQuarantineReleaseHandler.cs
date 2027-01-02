using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;

/// <summary>
/// Releases the emails the inbound receiver held back: each is received again, without the sender throttle.
/// </summary>
public sealed class ReceiverQuarantineReleaseHandler : IEmailQuarantineReleaseHandler
{
    private readonly Lazy<IEmailInboundReceiver> _receiver;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReceiverQuarantineReleaseHandler"/> class.
    /// </summary>
    /// <param name="receiver">The inbound receiver, taken lazily: the receiver itself quarantines through the quarantine
    /// that holds this handler.</param>
    public ReceiverQuarantineReleaseHandler(Lazy<IEmailInboundReceiver> receiver)
    {
        _receiver = receiver;
    }

    /// <inheritdoc/>
    public string Holder => EmailQuarantineHolders.Receiver;

    /// <inheritdoc/>
    public async Task<bool> ReleaseAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default)
    {
        if (EmailQuarantinePayload.Read(item) is not { } email)
        {
            return false;
        }

        var result = await _receiver.Value.ReceiveReleasedAsync(email, item.Source, cancellationToken);

        return result.Status is EmailInboundStatus.Accepted or EmailInboundStatus.Duplicate;
    }
}
