using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Deployments.Steps;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Deployment.Services;
using OrchardCore.Recipes.Models;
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

    /// <summary>
    /// Orchard Core's recipe executor hands a step its values in another form than parsed JSON does, such as the dates of a
    /// plan. So the plan runs as it does on a site: again where it was made, and on a site that doesn't have the connection.
    /// </summary>
    [Fact]
    public async Task ADeploymentPlanWithConnections_ImportsAgain()
    {
        // Arrange
        const string key = "provider-key-0123456789";
        string[] features = ["OrchardCore.Recipes", "OrchardCore.Deployment", "CrestApps.OrchardCore.AI.ConnectionManagement", "CrestApps.OrchardCore.AI.CustomLlm", "CrestApps.OrchardCore.OpenAI"];
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, features);
        var other = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, features);

        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Connections",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "AIProviderConnections",
                ["Connections"] = new JsonArray(
                    new JsonObject { ["Source"] = "CustomLlm", ["Name"] = "agent", ["Properties"] = new JsonObject { ["Endpoint"] = "wss://203.0.113.10/agent", ["ApiKey"] = key } },
                    new JsonObject { ["Source"] = "OpenAI", ["Name"] = "models", ["Properties"] = new JsonObject { ["OpenAIConnectionMetadata"] = new JsonObject { ["Endpoint"] = "https://203.0.113.10/v1", ["ApiKey"] = key } } }),
            }),
        });
        var before = await ReadConnectionsAsync(tenant);

        // Act 1
        var recipe = await ExportConnectionsAsync(tenant);
        var exported = recipe.ToJsonString();
        var connections = FindConnections(recipe);

        foreach (var connection in connections)
        {
            connection["DisplayText"] = "Imported";
            connection["CreatedUtc"] = "2026-01-02T03:04:05Z";
        }

        await _site.Host.RunRecipeAsync(tenant.Name, recipe);

        // Assert 1: every value of the plan is there, and the key that the plan doesn't have stays.
        var after = await ReadConnectionsAsync(tenant);
        Assert.DoesNotContain(key, exported, StringComparison.Ordinal);
        Assert.Equal(["agent", "models"], after.Select(connection => connection.Name));
        Assert.All(after, connection => Assert.Equal(("Imported", new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)), (connection.DisplayText, connection.CreatedUtc)));
        Assert.Equal(before.Select(ReadKey), after.Select(ReadKey));
        Assert.All(after, connection => Assert.False(string.IsNullOrEmpty(ReadKey(connection))));

        // Act 2: OpenAI needs its key on a site that doesn't have the connection yet.
        connections.Remove(connections.Single(connection => connection["Source"].GetValue<string>() == "OpenAI"));
        await _site.Host.RunRecipeAsync(other.Name, recipe);

        // Assert 2
        var imported = Assert.Single(await ReadConnectionsAsync(other));
        Assert.Equal(("agent", "Imported"), (imported.Name, imported.DisplayText));
        Assert.Contains("203.0.113.10", JsonSerializer.Serialize(imported), StringComparison.Ordinal);
    }

    private async Task<JsonObject> ExportConnectionsAsync(TestTenant tenant)
        => await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var plan = new DeploymentPlan { Name = "Connections", DeploymentSteps = [new AIProviderConnectionDeploymentStep { IncludeAll = true }] };
            var result = new DeploymentPlanResult(new NoFiles(), new RecipeDescriptor { Name = "Connections" });

            await services.GetRequiredService<IDeploymentManager>().ExecuteDeploymentPlanAsync(plan, result);
            await result.FinalizeAsync();

            return result.Recipe;
        });

    private async Task<AIProviderConnection[]> ReadConnectionsAsync(TestTenant tenant)
        => await _site.Host.InTenantAsync(tenant.Name, async services =>
            (await services.GetRequiredService<IAIProviderConnectionStore>().GetAllAsync(TestContext.Current.CancellationToken)).OrderBy(connection => connection.Name, StringComparer.Ordinal).ToArray());

    private static JsonArray FindConnections(JsonObject recipe)
        => recipe["steps"].AsArray()
            .Single(step => step["name"].GetValue<string>() == "AIProviderConnections").AsObject()
            .Single(property => string.Equals(property.Key, "Connections", StringComparison.OrdinalIgnoreCase)).Value.AsArray();

    // The protected key, wherever the provider keeps it.
    private static string ReadKey(AIProviderConnection connection)
    {
        var properties = JsonSerializer.SerializeToNode(connection.Properties);

        return (properties["ApiKey"] ?? properties["OpenAIConnectionMetadata"]?["ApiKey"])?.GetValue<string>();
    }

    private sealed class NoFiles : IFileBuilder
    {
        public Task SetFileAsync(string subpath, Stream stream)
            => Task.CompletedTask;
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
