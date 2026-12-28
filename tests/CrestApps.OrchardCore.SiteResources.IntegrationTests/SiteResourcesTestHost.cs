using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// One real Orchard Core host for the Site Resources suite (<see cref="OrchardTestHost"/>). Each test sets up a tenant of
/// its own with the features it is about. The Default tenant has Site Resources Core on from its configuration, because
/// Orchard Core turns a feature that is enabled by dependency only on with a feature that needs it, never by itself.
/// </summary>
public sealed class SiteResourcesTestHost : IAsyncLifetime
{
    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        var options = new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(SiteResourcesTestHost).Assembly,
            Name = "site-resources",
            RunBackgroundTasks = false,
        };

        options.Configuration["OrchardCore:Default:Features:0"] = SiteResourcesConstants.Features.Core;

        Host = await OrchardTestHost.StartAsync(options);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }
    }
}
