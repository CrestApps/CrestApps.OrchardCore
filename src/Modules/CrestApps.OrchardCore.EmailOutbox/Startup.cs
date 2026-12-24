using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.EmailOutbox;

/// <summary>
/// Registers the templated e-mail outbox. This is the only feature that calls
/// <see cref="TemplatedEmailOutboxServiceCollectionExtensions.AddTemplatedEmailOutbox(IServiceCollection)"/>:
/// Orchard Core gives each type one feature in a map the whole host shares, and a data migration may belong to only
/// one, so a second feature registering the outbox's migration takes down the tenant that starts it after the first.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddTemplatedEmailOutbox();
}
