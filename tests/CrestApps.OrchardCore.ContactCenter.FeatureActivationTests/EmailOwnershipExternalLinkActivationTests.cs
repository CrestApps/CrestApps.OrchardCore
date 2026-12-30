using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// On a real tenant with external sign-ins, Orchard Core's form that links an external login to an existing account asks the
/// login policies first, so a password held until the owner confirms the address can't sign in through it.
/// </summary>
public sealed class EmailOwnershipExternalLinkActivationTests
{
    [Fact]
    public async Task TheLinkExternalLoginAction_AsksTheLoginPolicies()
    {
        // Arrange
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await host.CreateTenantAsync(new ContactCenterTenantProfile
        {
            Id = "email-ownership-external-link",
            ProviderProfile = "none",

            // They bring in the hold ("Confirm email ownership") and the external sign-in pages, which are only on through others.
            Features = [UsersConstants.Feature.EmailCodeSignIn, OrchardCoreFeatureIds.GitHubAuthentication],
        });

        // Act
        var filtered = await host.ExecuteInTenantScopeAsync(tenant, services =>
        {
            var actions = services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
                .OfType<ControllerActionDescriptor>()
                .Where(action => action.FilterDescriptors.Any(descriptor => descriptor.Filter is TypeFilterAttribute filter && filter.ImplementationType == typeof(LinkExternalLoginPolicyFilter)))
                .Select(action => $"{action.ControllerTypeInfo.FullName}.{action.ActionName}")
                .ToArray();

            Assert.NotNull(ActivatorUtilities.CreateInstance<LinkExternalLoginPolicyFilter>(services));

            return Task.FromResult(actions);
        });

        // Assert
        Assert.Equal(["OrchardCore.Users.Controllers.ExternalAuthenticationsController.LinkExternalLogin"], filtered);
    }
}
