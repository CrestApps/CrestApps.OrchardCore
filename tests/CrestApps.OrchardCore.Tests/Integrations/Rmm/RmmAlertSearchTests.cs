using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Integrations.Rmm;

/// <summary>
/// The RMM alert list searches the alerts' titles, devices, keys and severities.
/// </summary>
public sealed class RmmAlertSearchTests
{
    [Fact]
    public async Task PageAsync_FindsAlertsByTitle()
    {
        // Arrange
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        await harness.MapAsync("org-1", "acc-1");
        await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-1", ExternalDeviceId = "dev-1", ExternalOrganizationId = "org-1", Title = "Disk almost full" });
        await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-2", ExternalDeviceId = "dev-1", ExternalOrganizationId = "org-1", Title = "Backup failed" });

        // Act
        var (found, count) = await harness.InScopeAsync(services => services.GetRequiredService<RmmAlertStore>().PageAsync(null, null, 0, 10, "disk", TestContext.Current.CancellationToken));
        var (every, all) = await harness.InScopeAsync(services => services.GetRequiredService<RmmAlertStore>().PageAsync(null, null, 0, 10, " ", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(1, count);
        Assert.Equal("series-1", Assert.Single(found).AlertKey);
        Assert.Equal(2, all);
        Assert.Equal(2, every.Count);
    }
}
