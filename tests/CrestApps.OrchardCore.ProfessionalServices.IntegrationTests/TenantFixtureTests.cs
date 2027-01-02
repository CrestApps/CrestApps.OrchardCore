using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The test host itself: a tenant comes up with the features a test asks for, on the database the run chose.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class TenantFixtureTests
{
    private readonly ProfessionalServicesTestHost _host;

    public TenantFixtureTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task TenantFixture_CreatesTenantWithFeatures()
    {
        // Act
        var tenant = await _host.CreateTenantAsync(TicketsConstants.Features.Tickets);

        // Assert
        var settings = _host.GetSettings(tenant.Name);

        Assert.NotNull(settings);
        Assert.Equal(TenantState.Running, settings.State);
        Assert.Equal(TestDatabase.Provider, settings["DatabaseProvider"]);

        var enabled = await _host.InTenantAsync(tenant, async services =>
            (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync())
                .Select(feature => feature.Id)
                .ToList());

        Assert.Contains(TicketsConstants.Features.Tickets, enabled);
    }

    [Fact]
    public async Task SqlServer_SkipsWithoutConnection()
    {
        // Without a connection string the tenants run on SQLite, and a SQL Server-only test such as this one is skipped
        // rather than failed, so the project passes on a machine without SQL Server.
        if (!TestDatabase.IsSqlServer)
        {
            Assert.Skip($"Set {TestDatabase.SqlServerConnectionVariable} to run the tenants on SQL Server.");
        }

        // With one the tenants run on SQL Server, each with its own table prefix in the run's database.
        var tenant = await _host.CreateTenantAsync();
        var settings = _host.GetSettings(tenant.Name);

        Assert.Equal(DatabaseProviderValue.SqlConnection, settings["DatabaseProvider"]);
        Assert.Equal(tenant.Name, settings["TablePrefix"]);
    }
}
