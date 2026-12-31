using System.Net;
using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.Recipes;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Mcp.Recipes;
using CrestApps.OrchardCore.AI.Providers.CustomLlm;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// The Custom LLM provider is called over a WebSocket, so a recipe may give its connection a <c>wss://</c> or <c>ws://</c>
/// address (#1796). It is held to the rules of the <c>https://</c> or <c>http://</c> address of the same host, and no other
/// provider, setting or recipe step takes one. The steps run with the real <see cref="AIEndpointPolicy"/> over a fixed DNS
/// answer, and the connection step with the real manager and handler.
/// </summary>
public sealed class AIRecipeWebSocketEndpointTests
{
    private const string ConnectionId = "4qkc7h2m9x1r5t8v3w6y0z2b4d";
    private const string PublicAddress = "wss://llm.example.com/agent";
    private const string Refusal = "site's own network";

    private readonly InMemoryNamedSourceCatalog<AIProviderConnection> _connections = new();

    [Theory]
    [InlineData("Endpoint", "wss://llm.example.com/agent")]
    [InlineData("Endpoint", "ws://llm.example.com/agent")]
    [InlineData("Endpoint", "WSS://llm.example.com:8443/agent?tenant=1")]
    [InlineData("Endpoint", "wss://203.0.113.10/agent")]
    [InlineData("endpoint", "wss://llm.example.com/agent")]
    [InlineData("Endpoint", "https://llm.example.com/agent")]
    public async Task ANewCustomLlmConnection_WithAPublicAddress_IsCreated(string member, string endpoint)
    {
        // Act
        var errors = await ImportAsync(Connection(CustomLlmClientMarker.Name, new JsonObject { [member] = endpoint }));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(endpoint, ReadEndpoint(Assert.Single(_connections.Entries)));
    }

    [Theory]
    [MemberData(nameof(RefusedHosts))]
    public async Task ANewCustomLlmConnection_OnTheSitesOwnNetwork_IsRefused_AsItsHttpAddressIs(string scheme, string host)
    {
        // Act
        var errors = await ImportAsync(Connection(CustomLlmClientMarker.Name, new JsonObject { ["Endpoint"] = scheme + host }));

        // Assert
        Assert.Contains(errors, error => error.Contains(Refusal, StringComparison.Ordinal));
        Assert.Empty(_connections.Entries);
    }

    [Theory]
    [MemberData(nameof(RefusedHosts))]
    public async Task AStoredCustomLlmConnection_MovedOntoTheSitesOwnNetwork_IsRefused_AndKeepsItsAddress(string scheme, string host)
    {
        // Arrange
        Store(CustomLlmClientMarker.Name, PublicAddress);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => ImportAsync(Connection(CustomLlmClientMarker.Name, new JsonObject { ["Endpoint"] = scheme + host })));

