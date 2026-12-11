using CrestApps.OrchardCore.AI.Agent.OpenId;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agent.OpenId;

/// <summary>
/// O10: an OpenID client is saved through the module's OpenIdApplication recipe step, never with a client secret: an
/// existing confidential client keeps its secret, and a new confidential client is refused, because its secret is typed
/// on the page.
/// </summary>
public sealed class OpenIdManagementToolsTests
{
    [Fact]
    public async Task SaveOpenIdApplication_CreatesAPublicClient_ThroughTheRecipeStep()
    {
        // Arrange
        var doubles = new OpenIdToolDoubles();
        using var services = Build(doubles);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveOpenIdApplicationTool(), services, new()
        {
            ["clientId"] = "mobile-app",
            ["displayName"] = "Mobile app",
            ["flows"] = new[] { "authorizationCode", "refreshToken" },
            ["redirectUris"] = new[] { "https://app.contoso.com/callback" },
            ["requirePkce"] = true,
        });

        // Assert
        var step = Assert.Single(doubles.Steps);
        Assert.Equal("mobile-app", step["ClientId"]?.GetValue<string>());
        Assert.True(step["AllowAuthorizationCodeFlow"]?.GetValue<bool>());
        Assert.True(step["RequireProofKeyForCodeExchange"]?.GetValue<bool>());
        Assert.Null(step["ClientSecret"]);
        Assert.DoesNotContain("Nothing was saved", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveOpenIdApplication_RefusesANewConfidentialClient_AndKeepsAnExistingOnesSecret()
    {
        // Arrange
        var doubles = new OpenIdToolDoubles();
        using var services = Build(doubles);

        // Act
        var refused = await AgentToolTestContext.InvokeAsync(new SaveOpenIdApplicationTool(), services, new()
        {
            ["clientId"] = "batch-job",
            ["type"] = "confidential",
            ["flows"] = new[] { "clientCredentials" },
        });
        var changed = await AgentToolTestContext.InvokeAsync(new SaveOpenIdApplicationTool(), services, new()
        {
            ["id"] = "app-backend",
            ["displayName"] = "Backend",
        });

        // Assert
        Assert.StartsWith("Nothing was saved: a confidential client needs a client secret", refused, StringComparison.Ordinal);
        var step = Assert.Single(doubles.Steps);
        Assert.Equal("backend-service", step["ClientId"]?.GetValue<string>());
        Assert.Null(step["ClientSecret"]);
        Assert.DoesNotContain(OpenIdToolDoubles.Canary, changed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveOpenIdApplication_RefusesAnUnknownScopeOrRole_AndACallerWithoutThePermission()
    {
        // Arrange
        var doubles = new OpenIdToolDoubles();
        using var services = Build(doubles);
        using var deniedServices = Build(new OpenIdToolDoubles(), (permission, _) => permission.Name != "ManageApplications");

        // Act
        var unknown = await AgentToolTestContext.InvokeAsync(new SaveOpenIdApplicationTool(), services, new()
        {
            ["id"] = "app-portal",
            ["scopes"] = new[] { "ghost.scope" },
            ["roles"] = new[] { "Nobody" },
        });
        var denied = await AgentToolTestContext.InvokeAsync(new SaveOpenIdApplicationTool(), deniedServices, new() { ["id"] = "app-portal", ["displayName"] = "x" });

        // Assert
        Assert.StartsWith("Nothing was saved", unknown, StringComparison.Ordinal);
        Assert.Contains("ghost.scope", unknown, StringComparison.Ordinal);
        Assert.Contains("Nobody", unknown, StringComparison.Ordinal);
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, denied);
        Assert.Empty(doubles.Steps);
    }

    [Fact]
    public async Task SaveOpenIdScope_CreatesAScope_RefusesTheTenantResource_AndDeleteOpenIdScopeRemovesIt()
    {
        // Arrange
        var doubles = new OpenIdToolDoubles();
        using var services = Build(doubles);

        // Act
        var created = await AgentToolTestContext.InvokeAsync(new SaveOpenIdScopeTool(), services, new()
        {
            ["name"] = "invoices.read",
            ["displayName"] = "Read invoices",
            ["resources"] = new[] { "billing-api" },
        });
        var tenantResource = await AgentToolTestContext.InvokeAsync(new SaveOpenIdScopeTool(), services, new()
        {
            ["name"] = "invoices.write",
            ["resources"] = new[] { "oct:Default" },
        });
        var deleted = await AgentToolTestContext.InvokeAsync(new DeleteOpenIdScopeTool(), services, new() { ["name"] = "orders.read" });

        // Assert
        Assert.True(AgentToolTestContext.ReadJson(created).GetProperty("created").GetBoolean());
        Assert.Contains(doubles.Scopes, scope => scope.Name == "invoices.read");
        Assert.StartsWith("Nothing was saved: the resources can't contain oct:Default", tenantResource, StringComparison.Ordinal);
        Assert.DoesNotContain(doubles.Scopes, scope => scope.Name == "orders.read");
        Assert.Contains("\"deleted\":true", deleted, StringComparison.Ordinal);
    }

    private static ServiceProvider Build(OpenIdToolDoubles doubles, Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        doubles.AddTo(services);

        return services.BuildServiceProvider();
    }
}
