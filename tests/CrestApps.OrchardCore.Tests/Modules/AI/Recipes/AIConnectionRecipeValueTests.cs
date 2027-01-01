using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.AzureAIInference;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Providers.CustomLlm;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// A recipe saves an AI provider connection as a whole or not at all: one with a value that can't be read, such as a
/// number in the place of text, is reported and changes nothing.
/// </summary>
public sealed class AIConnectionRecipeValueTests
{
    private const string OtherServer = "https://other.example.net/v1";

    // The name of the provider's settings is written as SETTINGS.
    private static readonly string[] _unreadable =
    [
        $$"""{ "ApiKey": 12345, "Properties": { "SETTINGS": { "Endpoint": "{{OtherServer}}" } } }""",
        $$"""{ "ApiKey": { "Value": "x" }, "Properties": { "SETTINGS": { "Endpoint": "{{OtherServer}}" } } }""",
        $$"""{ "ApiKey": [ "x" ], "Properties": { "SETTINGS": { "Endpoint": "{{OtherServer}}" } } }""",
        $$"""{ "apikey": true, "Properties": { "SETTINGS": { "Endpoint": "{{OtherServer}}" } } }""",
        $$"""{ "Endpoint": 12345, "Properties": { "SETTINGS": { "Endpoint": "{{OtherServer}}", "ApiKey": 12345 } } }""",
        $$"""{ "Properties": { "SETTINGS": { "Endpoint": "{{OtherServer}}", "ApiKey": 12345 } } }""",
        $$"""{ "Properties": { "SETTINGS": { "Endpoint": [ "{{OtherServer}}" ] } } }""",
        $$"""{ "Properties": { "SETTINGS": "{{OtherServer}}" } }""",
        $$"""{ "Properties": { "SETTINGS": [ { "Endpoint": "{{OtherServer}}" } ] } }""",
        $$"""{ "Properties": [ { "Endpoint": "{{OtherServer}}" } ] }""",
        $$"""{ "DisplayText": 12345, "Properties": { "SETTINGS": { "Endpoint": "{{OtherServer}}" } } }""",
        $$"""{ "CreatedUtc": "yesterday", "Properties": { "SETTINGS": { "Endpoint": "{{OtherServer}}" } } }""",
    ];

    public static TheoryData<string, string> UnreadableUpdates()
    {
        var data = new TheoryData<string, string>();

        foreach (var source in new[] { OpenAIConstants.ClientName, AzureOpenAIConstants.ClientName, AzureAIInferenceConstants.ClientName })
        {
            foreach (var entry in _unreadable)
            {
                data.Add(source, entry);
            }
        }

        foreach (var source in new[] { AzureOpenAIConstants.ClientName, AzureAIInferenceConstants.ClientName })
        {
            data.Add(source, $$"""{ "Properties": { "SETTINGS": { "Endpoint": "{{OtherServer}}", "AuthenticationType": "Other" } } }""");
            data.Add(source, $$"""{ "IdentityId": 12345, "Properties": { "SETTINGS": { "Endpoint": "{{OtherServer}}", "AuthenticationType": "ApiKey" } } }""");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(UnreadableUpdates))]
    public async Task AnUpdateWithAValueThatCannotBeRead_ChangesNothing(string source, string entry)
    {
        // Arrange
        await using var site = new AIConnectionSite();
        var before = JsonSerializer.Serialize(site.Store(source));

        // Act
        var errors = await site.ImportAsync(CreateEntry(source, entry));

        // Assert
        Assert.Equal(before, JsonSerializer.Serialize(Assert.Single(site.Connections.Entries)));
        Assert.Equal(0, site.Connections.UpdateCount);
        Assert.Single(errors);
    }

    /// <summary>
    /// Verifies the same for a custom LLM connection, which keeps its settings at the top of its properties, and for the
    /// members that say which connection it is.
    /// </summary>
    [Theory]
    [InlineData("Properties", """{ "Endpoint": 12345 }""")]
    [InlineData("Properties", """{ "Endpoint": [ "wss://other.example.net/agent" ] }""")]
    [InlineData("Properties", """{ "Endpoint": "wss://other.example.net/agent", "ApiKey": { "Value": "x" } }""")]
    [InlineData("Properties", """{ "apikey": true }""")]
    [InlineData("Name", "12345")]
    [InlineData("Source", "12345")]
    [InlineData("ClientName", "12345")]
    public async Task AnUpdateOfACustomLlmConnection_WithAValueThatCannotBeRead_ChangesNothing_AndTheRestIsImported(string member, string value)
    {
        // Arrange
        await using var site = new AIConnectionSite();
        var stored = new AIProviderConnection
        {
            ItemId = AIConnectionSite.ConnectionId,
            Name = "main",
            Source = CustomLlmClientMarker.Name,
            Properties = new Dictionary<string, object> { ["Endpoint"] = "wss://llm.example.com/agent", ["ApiKey"] = "agent-key" },
        };
        site.Connections.Entries.Add(stored);
        var before = JsonSerializer.Serialize(stored);
        var entry = new JsonObject { ["ItemId"] = AIConnectionSite.ConnectionId, ["Source"] = CustomLlmClientMarker.Name, ["DisplayText"] = "Renamed" };
        entry[member] = JsonNode.Parse(value);

        // Act
        var errors = await site.ImportAsync(entry, new JsonObject
        {
            ["Name"] = "another",
            ["Source"] = CustomLlmClientMarker.Name,
            ["Properties"] = new JsonObject { ["Endpoint"] = "wss://other.example.net/agent" },
        });

        // Assert
        Assert.Single(errors);
        Assert.Equal(before, JsonSerializer.Serialize(stored));
        Assert.Equal(["main", "another"], site.Connections.Entries.Select(connection => connection.Name));
        Assert.Single(site.Logger.At(LogLevel.Error));
    }

