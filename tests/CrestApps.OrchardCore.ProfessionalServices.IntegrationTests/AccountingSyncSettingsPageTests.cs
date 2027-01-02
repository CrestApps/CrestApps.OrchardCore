using CrestApps.OrchardCore.AccountingSync;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The site settings open on a professional services tenant with Accounting Sync on. Its settings display driver needs
/// Orchard Core Secrets, which the feature didn't depend on, so with Secrets off every page under Settings answered 500:
/// the site's display drivers are built together.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class AccountingSyncSettingsPageTests
{
    private readonly ProfessionalServicesTestHost _host;

    public AccountingSyncSettingsPageTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task SettingsPages_OpenWithAccountingSyncOn()
    {
        // Arrange: Accounting Sync on top of the Professional Services recipe, which doesn't ask the administrator for a second factor.
        var tenant = await _host.CreateTenantAsync(AccountingSyncConstants.Features.AccountingSync);

        // Act
        var failures = await ProfessionalServicesAdminPages.FindFailuresAsync(_host, tenant, "Admin/Settings/general", "Admin/Settings/" + AccountingSyncConstants.SettingsGroupId);

        // Assert
        Assert.Empty(failures);
    }
}
