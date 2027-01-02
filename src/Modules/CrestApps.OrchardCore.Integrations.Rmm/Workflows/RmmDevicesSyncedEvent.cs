using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>Starts when a connection's devices were synced.</summary>
public sealed class RmmDevicesSyncedEvent(IStringLocalizer<RmmDevicesSyncedEvent> stringLocalizer) : RmmEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(RmmDevicesSyncedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["RMM Devices Synced"];
}
