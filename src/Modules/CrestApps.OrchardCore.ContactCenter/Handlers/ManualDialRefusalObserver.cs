using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.Telephony;

namespace CrestApps.OrchardCore.ContactCenter.Handlers;

/// <summary>
/// Records a number somebody dialed on the soft phone that the outbound rules refused, for the event log and workflows.
/// </summary>
public sealed class ManualDialRefusalObserver : IOutboundRefusalObserver
{
    private readonly IContactCenterEventPublisher _publisher;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManualDialRefusalObserver"/> class.
    /// </summary>
    /// <param name="publisher">Publishes the event.</param>
    public ManualDialRefusalObserver(IContactCenterEventPublisher publisher)
    {
        _publisher = publisher;
    }

    /// <inheritdoc/>
    public async Task RefusedAsync(OutboundContactRequest request, OutboundDecision decision, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(decision);

        if (!string.Equals(request.SourceKey, TelephonyOutboundSources.SoftPhone, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var suppressionEvent = new InteractionEvent
        {
            EventType = ContactCenterConstants.Events.ManualDialSuppressed,
            AggregateType = ContactCenterConstants.AggregateTypes.ManualCall,
            SourceComponent = ContactCenterConstants.Components.Dialer,
        };

        suppressionEvent.SetData(new ManualDialSuppressionEventData
        {
            Reason = DialerSuppressionReasons.FromCode(decision.ReasonCode),
            Description = decision.ReasonCode,
            Destination = request.Destination.HasValue ? request.Destination.Value : null,
        });

        await _publisher.PublishAsync(suppressionEvent, cancellationToken);
    }
}
