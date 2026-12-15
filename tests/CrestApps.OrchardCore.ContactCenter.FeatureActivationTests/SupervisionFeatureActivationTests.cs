using System.Net;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// The supervisor dashboard stands on its own: it does not need an AI feature. Its live AI calls endpoints read AI
/// profiles and conversations, so they are mapped only while the AI feature is on. Mapping them unconditionally made the
/// tenant refuse to build its endpoints, and every request to it answered 500, on a site without AI.
/// </summary>
public sealed class SupervisionFeatureActivationTests
{
    private const string DashboardPath = "Admin/contact-center/dashboard";
    private const string AICallsPath = "Admin/contact-center/dashboard/ai-calls";

    [Fact]
    public async Task FreshTenant_SupervisionWithoutAI_ServesRequestsAndTheDashboard()
    {
        // Arrange
        var profile = new ContactCenterTenantProfile
        {
            Id = "supervision-without-ai",
            ProviderProfile = "none",
            Features =
            [
                ContactCenterConstants.Feature.Supervision,
            ],
        };
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await host.CreateTenantAsync(profile);
        using var client = CreateClient(host);
        var prefix = tenant.Settings.RequestUrlPrefix;

        // Act
        var home = await client.GetAsync($"{prefix}/", TestContext.Current.CancellationToken);
        var dashboard = await client.GetAsync($"{prefix}/{DashboardPath}", TestContext.Current.CancellationToken);
        var aiCalls = await client.GetAsync($"{prefix}/{AICallsPath}", TestContext.Current.CancellationToken);

        // Assert
        // A signed-out visitor is sent to sign in, never to an error page.
        Assert.True((int)home.StatusCode < 500, $"The tenant answered {(int)home.StatusCode} at its home page.");
        Assert.True((int)dashboard.StatusCode < 500, $"The tenant answered {(int)dashboard.StatusCode} at the supervisor dashboard.");
        Assert.True((int)aiCalls.StatusCode < 500, $"The tenant answered {(int)aiCalls.StatusCode} at the live AI calls address.");
    }

    [Fact]
    public async Task FreshTenant_SupervisionWithAI_MapsTheLiveAICallsEndpoints()
    {
        // Arrange
        var profile = new ContactCenterTenantProfile
        {
            Id = "supervision-with-ai",
            ProviderProfile = "none",
            Features =
            [
                ContactCenterConstants.Feature.Supervision,
                AIFeatureIds.Area,
            ],
        };
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await host.CreateTenantAsync(profile);
        using var client = CreateClient(host);
        var prefix = tenant.Settings.RequestUrlPrefix;

        // Act
        var dashboard = await client.GetAsync($"{prefix}/{DashboardPath}", TestContext.Current.CancellationToken);
        var aiCalls = await client.GetAsync($"{prefix}/{AICallsPath}", TestContext.Current.CancellationToken);

        // Assert
        Assert.True((int)dashboard.StatusCode < 500, $"The tenant answered {(int)dashboard.StatusCode} at the supervisor dashboard.");
        Assert.True((int)aiCalls.StatusCode < 500, $"The tenant answered {(int)aiCalls.StatusCode} at the live AI calls address.");
    }

    private static HttpClient CreateClient(ContactCenterFeatureActivationHost host)
    {
        // A redirect to the sign-in page is the answer under test, so it is not followed.
        var handler = new HttpClientHandler { AllowAutoRedirect = false };

        return new HttpClient(handler) { BaseAddress = host.BaseAddress };
    }
}