    /// <summary>
    /// Verifies that a new connection is refused the same way, and that the step goes on with the next one.
    /// </summary>
    [Theory]
    [InlineData(OpenAIConstants.ClientName, """{ "Properties": { "SETTINGS": { "Endpoint": 12345, "ApiKey": "new-key" } } }""")]
    [InlineData(OpenAIConstants.ClientName, """{ "DisplayText": 12345, "Properties": { "SETTINGS": { "Endpoint": "https://other.example.net/v1", "ApiKey": "new-key" } } }""")]
    [InlineData(AzureOpenAIConstants.ClientName, """{ "IdentityId": 12345, "Properties": { "SETTINGS": { "Endpoint": "https://other.example.net/v1", "ApiKey": "new-key" } } }""")]
    [InlineData(AzureAIInferenceConstants.ClientName, """{ "IdentityId": 12345, "Properties": { "SETTINGS": { "Endpoint": "https://other.example.net/v1", "ApiKey": "new-key" } } }""")]
    public async Task ANewConnectionWithAValueThatCannotBeRead_IsNotCreated_AndTheRestIsImported(string source, string entry)
    {
        // Arrange
        await using var site = new AIConnectionSite();
        var unreadable = CreateEntry(source, entry);
        var readable = CreateEntry(source, """{ "Properties": { "SETTINGS": { "Endpoint": "https://other.example.net/v1", "ApiKey": "new-key", "AuthenticationType": "ApiKey" } } }""");
        unreadable.Remove("ItemId");
        readable.Remove("ItemId");
        readable["Name"] = "another";

        // Act
        var errors = await site.ImportAsync(unreadable, readable);

        // Assert
        Assert.Single(errors);
        Assert.Equal("another", Assert.Single(site.Connections.Entries).Name);
        Assert.DoesNotContain("new-key", JsonSerializer.Serialize(site.Connections.Entries), StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that a recipe may write the provider's name in another letter case: the connection is the provider's like any
    /// other, when it is new and when it is updated.
    /// </summary>
    [Theory]
    [InlineData(OpenAIConstants.ClientName, true)]
    [InlineData(OpenAIConstants.ClientName, false)]
    [InlineData(AzureOpenAIConstants.ClientName, true)]
    [InlineData(AzureOpenAIConstants.ClientName, false)]
    [InlineData(AzureAIInferenceConstants.ClientName, true)]
    [InlineData(AzureAIInferenceConstants.ClientName, false)]
    public async Task AProviderNameInAnotherLetterCase_IsTheSameProvider(string source, bool isNew)
    {
        // Arrange
        await using var site = new AIConnectionSite();
        var entry = CreateEntry(source, """{ "Properties": { "SETTINGS": { "Endpoint": "https://other.example.net/v1", "ApiKey": "new-key", "AuthenticationType": "ApiKey" } } }""");
        entry["Source"] = source.ToUpperInvariant();

        if (isNew)
        {
            entry.Remove("ItemId");
        }
        else
        {
            site.Store(source);
        }

        // Act
        var errors = await site.ImportAsync(entry);

        // Assert
        var connection = Assert.Single(site.Connections.Entries);
        var settings = JsonSerializer.SerializeToNode(connection.Properties)[AIConnectionSite.GetMetadataName(source)];
        Assert.Empty(errors);
        Assert.Equal(source, connection.Source);
        Assert.StartsWith("https://other.example.net/", settings["Endpoint"].GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("new-key", site.Protection.CreateProtector(AIConstants.ConnectionProtectorName).Unprotect(settings["ApiKey"].GetValue<string>()));
    }

    /// <summary>
    /// Verifies that a connection whose stored settings can't be read is left as it is.
    /// </summary>
    [Theory]
    [InlineData(AzureOpenAIConstants.ClientName)]
    [InlineData(AzureAIInferenceConstants.ClientName)]
    public async Task AnUpdateOfAConnectionThatCannotBeRead_ChangesNothing(string source)
    {
        // Arrange
        await using var site = new AIConnectionSite();
        var stored = site.Store(source);
        stored.Properties[AIConnectionSite.GetMetadataName(source)] = new JsonObject { ["Endpoint"] = AIConnectionSite.Address, ["ApiKey"] = "protected-key", ["AuthenticationType"] = "Other" };
        var before = JsonSerializer.Serialize(stored);

        // Act
        var errors = await site.ImportAsync(CreateEntry(source, """{ "Properties": { "SETTINGS": { "Endpoint": "https://other.example.net/v1", "AuthenticationType": "ApiKey" } } }"""));

        // Assert
        Assert.Equal(before, JsonSerializer.Serialize(Assert.Single(site.Connections.Entries)));
        Assert.Single(errors);
    }

    private static JsonObject CreateEntry(string source, string json)
    {
        var entry = JsonNode.Parse(json.Replace("SETTINGS", AIConnectionSite.GetMetadataName(source), StringComparison.Ordinal)).AsObject();
        entry["ItemId"] = AIConnectionSite.ConnectionId;
        entry["Name"] = "main";
        entry["Source"] = source;

        return entry;
    }
}
