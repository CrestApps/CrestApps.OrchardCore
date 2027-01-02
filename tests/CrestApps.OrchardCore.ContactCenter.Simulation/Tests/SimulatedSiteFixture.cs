namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// One site for the tests of a class, which run one after the other.
/// </summary>
public sealed class SimulatedSiteFixture : IAsyncLifetime
{
    /// <summary>
    /// The moment a site is set up at.
    /// </summary>
    public static readonly DateTimeOffset Start = new(2027, 2, 1, 15, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Gets the site.
    /// </summary>
    public SimulatedSite Site { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
        => Site = await SimulatedSite.StartAsync(Start);

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => Site?.DisposeAsync() ?? ValueTask.CompletedTask;
}
