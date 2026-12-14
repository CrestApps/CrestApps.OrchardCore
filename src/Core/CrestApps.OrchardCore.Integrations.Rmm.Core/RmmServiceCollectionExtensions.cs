using CrestApps.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the core services of the RMM integration.
/// </summary>
public static class RmmCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the stores and managers of connections and account mappings, the stores of devices and alerts, the alert
    /// service and the device sync.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddRmmCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();

        services.TryAddScoped<RmmConnectionStore>();
        services.TryAddScoped<ICatalog<RmmConnection>>(provider => provider.GetRequiredService<RmmConnectionStore>());
        services.TryAddScoped<ICatalogManager<RmmConnection>>(provider => new CatalogManager<RmmConnection>(
            provider.GetRequiredService<RmmConnectionStore>(),
            provider.GetServices<ICatalogEntryHandler<RmmConnection>>(),
            provider.GetRequiredService<ILogger<CatalogManager<RmmConnection>>>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RmmConnection>, RmmConnectionHandler>());

        services.TryAddScoped<RmmAccountMappingStore>();
        services.TryAddScoped<ICatalog<RmmAccountMapping>>(provider => provider.GetRequiredService<RmmAccountMappingStore>());
        services.TryAddScoped<ICatalogManager<RmmAccountMapping>>(provider => new CatalogManager<RmmAccountMapping>(
            provider.GetRequiredService<RmmAccountMappingStore>(),
            provider.GetServices<ICatalogEntryHandler<RmmAccountMapping>>(),
            provider.GetRequiredService<ILogger<CatalogManager<RmmAccountMapping>>>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RmmAccountMapping>, RmmAccountMappingHandler>());

        services.TryAddScoped<RmmAlertStore>();
        services.TryAddScoped<ICatalog<RmmAlert>>(provider => provider.GetRequiredService<RmmAlertStore>());
        services.TryAddScoped<RmmDeviceStore>();
        services.TryAddScoped<ICatalog<RmmDevice>>(provider => provider.GetRequiredService<RmmDeviceStore>());

        services.TryAddScoped<IRmmAlertService, DefaultRmmAlertService>();
        services.TryAddScoped<IRmmSyncService, DefaultRmmSyncService>();
        services.TryAddScoped<RmmWebhookReceiver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<CrestApps.OrchardCore.Webhooks.IProviderWebhookInboxHandler, RmmWebhookInboxHandler>());

        return services;
    }
}
