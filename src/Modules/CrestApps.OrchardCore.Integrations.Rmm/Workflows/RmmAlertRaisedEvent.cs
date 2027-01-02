using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>Starts when an RMM alert opens a ticket.</summary>
public sealed class RmmAlertRaisedEvent(IStringLocalizer<RmmAlertRaisedEvent> stringLocalizer) : RmmEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(RmmAlertRaisedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["RMM Alert Raised"];
}
