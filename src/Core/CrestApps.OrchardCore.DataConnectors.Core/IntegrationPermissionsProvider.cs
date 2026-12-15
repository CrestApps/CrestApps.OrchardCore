using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.DataConnectors;

/// <summary>
/// Provides <see cref="IntegrationPermissions.ManageIntegrations"/>, the permission every integration connector shares,
/// once however many connectors are enabled. A connector registers it with
/// <see cref="IntegrationPermissionsServiceCollectionExtensions.AddIntegrationPermissions"/> and leaves it out of its own
/// provider: Orchard Core logs an error for a permission two providers return.
/// </summary>
public sealed class IntegrationPermissionsProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _permissions = [IntegrationPermissions.ManageIntegrations];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_permissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = _permissions,
            },
        ];
}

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
