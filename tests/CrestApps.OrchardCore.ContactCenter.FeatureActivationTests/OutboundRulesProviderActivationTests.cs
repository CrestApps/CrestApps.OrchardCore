using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// The calling rules ask the phone provider which numbers a site owns, and the provider asks the calling rules before it
/// dials. Each has to be created without the other, or the first call of a site never ends.
/// </summary>
public sealed class OutboundRulesProviderActivationTests
{
    [Theory]
    [InlineData("telnyx", "CrestApps.OrchardCore.Telnyx", "CrestApps.OrchardCore.ContactCenter.Dialer")]
    [InlineData("asterisk", "CrestApps.OrchardCore.Asterisk", "CrestApps.OrchardCore.ContactCenter.Dialer")]
    public async Task TheRulesAndTheProvider_CanBothBeCreated(string provider, params string[] features)
    {
        // Arrange
        var profile = new ContactCenterTenantProfile
        {
            Id = $"outbound-rules-{provider}",
            ProviderProfile = "none",
            Features = features,
        };
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await host.CreateTenantAsync(profile);

        // Act
        var created = host.ExecuteInTenantScopeAsync(tenant, services => Task.Run(() =>
        {
            _ = services.GetRequiredService<IOutboundRulesGate>();
            _ = services.GetRequiredService<OutboundLegs>();

            return services.GetServices<IContactCenterVoiceProvider>().Select(voice => voice.TechnicalName).ToArray();
        }));
        var first = await Task.WhenAny(created, Task.Delay(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken));

        // Assert
        Assert.Same(created, first);
        Assert.Contains(await created, name => string.Equals(name, provider, StringComparison.OrdinalIgnoreCase));
    }
}
