using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// The result of a device sync.
/// </summary>
/// <param name="Devices">The devices the tool listed.</param>
/// <param name="Unmapped">How many belong to organizations nobody mapped.</param>
/// <param name="Error">Why the sync failed, or <see langword="null"/>.</param>
public sealed record RmmSyncResult(IReadOnlyList<RmmDevice> Devices, int Unmapped, string Error = null)
{
    /// <summary>Gets whether the sync succeeded.</summary>
    public bool Succeeded => Error is null;
}
