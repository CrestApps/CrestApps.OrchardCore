using CrestApps.OrchardCore.DataConnectors;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The integration permission is defined once on a professional services tenant, where both the accounting sync and the RMM integration
/// are on. Before, both features returned it from their own provider and Orchard Core logged an error that
/// the permission was registered twice.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class IntegrationPermissionsTests
{
    private readonly ProfessionalServicesTestHost _host;

    public IntegrationPermissionsTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task ManageIntegrations_ProvidedOnce()
    {
        // Arrange: the Professional Services recipe turns on the accounting sync and the RMM integration.
        var tenant = await _host.CreateTenantAsync();

        // Act
        var providers = await _host.InTenantAsync(tenant, async services =>
        {
            var names = new List<string>();

            foreach (var provider in services.GetServices<IPermissionProvider>())
            {
                if ((await provider.GetPermissionsAsync()).Any(permission => permission.Name == IntegrationPermissions.ManageIntegrations.Name))
                {
                    names.Add(provider.GetType().Name);
                }
            }

            return names;
        });

        // Assert
        Assert.Equal([nameof(IntegrationPermissionsProvider)], providers);
    }
}
