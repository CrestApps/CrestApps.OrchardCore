using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.AzureAIInference;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.AI.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Providers.CustomLlm;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Modules.AI.Api;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// The API key of an AI provider connection is stored protected, is sent to the connection's server in clear text, and
/// never goes into a deployment plan.
/// </summary>
public sealed class AIConnectionKeyTests
{
    private const string Key = "agent-key-0123456789";

    [Theory]
    [InlineData("ApiKey", "\"agent-key-0123456789\"", Key)]
    [InlineData("apikey", "\"agent-key-0123456789\"", Key)]
    [InlineData("ApiKey", "9876543210", "9876543210")]
    public async Task TheKeyOfACustomLlmConnection_IsStoredProtected_AndSentToItsServer(string name, string value, string expected)
    {
        // Arrange
        using var server = new CustomLlmServer();
        await using var site = new AIConnectionSite(allowPrivateNetwork: true);

        // Act
        var errors = await site.ImportAsync(CreateEntry(server.Address, name, JsonNode.Parse(value)));
        var stored = site.Connections.Entries[0] = AIConnectionSite.ReadAgain(Assert.Single(site.Connections.Entries));
        var answer = await site.AskAsync(stored);

        // Assert
        Assert.Empty(errors);
        Assert.DoesNotContain(expected, JsonSerializer.Serialize(stored), StringComparison.Ordinal);
        Assert.Equal(expected, site.Protection.UnprotectSetting(AIConstants.ConnectionProtectorName, stored.Properties["ApiKey"].ToString()));
        Assert.Equal("Hello.", answer);
        Assert.Equal($"Bearer {expected}", Assert.Single(server.Authorizations));
    }

