using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.A2A;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Interactions.Hubs;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The chat interaction hub applies a posted selection of tools, agents and connections by the shared picker rule: the
/// post replaces the saved selection only for what the user may pick, and anything else keeps its saved state.
/// </summary>
public sealed class ChatInteractionHubSelectionTests
{
    private static readonly ClaimsPrincipal _editor = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "editor")], "Test"));

    [Fact]
    public async Task ALowerUsersSave_KeepsTheToolsAgentsAndConnectionsAnAdministratorChose()
    {
        // Arrange: an administrator chose "secret" everywhere; the editor may pick only the "open" ones.
        await using var services = CreateServices();
        var saved = new ChatInteractionHub.ChatInteractionSelection(["secret", "lookup"], ["secret-agent"], ["admin-mcp"], ["admin-a2a"]);
        var interaction = CreateInteraction(saved);

        // Act: the editor's picker shows only what they may pick, so the post holds only those.
        await ChatInteractionHub.ApplySelectionAsync(
            services,
            _editor,
            interaction,
            saved,
            Settings(tools: ["lookup"], agents: ["open-agent"], mcp: ["open-mcp"], a2a: ["open-a2a"]),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["secret", "lookup"], interaction.ToolNames);
        Assert.Equal(["secret-agent", "open-agent"], interaction.AgentNames);
        Assert.Equal(["admin-mcp", "open-mcp"], interaction.McpConnectionIds);
        Assert.Equal(["admin-a2a", "open-a2a"], interaction.A2AConnectionIds);
    }

    [Fact]
    public async Task CraftedIds_AreNotAdded()
    {
        // Arrange
        await using var services = CreateServices();
        var saved = new ChatInteractionHub.ChatInteractionSelection([], [], [], []);
        var interaction = CreateInteraction(saved);

        // Act: a tampered payload names what the editor may not pick, and ids that do not exist.
        await ChatInteractionHub.ApplySelectionAsync(
            services,
            _editor,
            interaction,
            saved,
            Settings(tools: ["secret", "invented"], agents: ["secret-agent", "invented"], mcp: ["admin-mcp", "invented"], a2a: ["admin-a2a", "invented"]),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(interaction.ToolNames);
        Assert.Empty(interaction.AgentNames);
        Assert.Empty(interaction.McpConnectionIds);
        Assert.Empty(interaction.A2AConnectionIds);
    }

    [Fact]
    public async Task UntickingWhatTheUserMayPick_RemovesIt()
    {
        // Arrange
        await using var services = CreateServices();
        var saved = new ChatInteractionHub.ChatInteractionSelection(["lookup", "secret"], ["open-agent"], ["open-mcp"], ["open-a2a"]);
        var interaction = CreateInteraction(saved);

        // Act
        await ChatInteractionHub.ApplySelectionAsync(services, _editor, interaction, saved, Settings(tools: [], agents: [], mcp: [], a2a: []), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["secret"], interaction.ToolNames);
        Assert.Empty(interaction.AgentNames);
        Assert.Empty(interaction.McpConnectionIds);
        Assert.Empty(interaction.A2AConnectionIds);
    }

    [Fact]
    public async Task TheSelectionSavedBeforeTheHandlersRan_DecidesWhatIsKept()
    {
        // Arrange: a settings handler put "secret" on the interaction after it was read.
        await using var services = CreateServices();
        var saved = new ChatInteractionHub.ChatInteractionSelection([], [], [], []);
        var interaction = CreateInteraction(new ChatInteractionHub.ChatInteractionSelection(["secret"], ["secret-agent"], ["admin-mcp"], ["admin-a2a"]));

        // Act
        await ChatInteractionHub.ApplySelectionAsync(
            services,
            _editor,
            interaction,
            saved,
            Settings(tools: ["secret"], agents: ["secret-agent"], mcp: ["admin-mcp"], a2a: ["admin-a2a"]),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(interaction.ToolNames);
        Assert.Empty(interaction.AgentNames);
        Assert.Empty(interaction.McpConnectionIds);
        Assert.Empty(interaction.A2AConnectionIds);
    }

    [Fact]
    public async Task AUserSelectableAgentTheUserMayNotUse_IsNotPickable()
    {
        // Arrange: both agents are user-selectable, but the editor may use only "open-agent".
        await using var services = CreateServices();

        // Act
        var added = await ChatInteractionHub.ApplyAgentNamesAsync(services, _editor, [], ["open-agent", "secret-agent", "locked-agent"], TestContext.Current.CancellationToken);
        var kept = await ChatInteractionHub.ApplyAgentNamesAsync(services, _editor, ["secret-agent", "locked-agent", "open-agent"], [], TestContext.Current.CancellationToken);

        // Assert: "locked-agent" is refused by its own rule, though the editor holds the permission to use it.
        Assert.Equal(["open-agent"], added);
        Assert.Equal(["secret-agent", "locked-agent"], kept);
    }

    private static ChatInteraction CreateInteraction(ChatInteractionHub.ChatInteractionSelection selection)
        => new()
        {
            ItemId = "i1",
            ToolNames = [.. selection.ToolNames],
            AgentNames = [.. selection.AgentNames],
            McpConnectionIds = [.. selection.McpConnectionIds],
            A2AConnectionIds = [.. selection.A2AConnectionIds],
        };

    private static JsonElement Settings(string[] tools, string[] agents, string[] mcp, string[] a2a)
        => JsonSerializer.SerializeToElement(new
        {
            toolNames = tools,
            agentNames = agents,
            mcpConnectionIds = mcp,
            a2aConnectionIds = a2a,
        });

    private static ServiceProvider CreateServices()
    {
        var agents = new[]
        {
            Agent("open-agent", "Answers questions.", AIToolCallers.SignedInUsers),
            Agent("secret-agent", "Moves money.", AIToolCallers.SignedInUsers),

            // The editor holds the permission to use it, but its own rule is for those who may manage everything.
            Agent("locked-agent", "Closes accounts.", AIToolCallers.Permissions),
        };
        var profileManager = new Mock<IAIProfileManager>();
        profileManager.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync(agents);

        var evaluator = new Mock<IAIToolAccessEvaluator>();
        evaluator.Setup(service => service.IsAuthorizedAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>()))
            .ReturnsAsync((ClaimsPrincipal _, string name) => string.Equals(name, "lookup", StringComparison.OrdinalIgnoreCase));

        var services = new ServiceCollection();

        services.AddCoreAITool<LookupTool>("lookup").WithTitle("Lookup").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<SecretTool>("secret").WithTitle("Secret").AsRead().AnonymousSafe().Selectable();

        return services
            .AddSingleton(profileManager.Object)
            .AddSingleton(evaluator.Object)
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, resource) => resource is string name && name is "open-agent" or "locked-agent"))
            .AddSingleton<IUserAccessor>(new EditorUserAccessor())
            .AddScoped<IAIToolAccessGate, OrchardCoreAIToolAccessGate>()
            .AddSingleton(McpStore(
                McpConnectionFor("open-mcp", new McpConnectionAccessMetadata { Callers = AIToolCallers.SignedInUsers, Kind = AIToolKind.Read }),
                McpConnectionFor("admin-mcp", new McpConnectionAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["ManageEverything"] })))
            .AddSingleton(A2AStore(
                A2AConnectionFor("open-a2a", new A2AConnectionAccessMetadata { Callers = AIToolCallers.SignedInUsers, Kind = AIToolKind.Read }),
                A2AConnectionFor("admin-a2a", new A2AConnectionAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["ManageEverything"] })))

            // The connection filters the MCP and A2A clients register, which keep only connections the user may use.
            .AddCoreAIMcpClient(includeStdIoTransport: false)
            .AddCoreAIA2AClient()
            .BuildServiceProvider();
    }

    private static AIProfile Agent(string name, string description, AIToolCallers callers)
    {
        var agent = new AIProfile { Name = name, Type = AIProfileType.Agent, Description = description };
        agent.Put(new AIAgentAccessMetadata
        {
            Callers = callers,
            Permissions = callers == AIToolCallers.Permissions ? ["ManageEverything"] : null,
        });

        return agent;
    }

    // The hub publishes the user saving the interaction to the accessor, which the connection filters read.
    private sealed class EditorUserAccessor : IUserAccessor
    {
        public ClaimsPrincipal User
        {
            get => _editor;
            set { }
        }
    }

    private static ISourceCatalog<McpConnection> McpStore(params McpConnection[] connections)
    {
        var store = new Mock<ISourceCatalog<McpConnection>>();
        store
            .Setup(catalog => catalog.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .Returns((IEnumerable<string> ids, CancellationToken _) => new ValueTask<IReadOnlyCollection<McpConnection>>(
                connections.Where(connection => ids.Contains(connection.ItemId)).ToArray()));

        return store.Object;
    }

    private static ICatalog<A2AConnection> A2AStore(params A2AConnection[] connections)
    {
        var store = new Mock<ICatalog<A2AConnection>>();
        store
            .Setup(catalog => catalog.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .Returns((IEnumerable<string> ids, CancellationToken _) => new ValueTask<IReadOnlyCollection<A2AConnection>>(
                connections.Where(connection => ids.Contains(connection.ItemId)).ToArray()));

        return store.Object;
    }

    private static McpConnection McpConnectionFor(string id, McpConnectionAccessMetadata access)
    {
        var connection = new McpConnection { ItemId = id, DisplayText = id };
        connection.Put(access);

        return connection;
    }

    private static A2AConnection A2AConnectionFor(string id, A2AConnectionAccessMetadata access)
    {
        var connection = new A2AConnection { ItemId = id, DisplayText = id };
        connection.Put(access);

        return connection;
    }

    private abstract class StubTool : AIFunction
    {
        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>(null);
    }

    private sealed class LookupTool : StubTool;

    private sealed class SecretTool : StubTool;
}
