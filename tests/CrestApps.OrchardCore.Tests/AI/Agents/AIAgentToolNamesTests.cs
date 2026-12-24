using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;

namespace CrestApps.OrchardCore.Tests.AI.Agents;

/// <summary>
/// The tools each agent carries, which an editor uses to hide them in its tool list while the agent is ticked.
/// </summary>
public sealed class AIAgentToolNamesTests
{
    /// <summary>
    /// Each agent gives its tools by name, ignoring case; an agent without tools gives none, and one without a name is
    /// left out.
    /// </summary>
    [Fact]
    public void Of_GivesEachAgentItsTools()
    {
        // Arrange
        var content = Agent("content-agent", ["createOrUpdateContentItem", "publishContentItem"]);
        var empty = Agent("empty-agent", null);
        var nameless = Agent(null, ["listUsers"]);

        // Act
        var toolNames = AIAgentToolNames.Of([content, empty, nameless]);

        // Assert
        Assert.Equal(2, toolNames.Count);
        Assert.Equal(["createOrUpdateContentItem", "publishContentItem"], toolNames["Content-Agent"]);
        Assert.Empty(toolNames["empty-agent"]);
    }

    /// <summary>
    /// No agents give no tools.
    /// </summary>
    [Fact]
    public void Of_WithoutAgents_IsEmpty()
    {
        Assert.Empty(AIAgentToolNames.Of(null));
    }

    private static AIProfile Agent(string name, string[] tools)
    {
        var agent = new AIProfile { ItemId = (name ?? "nameless") + "-id", Name = name, Type = AIProfileType.Agent };

        if (tools is not null)
        {
            agent.Put(new FunctionInvocationMetadata { Names = tools });
        }

        return agent;
    }
}
