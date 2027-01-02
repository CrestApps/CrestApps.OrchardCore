using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TicketTools = CrestApps.OrchardCore.Tickets.AI.Suggestions.AISuggestionToolsStartup;

namespace CrestApps.OrchardCore.Tests.AISuggestions;

/// <summary>
/// AI Suggestions is a building block, so it names none of the modules that use it: the AI Suggestions Agent carries the
/// tools the modules that are on add to it, not a list of every module's tools.
/// </summary>
public sealed class AISuggestionsAgentToolsTests
{
    [Fact]
    public void Agent_CarriesOnlyTheToolsOfTheModulesThatAreOn()
    {
        // Arrange: AI Suggestions and Tickets are on; Projects, Expenses, Knowledge Base and Time Tracker are not.
        var services = new ServiceCollection();
        new AIAgentStartup(new PassThroughStringLocalizer<AIAgentStartup>()).ConfigureServices(services);
        new TicketTools(new PassThroughStringLocalizer<TicketTools>()).ConfigureServices(services);

        // Act
        using var provider = services.BuildServiceProvider();
        var agent = provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents[AISuggestionsConstants.AgentName];

        // Assert: the agent keeps its own text and gets the ticket tools, and nothing of the modules that are off.
        Assert.Equal("AI suggestions agent", agent.DisplayText);
        Assert.Equal(["suggestTicketTriage", "suggestTicketSummary", "suggestTicketResolution", "suggestTicketDraftReply"], agent.ToolNames);
    }

    [Fact]
    public void ToolsAddedBeforeTheAgent_AreKept()
    {
        // Arrange: a module's startup can run before AI Suggestions' own.
        var services = new ServiceCollection();
        services.AddAISuggestionsAgentTools("suggestSomething");
        new AIAgentStartup(new PassThroughStringLocalizer<AIAgentStartup>()).ConfigureServices(services);

        // Act
        using var provider = services.BuildServiceProvider();
        var agent = provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents[AISuggestionsConstants.AgentName];

        // Assert
        Assert.Equal(("AI suggestions agent", "suggestSomething"), (agent.DisplayText, Assert.Single(agent.ToolNames)));
    }
}
