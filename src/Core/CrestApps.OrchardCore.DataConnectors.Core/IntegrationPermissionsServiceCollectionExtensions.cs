using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.DataConnectors;

/// <summary>
/// Registers the shared integration permission.
/// </summary>
public static class IntegrationPermissionsServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IntegrationPermissionsProvider"/> once, however many integration features call it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddIntegrationPermissions(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPermissionProvider, IntegrationPermissionsProvider>());

        return services;
    }
}
