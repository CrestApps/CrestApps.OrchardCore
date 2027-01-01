using CrestApps.OrchardCore.Checkout.Handlers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// A tenant sells subscriptions without Orchard Core's Roles feature: signing up asks which roles a purchase may give,
/// and what answers that must be there, or no checkout of the tenant starts.
/// </summary>
public sealed class SubscriptionsWithoutRolesActivationTests
{
    private const string RolesFeature = "OrchardCore.Roles";
    private const string SubscriptionsFeature = "CrestApps.OrchardCore.Subscriptions";

    [Fact]
    public async Task ATenantWithSubscriptions_AndNoRolesFeature_CanStartACheckout()
    {
        // Arrange
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await host.CreateTenantAsync(new ContactCenterTenantProfile
        {
            Id = "subscriptions-without-roles",
            ProviderProfile = "none",
            Features = [SubscriptionsFeature],
        });

        await host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IShellFeaturesManager>();
            var roles = (await manager.GetEnabledFeaturesAsync()).Where(feature => feature.Id == RolesFeature);

            // The setup recipe turns Roles on, and what needs it goes with it.
            return (await manager.DisableFeaturesAsync(roles, force: true)).Count();
        });

        // Act
        var features = await host.ExecuteInTenantScopeAsync(tenant, async services =>
            (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToArray());
        var handlers = await host.ExecuteInTenantScopeAsync(tenant, services =>
            Task.FromResult(services.GetServices<ICheckoutHandler>().Select(handler => handler.GetType().Name).ToArray()));

        // Assert
        Assert.DoesNotContain(RolesFeature, features);
        Assert.Contains(SubscriptionsFeature, features);
        Assert.Contains("SubscriptionPlanCheckoutHandler", handlers);
        Assert.Contains("UserRegistrationCheckoutHandler", handlers);
    }
}
