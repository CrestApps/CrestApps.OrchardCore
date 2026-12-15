using System.Net;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The site settings open on a PSA tenant with Accounting Sync on (WP16-T10). Its settings display driver needs
/// Orchard Core Secrets, which the feature didn't depend on, so with Secrets off every page under Settings answered 500:
/// the site's display drivers are built together.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class AccountingSyncSettingsPageTests
{
    private readonly PsaTestHost _host;

    public AccountingSyncSettingsPageTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task SettingsPages_OpenWithAccountingSyncOn()
    {
        // Arrange: Accounting Sync on top of the Psa recipe; the pages are asked for with a password-only cookie.
        var tenant = await _host.CreateTenantAsync(AccountingSyncConstants.Features.AccountingSync);

        await _host.InTenantAsync(tenant, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            var sessionPolicy = (await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == UsersConstants.Feature.SessionPolicy).ToList();

            if (sessionPolicy.Count > 0)
            {
                await features.DisableFeaturesAsync(sessionPolicy, force: true);
            }
        });

        // Act
        var general = await PsaAdminPages.GetAsync(_host, tenant, "Admin/Settings/general");
        var accounting = await PsaAdminPages.GetAsync(_host, tenant, "Admin/Settings/" + AccountingSyncConstants.SettingsGroupId);

        // Assert
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (general, accounting));
    }
}
