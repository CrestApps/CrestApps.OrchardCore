namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// How the application reaches the simulated carrier.
/// </summary>
public enum CarrierKind
{
    /// <summary>
    /// Through the contracts of a provider, with no adapter.
    /// </summary>
    Contracts,

    /// <summary>
    /// Through the Telnyx adapter, its API and its webhooks.
    /// </summary>
    Telnyx,
}
