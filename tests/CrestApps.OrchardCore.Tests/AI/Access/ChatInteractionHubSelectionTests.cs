using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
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
        var added = await ChatInteractionHub.ApplyAgentNamesAsync(services, _editor, [], ["open-agent", "secret-agent"], TestContext.Current.CancellationToken);
        var kept = await ChatInteractionHub.ApplyAgentNamesAsync(services, _editor, ["secret-agent", "open-agent"], [], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["open-agent"], added);
        Assert.Equal(["secret-agent"], kept);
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
            new AIProfile { Name = "open-agent", Type = AIProfileType.Agent, Description = "Answers questions." },
            new AIProfile { Name = "secret-agent", Type = AIProfileType.Agent, Description = "Moves money." },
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
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, resource) => resource is string name && name == "open-agent"))
            .AddSingleton<IAIConnectionSelectionFilter>(new OnlyFilter(AIConnectionSelectionTypes.Mcp, "open-mcp"))
            .AddSingleton<IAIConnectionSelectionFilter>(new OnlyFilter(AIConnectionSelectionTypes.A2A, "open-a2a"))
            .BuildServiceProvider();
    }

    // A host filter that lets this user select only some connections.
    private sealed class OnlyFilter : IAIConnectionSelectionFilter
    {
        private readonly HashSet<string> _allowed;

        public OnlyFilter(string connectionType, params string[] allowed)
        {
            ConnectionType = connectionType;
            _allowed = new HashSet<string>(allowed, StringComparer.Ordinal);
        }

        public string ConnectionType { get; }

        public ValueTask<IReadOnlyCollection<string>> FilterAsync(IReadOnlyCollection<string> connectionIds, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<IReadOnlyCollection<string>>([.. connectionIds.Where(_allowed.Contains)]);
    }

    private abstract class StubTool : AIFunction
    {
        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>(null);
    }

    private sealed class LookupTool : StubTool;

    private sealed class SecretTool : StubTool;
}
