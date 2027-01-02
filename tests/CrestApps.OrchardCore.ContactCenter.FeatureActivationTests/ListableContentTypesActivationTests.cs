using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// A feature that adds an authorization handler brings what the handler needs. Every permission check builds all handlers, so
/// one that can't be built would stop every page of the site.
/// </summary>
public sealed class ListableContentTypesActivationTests
{
    [Theory]
    [InlineData("accounts-alone", "CrestApps.OrchardCore.Accounts")]
    [InlineData("contacts-alone", "CrestApps.OrchardCore.Omnichannel.Managements")]
    public async Task ASite_WithOnlyThatFeature_CanCheckPermissions(string id, string feature)
    {
        // Arrange
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await host.CreateTenantAsync(new ContactCenterTenantProfile { Id = id, ProviderProfile = "none", Features = [feature] });

        // Act
        var isAllowed = await host.ExecuteInTenantScopeAsync(tenant, async services => await services.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity()), AccountSearchAuthorizationHandler.SearchAccounts));

        // Assert
        Assert.False(isAllowed);
    }
}
