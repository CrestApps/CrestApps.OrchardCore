using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>Starts when an RMM connection is added, changed or removed.</summary>
public sealed class RmmConnectionChangedEvent(IStringLocalizer<RmmConnectionChangedEvent> stringLocalizer) : RmmEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(RmmConnectionChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["RMM Connection Changed"];
}
