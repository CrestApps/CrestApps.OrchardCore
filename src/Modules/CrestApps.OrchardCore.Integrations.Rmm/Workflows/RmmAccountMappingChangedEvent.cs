using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>Starts when an RMM account mapping is added, changed or removed.</summary>
public sealed class RmmAccountMappingChangedEvent(IStringLocalizer<RmmAccountMappingChangedEvent> stringLocalizer) : RmmEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(RmmAccountMappingChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["RMM Account Mapping Changed"];
}
