using System.Net;
using CrestApps.OrchardCore.AccountingSync;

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
        // Arrange: Accounting Sync on top of the Psa recipe; the pages are asked for with a password-only cookie of the
        // administrator, whom the recipe does not ask for a second factor.
        var tenant = await _host.CreateTenantAsync(AccountingSyncConstants.Features.AccountingSync);

        // Act
        var general = await PsaAdminPages.GetAsync(_host, tenant, "Admin/Settings/general");
        var accounting = await PsaAdminPages.GetAsync(_host, tenant, "Admin/Settings/" + AccountingSyncConstants.SettingsGroupId);

        // Assert
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (general, accounting));
    }
}