    /// <summary>
    /// Verifies that a key given in clear text to a stored connection works, and is protected with the next update.
    /// </summary>
    [Fact]
    public async Task AKeyInClearText_Works_AndIsProtectedWithTheNextUpdate()
    {
        // Arrange
        using var server = new CustomLlmServer();
        await using var site = new AIConnectionSite(allowPrivateNetwork: true);
        var stored = StoreClearText(site, server.Address);

        // Act
        await site.AskAsync(stored);
        await site.ImportAsync(new JsonObject { ["ItemId"] = AIConnectionSite.ConnectionId, ["Source"] = CustomLlmClientMarker.Name, ["DisplayText"] = "Renamed" });
        await site.AskAsync(stored);

        // Assert
        Assert.Equal("Renamed", stored.DisplayText);
        Assert.DoesNotContain(Key, JsonSerializer.Serialize(stored), StringComparison.Ordinal);
        Assert.Equal([$"Bearer {Key}", $"Bearer {Key}"], server.Authorizations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUpdateToAnotherServer_WithoutAKey_LeavesTheConnectionWithoutOne(bool isProtected)
    {
        // Arrange
        await using var site = new AIConnectionSite(allowPrivateNetwork: true);
        var stored = StoreClearText(site, "wss://llm.example.com/agent");

        if (isProtected)
        {
            stored.Properties["ApiKey"] = site.Protection.ProtectSetting(AIConstants.ConnectionProtectorName, Key);
        }

        // Act
        var errors = await site.ImportAsync(new JsonObject
        {
            ["ItemId"] = AIConnectionSite.ConnectionId,
            ["Source"] = CustomLlmClientMarker.Name,
            ["Properties"] = new JsonObject { ["Endpoint"] = "wss://other.example.com/agent" },
        });

        // Assert
        Assert.Empty(errors);
        Assert.Equal("wss://other.example.com/agent", stored.Properties["Endpoint"].ToString());
        Assert.Equal(string.Empty, stored.Properties["ApiKey"].ToString());
    }

    /// <summary>
    /// Verifies that a key the site can no longer read, such as after its key ring was lost, isn't sent as it is stored.
    /// </summary>
    [Fact]
    public async Task AStoredKeyThatCannotBeRead_IsNotSent()
    {
        // Arrange
        using var server = new CustomLlmServer();
        await using var site = new AIConnectionSite(allowPrivateNetwork: true);
        var stored = StoreClearText(site, server.Address);
        stored.Properties["ApiKey"] = new EphemeralDataProtectionProvider().ProtectSetting(AIConstants.ConnectionProtectorName, Key);

        // Act
        await site.AskAsync(stored);

        // Assert
        Assert.Equal(string.Empty, Assert.Single(server.Authorizations));
    }

    [Theory]
    [InlineData(CustomLlmClientMarker.Name, Key)]
    [InlineData(OpenAIConstants.ClientName, Key)]
    [InlineData(AzureOpenAIConstants.ClientName, Key)]
    [InlineData(AzureAIInferenceConstants.ClientName, Key)]
    [InlineData(CustomLlmClientMarker.Name, "9876543210")]
    [InlineData(OpenAIConstants.ClientName, "9876543210")]
    public async Task ADeploymentPlan_LeavesOutTheKeyOfAConfiguredConnection(string source, string key)
    {
        // Arrange
        await using var site = new AIConnectionSite();
        site.Connections.Entries.Add(await ReadConfiguredConnectionAsync(source, key));

        // Act
        var plan = await site.ExportAsync();

        // Assert
        var properties = plan["connections"][0]["Properties"].AsObject();
        Assert.Equal(AIConnectionSite.Address, properties["Endpoint"].GetValue<string>());
        Assert.False(properties.ContainsKey("ApiKey"));
        Assert.DoesNotContain(key, plan.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeploymentPlan_LeavesOutTheKeyOfAStoredConnection_AndImportsAgain()
    {
        // Arrange
        await using var site = new AIConnectionSite(allowPrivateNetwork: true);
        var stored = StoreClearText(site, "wss://llm.example.com/agent");

        // Act
        var plan = await site.ExportAsync();
        var errors = await site.ImportAsync(plan["connections"][0].DeepClone());

        // Assert
        Assert.DoesNotContain(Key, plan.ToJsonString(), StringComparison.Ordinal);
        Assert.Empty(errors);
        Assert.Equal(Key, site.Protection.UnprotectSetting(AIConstants.ConnectionProtectorName, stored.Properties["ApiKey"].ToString()));
    }

    [Fact]
    public async Task AClientKeptPastItsScope_StillAnswers()
    {
        // Arrange
        using var server = new CustomLlmServer();
        await using var site = new AIConnectionSite(allowPrivateNetwork: true);
        var stored = StoreClearText(site, server.Address);

        // Act
        var answer = await site.AskAsync(stored, afterItsScope: true);

        // Assert
        Assert.Equal("Hello.", answer);
    }

    private static AIProviderConnection StoreClearText(AIConnectionSite site, string address)
    {
        var connection = AIConnectionSite.ReadAgain(new AIProviderConnection
        {
            ItemId = AIConnectionSite.ConnectionId,
            Name = "agent",
            Source = CustomLlmClientMarker.Name,
            Properties = new Dictionary<string, object> { ["Endpoint"] = address, ["ApiKey"] = Key },
        });

        site.Connections.Entries.Add(connection);

        return connection;
    }

    private static JsonObject CreateEntry(string address, string keyName, JsonNode key)
        => new()
        {
            ["Source"] = CustomLlmClientMarker.Name,
            ["Name"] = "agent",
            ["Properties"] = new JsonObject { ["Endpoint"] = address, [keyName] = key },
        };

    // As the package reads it from the site's configuration.
    private static async Task<AIProviderConnection> ReadConfiguredConnectionAsync(string source, string key)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["CrestApps:AI:Connections:0:Name"] = "main",
                ["CrestApps:AI:Connections:0:ClientName"] = source,
                ["CrestApps:AI:Connections:0:Endpoint"] = AIConnectionSite.Address,
                ["CrestApps:AI:Connections:0:ApiKey"] = key,
            })
            .Build();
        var configured = new ConfigurationAIProviderConnectionSource(configuration, TimeProvider.System, Options.Create(new AIProviderConnectionCatalogOptions()), NullLogger<ConfigurationAIProviderConnectionSource>.Instance);

        return Assert.Single(await configured.GetEntriesAsync([], TestContext.Current.CancellationToken));
    }
}
