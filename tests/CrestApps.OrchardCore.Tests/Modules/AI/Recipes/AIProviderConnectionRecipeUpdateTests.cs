using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI;
using CrestApps.Core.AI.Services;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Providers.CustomLlm;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// What an <c>AIProviderConnections</c> recipe step does with a connection the site already has: an API key belongs to the
/// server it was given for, and a connection of the site's configuration is changed there only. The step runs with the real
/// manager and the handlers of the module and of CrestApps.Core, in the order a site registers them.
/// </summary>
public sealed class AIProviderConnectionRecipeUpdateTests
{
    private const string ConnectionId = "4qkc7h2m9x1r5t8v3w6y0z2b4d";
    private const string Address = "wss://llm.example.com/agent";
    private const string StoredKey = "stored-key";

    private readonly ConnectionStore _connections = new();
    private readonly RecordingLogger<AIProviderConnectionsStep> _logger = new();

    [Theory]
    [InlineData(Address, """{ "Endpoint": "wss://other.example.com/agent" }""")]
    [InlineData(Address, """{ "Endpoint": "wss://llm.example.com:8443/agent" }""")]
    [InlineData(Address, """{ "Endpoint": "ws://llm.example.com/agent" }""")]
    [InlineData(Address, """{ "Endpoint": "https://other.example.com/agent" }""")]
    [InlineData("https://llm.example.com/agent", """{ "Endpoint": "https://other.example.com/agent" }""")]
    [InlineData(Address, """{ "endpoint": "wss://other.example.com/agent" }""")]
    [InlineData(Address, """{ "Endpoint": "wss://llm.example.com/agent", "endpoint": "wss://other.example.com/agent" }""")]
    [InlineData(null, """{ "Endpoint": "wss://other.example.com/agent" }""")]
    public async Task AnUpdateToAnotherServer_WithoutAKey_LeavesTheConnectionWithoutOne(string storedAddress, string properties)
    {
        // Arrange
        Store(storedAddress);

        // Act
        var errors = await ImportAsync(Entry(properties));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(1, _connections.UpdateCount);
        Assert.True(string.IsNullOrEmpty(Read("ApiKey")));
        Assert.Contains("'agent'", Assert.Single(_logger.At(LogLevel.Warning)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Address, """{ "Endpoint": "wss://llm.example.com/other?tenant=1" }""")]
    [InlineData(Address, """{ "Endpoint": "WSS://LLM.example.com:443/agent" }""")]
    [InlineData(Address, """{ "Endpoint": "https://llm.example.com/agent" }""")]
    [InlineData("https://llm.example.com/agent", """{ "Endpoint": "wss://llm.example.com/agent" }""")]
    [InlineData("http://llm.example.com/agent", """{ "Endpoint": "ws://llm.example.com/agent" }""")]
    [InlineData(Address, "{}")]
    [InlineData(Address, null)]
    public async Task AnUpdateOnTheSameServer_KeepsTheKey(string storedAddress, string properties)
    {
        // Arrange
        Store(storedAddress);

        // Act
        var errors = await ImportAsync(Entry(properties));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(1, _connections.UpdateCount);
        Assert.Equal(StoredKey, Read("ApiKey"));
        Assert.Empty(_logger.Entries);
    }

    [Theory]
    [InlineData("ApiKey", "new-key")]
    [InlineData("apikey", "new-key")]
    [InlineData("ApiKey", StoredKey)]
    public async Task AnUpdateToAnotherServer_WithAKey_UsesThatKey(string member, string key)
    {
        // Arrange
        Store(Address);

        // Act
        var errors = await ImportAsync(Entry($$"""{ "Endpoint": "wss://other.example.com/agent", "{{member}}": "{{key}}" }"""));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("wss://other.example.com/agent", Read("Endpoint"));
        Assert.Equal(key, Read("ApiKey"));
        Assert.Empty(_logger.Entries);
    }

    [Theory]
    [InlineData("""{ "ApiKey": "" }""")]
    [InlineData("""{ "Endpoint": "wss://other.example.com/agent", "ApiKey": "" }""")]
    [InlineData("""{ "Endpoint": "wss://other.example.com/agent", "ApiKey": null }""")]
    public async Task AnUpdateWithABlankKey_RemovesTheKey(string properties)
    {
        // Arrange
        Store(Address);

        // Act
        var errors = await ImportAsync(Entry(properties));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(1, _connections.UpdateCount);
        Assert.True(string.IsNullOrEmpty(Read("ApiKey")));
    }

    [Theory]
    [InlineData("Source")]
    [InlineData("ClientName")]
    [InlineData("ProviderName")]
    public async Task AnUpdateToAnotherProvider_WithoutAKey_LeavesTheConnectionWithoutOne(string sourceMember)
    {
        // Arrange
        Store("https://llm.example.com/agent");

        // Act
        var errors = await ImportAsync(new JsonObject { ["ItemId"] = ConnectionId, [sourceMember] = OpenAIConstants.ClientName });

        // Assert
        Assert.Empty(errors);
        Assert.Equal(OpenAIConstants.ClientName, Assert.Single(_connections.Entries).Source);
        Assert.True(string.IsNullOrEmpty(Read("ApiKey")));
    }

    [Fact]
    public async Task ASettingNamedInAnotherLetterCase_FollowsTheSameRules()
    {
        // Arrange
        Store("https://llm.example.com/agent", "endpoint", "apikey");

        // Act
        await ImportAsync(new JsonObject { ["ItemId"] = ConnectionId, ["DisplayText"] = "Renamed agent" });
        var keptByARename = Read("ApiKey");
        var errors = await ImportAsync(new JsonObject { ["ItemId"] = ConnectionId, ["Source"] = OpenAIConstants.ClientName });

        // Assert
        Assert.Equal(StoredKey, keptByARename);
        Assert.Empty(errors);
        Assert.Equal(OpenAIConstants.ClientName, _connections.Entries[0].Source);
        Assert.True(string.IsNullOrEmpty(Read("ApiKey")));
    }

    [Theory]
    [InlineData("""{ "Endpoint": "wss://other.example.com/agent" }""", "")]
    [InlineData("""{ "Endpoint": "wss://other.example.com/agent", "": { "Endpoint": "wss://llm.example.com/agent" } }""", "")]
    [InlineData("""{ "Notes": { "Endpoint": "https://other.example.com/v1" } }""", StoredKey)]
    public async Task OnlyTheAddressTheProviderUses_IsTheServerOfTheKey(string properties, string expectedKey)
    {
        // Arrange
        Store(Address);
        _connections.Entries[0].Properties["OpenAIConnectionMetadata"] = new JsonObject { ["Endpoint"] = "https://other.example.com/v1" };

        // Act
        var errors = await ImportAsync(Entry(properties));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(1, _connections.UpdateCount);
        Assert.Equal(expectedKey, Read("ApiKey"));
    }

    [Fact]
    public async Task AConnectionThatBecomesACustomLlmConnection_HasTheKeyTheRecipeGives_OrNone()
    {
        // Arrange
        Store("https://llm.example.com/agent");
        _connections.Entries[0].Source = OpenAIConstants.ClientName;

        // Act
        var errors = await ImportAsync(Entry("""{ "Endpoint": "wss://llm.example.com/agent" }"""));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(CustomLlmClientMarker.Name, _connections.Entries[0].Source);
        Assert.Equal(string.Empty, Read("ApiKey"));
    }

    [Fact]
    public async Task AProviderNameInAnotherLetterCase_IsTheSameProvider()
    {
        // Arrange
        Store(Address);
        var entry = Entry(null);
        entry["Source"] = "customllm";

        // Act
        var errors = await ImportAsync(entry);

        // Assert
        Assert.Empty(errors);
        Assert.Equal(StoredKey, Read("ApiKey"));
        Assert.Empty(_logger.Entries);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AConnectionOfTheConfiguration_StaysAsItIs_AndTheRestIsImported(bool foundByItsId)
    {
        // Arrange
        var configured = await ReadConfiguredConnectionAsync();
        _connections.Entries.Add(configured);
        var entry = Entry("""{ "Endpoint": "wss://other.example.com/agent" }""");

        if (foundByItsId)
        {
            entry["ItemId"] = configured.ItemId;
        }
        else
        {
            entry.Remove("ItemId");
        }

        // Act
        var errors = await ImportAsync(entry, new JsonObject
        {
            ["Source"] = CustomLlmClientMarker.Name,
            ["Name"] = "another",
            ["Properties"] = new JsonObject { ["Endpoint"] = "wss://other.example.com/agent" },
        });

        // Assert
        Assert.Empty(errors);
        Assert.Equal(0, _connections.UpdateCount);
        Assert.Equal(["agent", "another"], _connections.Entries.Select(connection => connection.Name));
        Assert.Equal(Address, Read("Endpoint"));
        Assert.Equal(StoredKey, Read("ApiKey"));
        Assert.Equal("agent", configured.DisplayText);
        Assert.Contains("defined in the site's configuration", Assert.Single(_logger.Entries).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASavedConnection_IsUpdated_AlsoWhenItIsMarkedReadOnly()
    {
        // Arrange
        Store(Address);
        _connections.Entries[0].IsReadOnly = true;
        _connections.Entries[0].ModifiedUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        // Act
        var errors = await ImportAsync(Entry("""{ "Endpoint": "wss://other.example.com/agent", "ApiKey": "new-key" }"""));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(1, _connections.UpdateCount);
        Assert.Equal("wss://other.example.com/agent", Read("Endpoint"));
        Assert.Equal("new-key", Read("ApiKey"));
    }

    private static JsonObject Entry(string properties)
        => new()
        {
            ["ItemId"] = ConnectionId,
            ["Source"] = CustomLlmClientMarker.Name,
            ["Name"] = "agent",
            ["DisplayText"] = "Renamed agent",
            ["Properties"] = properties is null ? null : JsonNode.Parse(properties),
        };

    // As the package reads it from the site's configuration.
    private static async Task<AIProviderConnection> ReadConfiguredConnectionAsync()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["CrestApps:AI:Connections:0:Name"] = "agent",
                ["CrestApps:AI:Connections:0:ClientName"] = CustomLlmClientMarker.Name,
                ["CrestApps:AI:Connections:0:Endpoint"] = Address,
                ["CrestApps:AI:Connections:0:ApiKey"] = StoredKey,
            })
            .Build();
        var source = new ConfigurationAIProviderConnectionSource(configuration, TimeProvider.System, Options.Create(new AIProviderConnectionCatalogOptions()), NullLogger<ConfigurationAIProviderConnectionSource>.Instance);

        return Assert.Single(await source.GetEntriesAsync([], TestContext.Current.CancellationToken));
    }

    private void Store(string address, string addressName = "Endpoint", string keyName = "ApiKey")
        => _connections.Entries.Add(new AIProviderConnection
        {
            ItemId = ConnectionId,
            Name = "agent",
            DisplayText = "Agent",
            Source = CustomLlmClientMarker.Name,
            Properties = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { [addressName] = address, [keyName] = StoredKey },
        });

    private string Read(string name)
        => _connections.Entries[0].Properties.TryGetValue(name, out var value) ? value?.ToString() : null;

    private async Task<IList<string>> ImportAsync(params JsonNode[] connections)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor())
            .AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)))
            .Configure<AIOptions>(options =>
            {
                options.AddConnectionSource(CustomLlmClientMarker.Name, _ => { });
                options.AddConnectionSource(OpenAIConstants.ClientName, _ => { });
            })
            .AddCoreAIServices()
            .AddSingleton<IAIProviderConnectionStore>(_connections)
            .AddSingleton<INamedCatalog<AIProviderConnection>>(_connections)
            .AddScoped<ICatalogEntryHandler<AIProviderConnection>, AIProviderConnectionHandler>()
            .AddScoped<ICatalogEntryHandler<AIProviderConnection>, ImportedCredentialHandler<AIProviderConnection>>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var handlers = scope.ServiceProvider.GetServices<ICatalogEntryHandler<AIProviderConnection>>().ToArray();
        Assert.Equal(3, handlers.Length);

        var manager = new NamedSourceCatalogManager<AIProviderConnection>(_connections, handlers, NullLogger<NamedSourceCatalogManager<AIProviderConnection>>.Instance);
        var step = new AIProviderConnectionsStep(manager, handlers, scope.ServiceProvider.GetRequiredService<IOptions<AIOptions>>(), _logger, AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<AIProfileStep>());

        return await RecipeRoundTrip.RunAsync(step, new JsonObject { ["name"] = AIProviderConnectionsStep.StepKey, ["Connections"] = new JsonArray(connections) });
    }

    private sealed class ConnectionStore : InMemoryNamedSourceCatalog<AIProviderConnection>, IAIProviderConnectionStore;
}