        // Assert
        Assert.Contains(Refusal, exception.Message, StringComparison.Ordinal);
        AssertNotUpdated(PublicAddress);
    }

    [Theory]
    [InlineData("ws://10.0.0.5/agent", true)]
    [InlineData("http://10.0.0.5/agent", true)]
    [InlineData("wss://inside.example.com/agent", true)]
    [InlineData("ws://169.254.169.254/agent", false)]
    [InlineData("http://169.254.169.254/agent", false)]
    [InlineData("wss://user:password@llm.example.com/agent", false)]
    public async Task ANewCustomLlmConnection_OnAHostThatAllowsAPrivateNetwork_FollowsTheRulesOfItsHttpAddress(string endpoint, bool isCreated)
    {
        // Act
        var errors = await ImportAsync(Connection(CustomLlmClientMarker.Name, new JsonObject { ["Endpoint"] = endpoint }), allowPrivateNetwork: true);

        // Assert
        Assert.Equal(isCreated, errors.Count == 0);
        Assert.Equal(isCreated ? 1 : 0, _connections.Entries.Count);
    }

    [Fact]
    public async Task AStoredCustomLlmConnection_WhenARecipeOnlyChangesItsTitle_IsUpdated()
    {
        // Arrange
        Store(CustomLlmClientMarker.Name, PublicAddress);

        // Act
        var errors = await ImportAsync(new JsonObject
        {
            ["ItemId"] = ConnectionId,
            ["Source"] = CustomLlmClientMarker.Name,
            ["DisplayText"] = "Renamed agent",
        });

        // Assert
        Assert.Empty(errors);
        var connection = Assert.Single(_connections.Entries);
        Assert.Equal("Renamed agent", connection.DisplayText);
        Assert.Equal(PublicAddress, ReadEndpoint(connection));
        Assert.Equal(1, _connections.UpdateCount);
    }

    [Theory]
    [InlineData("Source")]
    [InlineData("ClientName")]
    [InlineData(null)]
    public async Task AStoredCustomLlmConnection_MovedToAnotherPublicAddress_IsUpdated(string sourceMember)
    {
        // Arrange
        Store(CustomLlmClientMarker.Name, PublicAddress);
        var entry = new JsonObject
        {
            ["ItemId"] = ConnectionId,
            ["Properties"] = new JsonObject { ["Endpoint"] = "wss://other.example.com/agent" },
        };

        if (sourceMember is not null)
        {
            entry[sourceMember] = CustomLlmClientMarker.Name;
        }

        // Act
        var errors = await ImportAsync(entry);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("wss://other.example.com/agent", ReadEndpoint(Assert.Single(_connections.Entries)));
    }

    [Theory]
    [InlineData("Source")]
    [InlineData("ClientName")]
    public async Task AnUpdateThatChangesTheProvider_IsHeldToTheRulesOfTheNewOne(string sourceMember)
    {
        // Arrange
        Store(CustomLlmClientMarker.Name, PublicAddress);

        // Act
        var errors = await ImportAsync(new JsonObject
        {
            ["ItemId"] = ConnectionId,
            [sourceMember] = OpenAIConstants.ClientName,
        });

        // Assert
        Assert.Contains(errors, error => error.Contains(Refusal, StringComparison.Ordinal));
        AssertNotUpdated(PublicAddress);
    }

    [Theory]
    [InlineData("Source")]
    [InlineData("ClientName")]
    public async Task AnUpdateThatChangesTheProvider_AndBringsAWebSocketAddress_IsRefused(string sourceMember)
    {
        // Arrange
        Store(CustomLlmClientMarker.Name, PublicAddress);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => ImportAsync(new JsonObject
        {
            ["ItemId"] = ConnectionId,
            [sourceMember] = OpenAIConstants.ClientName,
            ["Properties"] = new JsonObject { ["Endpoint"] = "wss://other.example.com/agent" },
        }));

        // Assert
        Assert.Contains(Refusal, exception.Message, StringComparison.Ordinal);
        AssertNotUpdated(PublicAddress);
    }

    [Theory]
    [InlineData("ws://llm.example.com/v1")]
    [InlineData("wss://llm.example.com/v1")]
    public async Task AnotherProvider_WithAWebSocketAddress_IsRefused(string endpoint)
    {
        // Act
        var top = await ImportAsync(Connection(OpenAIConstants.ClientName, new JsonObject { ["Endpoint"] = endpoint }));
        var nested = await ImportAsync(Connection(OpenAIConstants.ClientName, new JsonObject { ["OpenAIConnectionMetadata"] = new JsonObject { ["Endpoint"] = endpoint } }));

        // Assert
        Assert.Contains(top, error => error.Contains(Refusal, StringComparison.Ordinal));
        Assert.Contains(nested, error => error.Contains(Refusal, StringComparison.Ordinal));
        Assert.Empty(_connections.Entries);
    }

    [Theory]
    [InlineData("TokenEndpoint")]
    [InlineData("OAuth2TokenEndpoint")]
    public async Task ACustomLlmConnection_WithAWebSocketAddressInAnotherSetting_IsRefused(string member)
    {
        // Act
        var errors = await ImportAsync(Connection(CustomLlmClientMarker.Name, new JsonObject { ["Endpoint"] = PublicAddress, [member] = "wss://login.example.com/token" }));

        // Assert
        Assert.Contains(errors, error => error.Contains("wss://login.example.com/token", StringComparison.Ordinal));
        Assert.Empty(_connections.Entries);
    }

    [Fact]
    public async Task ADeployment_WithAWebSocketAddress_IsRefused()
    {
        // Arrange
        var manager = new Mock<IAIDeploymentManager>();
        manager
            .Setup(x => x.FindByIdAsync("deployment-1", It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new AIDeployment { ItemId = "deployment-1", Source = CustomLlmClientMarker.Name, Name = "agent" }));
        var step = new AIDeploymentStep(manager.Object, [], Options.Create(new AIOptions()), NullLogger<AIDeploymentStep>.Instance, Policy(), new PassThroughStringLocalizer<AIDeploymentStep>());

        // Act & Assert
        await AssertRefusedAsync(step, AIDeploymentStep.StepKey, "Deployments", new JsonObject
        {
            ["ItemId"] = "deployment-1",
            ["ClientName"] = CustomLlmClientMarker.Name,
            ["Name"] = "agent",
            ["Properties"] = new JsonObject { ["Endpoint"] = PublicAddress },
        });
    }

    [Fact]
    public async Task AToolInstance_WithAWebSocketAddress_IsRefused()
    {
        // Arrange
        var manager = new Mock<ISourceCatalogManager<AIToolInstance>>();
        manager
            .Setup(x => x.FindByIdAsync("instance-1", It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new AIToolInstance { ItemId = "instance-1", Source = "http-api-request", Name = "Order lookup" }));
        var step = new AIToolInstanceStep(manager.Object, Mock.Of<INamedCatalog<AIToolInstance>>(), Options.Create(new AIOptions()), Policy(), new PassThroughStringLocalizer<AIToolInstanceStep>());

        // Act & Assert
        await AssertRefusedAsync(step, AIToolInstanceStep.StepKey, "Instances", new JsonObject
        {
            ["ItemId"] = "instance-1",
            ["Source"] = "http-api-request",
            ["Properties"] = new JsonObject { ["HttpApiRequestToolSettings"] = new JsonObject { ["BaseUrl"] = PublicAddress } },
        });
    }

    [Fact]
    public async Task AnA2AConnection_WithAWebSocketAddress_IsRefused()
    {
        // Arrange
        var manager = new Mock<ICatalogManager<A2AConnection>>();
        manager
            .Setup(x => x.FindByIdAsync("a2a-1", It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new A2AConnection { ItemId = "a2a-1", Endpoint = "https://agent.example.com/" }));
        var step = new A2AConnectionStep(manager.Object, NullLogger<A2AConnectionStep>.Instance, new PassThroughStringLocalizer<A2AConnectionStep>(), Policy());

        // Act & Assert
        await AssertRefusedAsync(step, A2AConnectionStep.StepKey, "Connections", new JsonObject
        {
            ["ItemId"] = "a2a-1",
            ["Endpoint"] = PublicAddress,
        });
    }

    [Fact]
    public async Task AnMcpConnection_WithAWebSocketAddress_IsRefused()
    {
        // Arrange
        var options = new McpClientAIOptions();
        options.AddTransportType(McpConstants.TransportTypes.Sse);
        var manager = new Mock<ISourceCatalogManager<McpConnection>>();
        manager
            .Setup(x => x.FindByIdAsync("mcp-1", It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new McpConnection { ItemId = "mcp-1", Source = McpConstants.TransportTypes.Sse }));
        var step = new McpConnectionStep(
            manager.Object,
            Options.Create(options),
            new ShellSettings { Name = ShellSettings.DefaultShellName },
            Mock.Of<IAuthorizationService>(),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("test")) } },
            new PassThroughStringLocalizer<McpConnectionStep>(),
            Policy());

        // Act & Assert
        await AssertRefusedAsync(step, McpConnectionStep.StepKey, "Connections", new JsonObject
        {
            ["ItemId"] = "mcp-1",
            ["Source"] = McpConstants.TransportTypes.Sse,
            ["Properties"] = new JsonObject { ["SseMcpConnectionMetadata"] = new JsonObject { ["Endpoint"] = PublicAddress } },
        });
    }

    /// <summary>
    /// Gets hosts a connection may not be on, each with the four schemes: a WebSocket address gets the answer its
    /// <c>https://</c> or <c>http://</c> form gets.
    /// </summary>
    public static TheoryData<string, string> RefusedHosts
    {
        get
        {
            var data = new TheoryData<string, string>();

            string[] hosts =
            [
                "10.0.0.5/agent",
                "192.168.1.20:8443/agent",
                "127.0.0.1:9000/agent",
                "localhost/agent",
                "[::1]/agent",
                "[::ffff:10.0.0.5]/agent",
                "2130706433/agent",
                "169.254.169.254/latest/meta-data/",
                "inside.example.com/agent",
                "unknown.example.com/agent",
                "user:password@llm.example.com/agent",
            ];

            foreach (var host in hosts)
            {
                foreach (var scheme in new[] { "wss://", "ws://", "https://", "http://" })
                {
                    data.Add(scheme, host);
                }
            }

            return data;
        }
    }

    // inside.example.com answers with an address on the site's own network, unknown.example.com with none, and every other
    // name with a public one.
    private static AIEndpointPolicy Policy(bool allowPrivateNetwork = false)
        => new(Mock.Of<IHostEnvironment>(), Options.Create(new AIEgressOptions { AllowPrivateNetwork = allowPrivateNetwork }), host => host switch
        {
            "inside.example.com" => [IPAddress.Parse("10.0.0.9")],
            "unknown.example.com" => [],
            _ => [IPAddress.Parse("203.0.113.10")],
        });

    private static JsonObject Connection(string source, JsonObject properties)
        => new()
        {
            ["ItemId"] = ConnectionId,
            ["Source"] = source,
            ["Name"] = "agent",
            ["DisplayText"] = "Agent",
            ["Properties"] = properties,
        };

    private static string ReadEndpoint(AIProviderConnection connection)
        => connection.Properties.TryGetValue("Endpoint", out var endpoint) ? endpoint?.ToString() : null;

    private static async Task AssertRefusedAsync(IRecipeStepHandler step, string stepName, string entriesName, JsonObject entry)
    {
        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => RecipeRoundTrip.RunAsync(step, new JsonObject { ["name"] = stepName, [entriesName] = new JsonArray(entry) }));

        // Assert
        Assert.Contains(Refusal, exception.Message, StringComparison.Ordinal);
        Assert.Contains(PublicAddress, exception.Message, StringComparison.Ordinal);
    }

    private void Store(string source, string endpoint)
        => _connections.Entries.Add(new AIProviderConnection
        {
            ItemId = ConnectionId,
            Name = "agent",
            DisplayText = "Agent",
            Source = source,
            Properties = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { ["Endpoint"] = endpoint },
        });

    private void AssertNotUpdated(string endpoint)
    {
        Assert.Equal(0, _connections.UpdateCount);
        var connection = Assert.Single(_connections.Entries);
        Assert.Equal(CustomLlmClientMarker.Name, connection.Source);
        Assert.Equal(endpoint, ReadEndpoint(connection));
    }

    private Task<IList<string>> ImportAsync(JsonObject connection, bool allowPrivateNetwork = false)
    {
        var options = new AIOptions();
        options.AddConnectionSource(CustomLlmClientMarker.Name, _ => { });
        options.AddConnectionSource(OpenAIConstants.ClientName, _ => { });

        ICatalogEntryHandler<AIProviderConnection>[] handlers =
        [
            new AIProviderConnectionHandler(new HttpContextAccessor(), Options.Create(options), _connections, Mock.Of<IClock>(), new PassThroughStringLocalizer<AIProviderConnectionHandler>()),
        ];

        var manager = new NamedSourceCatalogManager<AIProviderConnection>(_connections, handlers, NullLogger<NamedSourceCatalogManager<AIProviderConnection>>.Instance);
        var step = new AIProviderConnectionsStep(manager, handlers, Options.Create(options), NullLogger<AIProviderConnectionsStep>.Instance, Policy(allowPrivateNetwork), new PassThroughStringLocalizer<AIProfileStep>());

        return RecipeRoundTrip.RunAsync(step, new JsonObject { ["name"] = AIProviderConnectionsStep.StepKey, ["Connections"] = new JsonArray(connection) });
    }
}
