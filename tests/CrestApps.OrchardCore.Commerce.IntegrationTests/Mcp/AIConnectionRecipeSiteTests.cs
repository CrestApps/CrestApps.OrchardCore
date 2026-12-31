using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Connections;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// What a recipe leaves on a real site when it sets the key of the MCP server or of an AI provider connection: the site
/// keeps neither in clear text, and uses the settings at once.
/// </summary>
[Collection(McpSiteCollection.Name)]
public sealed class AIConnectionRecipeSiteTests
{
    private const string ServerFeature = "CrestApps.OrchardCore.AI.Mcp.Server";

    private readonly McpSiteFixture _site;

    public AIConnectionRecipeSiteTests(McpSiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARecipeThatSetsTheKeyOfTheMcpServer_KeepsOnlyItsHash(bool turnsTheServerOn)
    {
        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, turnsTheServerOn ? ["OrchardCore.Recipes"] : ["OrchardCore.Recipes", ServerFeature]);
        var steps = new JsonArray(CreateServerSettings("ApiKey"));

        if (turnsTheServerOn)
        {
            steps.Insert(0, new JsonObject { ["name"] = "feature", ["enable"] = new JsonArray(ServerFeature) });
        }

        // Act
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Server", ["steps"] = steps });

        // Assert
        var settings = await _site.Host.InTenantAsync(tenant.Name, async services =>
            (await services.GetRequiredService<ISiteService>().LoadSiteSettingsAsync()).Properties["McpServerSettings"].ToJsonString());
        Assert.DoesNotContain(McpSiteFixture.ApiKey, settings, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(JsonNode.Parse(settings)["ApiKeyHash"]?.GetValue<string>()));
        Assert.Equal(HttpStatusCode.OK, await CallAsync(tenant));
    }

    [Fact]
    public async Task ARecipeThatChangesHowClientsSignIn_IsUsedAtOnce()
    {
        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, "OrchardCore.Recipes", ServerFeature);

        // Act
        var before = await CallAsync(tenant);
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Key", ["steps"] = new JsonArray(CreateServerSettings("ApiKey")) });
        var withTheKey = await CallAsync(tenant);
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "OpenId", ["steps"] = new JsonArray(CreateServerSettings("OpenId")) });
        var after = await CallAsync(tenant);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, before);
        Assert.Equal(HttpStatusCode.OK, withTheKey);
        Assert.Equal(HttpStatusCode.Unauthorized, after);
    }

    [Fact]
    public async Task ARecipeThatAddsACustomLlmConnection_StoresItsKeyProtected()
    {
        // Arrange
        const string key = "agent-key-0123456789";
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, "OrchardCore.Recipes", "CrestApps.OrchardCore.AI.ConnectionManagement", "CrestApps.OrchardCore.AI.CustomLlm");

        // Act
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Connection",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "AIProviderConnections",
                ["Connections"] = new JsonArray(new JsonObject
                {
                    ["Source"] = "CustomLlm",
                    ["Name"] = "agent",
                    // An address of the documentation range, which needs no name server.
                    ["Properties"] = new JsonObject { ["Endpoint"] = "wss://203.0.113.10/agent", ["ApiKey"] = key },
                }),
            }),
        });

        // Assert
        var stored = await _site.Host.InTenantAsync(tenant.Name, async services =>
            JsonSerializer.Serialize(await services.GetRequiredService<IAIProviderConnectionStore>().GetAllAsync(TestContext.Current.CancellationToken)));
        Assert.Contains("203.0.113.10", stored, StringComparison.Ordinal);
        Assert.Contains("ApiKey", stored, StringComparison.Ordinal);
        Assert.DoesNotContain(key, stored, StringComparison.Ordinal);

        // The client its socket opens through.
        Assert.NotNull(await _site.Host.InTenantAsync(tenant.Name, services =>
            Task.FromResult(services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler("CrestApps.CustomLlm"))));
    }

    private static JsonObject CreateServerSettings(string authenticationType)
        => new()
        {
            ["name"] = "settings",
            ["McpServerSettings"] = new JsonObject
            {
                ["AuthenticationType"] = authenticationType,
                ["ApiKey"] = McpSiteFixture.ApiKey,
            },
        };

    // Says hello to the MCP server with the key, as a client does first.
    private static async Task<HttpStatusCode> CallAsync(TestTenant tenant)
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(tenant.BaseAddress, "mcp"))
        {
            Content = JsonContent.Create(new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = 1,
                ["method"] = "initialize",
                ["params"] = new JsonObject
                {
                    ["protocolVersion"] = "2025-06-18",
                    ["capabilities"] = new JsonObject(),
                    ["clientInfo"] = new JsonObject { ["name"] = "test", ["version"] = "1" },
                },
            }),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        request.Headers.Authorization = new("Bearer", McpSiteFixture.ApiKey);

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }
}
