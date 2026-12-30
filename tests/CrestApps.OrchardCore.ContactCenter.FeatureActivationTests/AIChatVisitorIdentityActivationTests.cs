using CrestApps.Core.AI.Chat.Security;
using CrestApps.Core.AI.Security;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// An anonymous chat visitor is told from the others on a real tenant, whichever of the two chat features are on.
/// </summary>
/// <remarks>
/// With AI Chat alone the tenant handed out the resolver that knows no visitor, so an anonymous conversation was lost at
/// its next message and the limits per visitor and address had no key. Chat Interactions registers the right one, which
/// hid it on tenants with both.
/// </remarks>
public sealed class AIChatVisitorIdentityActivationTests
{
    private const string AIChat = "CrestApps.OrchardCore.AI.Chat";
    private const string ChatInteractions = "CrestApps.OrchardCore.AI.Chat.Interactions";

    [Theory]
    [InlineData("ai-chat-alone", AIChat)]
    [InlineData("ai-chat-and-interactions", AIChat, ChatInteractions)]
    public async Task ATenantWithAIChat_IdentifiesAnonymousVisitors(string id, params string[] features)
    {
        // Arrange
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await host.CreateTenantAsync(new ContactCenterTenantProfile
        {
            Id = id,
            ProviderProfile = "none",
            Features = features,
        });

        // Act
        var resolver = await host.ExecuteInTenantScopeAsync(tenant, services =>
            Task.FromResult(services.GetRequiredService<IAIVisitorIdentityResolver>().GetType()));

        // Assert
        Assert.Equal(typeof(DefaultAIVisitorIdentityResolver), resolver);
    }
}
