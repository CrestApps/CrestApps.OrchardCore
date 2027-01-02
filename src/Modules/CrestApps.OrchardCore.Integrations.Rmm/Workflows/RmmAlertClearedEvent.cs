using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>Starts when an RMM alert clears.</summary>
public sealed class RmmAlertClearedEvent(IStringLocalizer<RmmAlertClearedEvent> stringLocalizer) : RmmEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(RmmAlertClearedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["RMM Alert Cleared"];
}
