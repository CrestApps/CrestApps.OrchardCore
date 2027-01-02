namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// One site that reaches the carrier through the real Telnyx adapter.
/// </summary>
public sealed class TelnyxSiteFixture : IAsyncLifetime
{
    /// <summary>
    /// Gets the site.
    /// </summary>
    public SimulatedSite Site { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
        => Site = await SimulatedSite.StartAsync(SimulatedSiteFixture.Start, new TelnyxFace());

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => Site?.DisposeAsync() ?? ValueTask.CompletedTask;
}
