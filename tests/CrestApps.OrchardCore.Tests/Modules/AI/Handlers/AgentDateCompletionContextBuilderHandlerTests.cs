using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Handlers;
using CrestApps.OrchardCore.Tests.Doubles;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Handlers;

/// <summary>
/// Every agent is told which day it is, in the time zone of the user or the site. Other profiles say what their author wrote.
/// </summary>
public sealed class AgentDateCompletionContextBuilderHandlerTests
{
    // Already the 8th in UTC, and still the evening of the 7th in Chicago.
    private static readonly DateTimeOffset _now = new(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(AIProfileType.Agent, "You work with invoices.", "You work with invoices.\n\nToday is Monday, 2026-12-07.")]
    [InlineData(AIProfileType.Agent, null, "Today is Monday, 2026-12-07.")]
    [InlineData(AIProfileType.Agent, "It is Monday, 2026-12-07 now.", "It is Monday, 2026-12-07 now.")]
    [InlineData(AIProfileType.Chat, "You help visitors.", "You help visitors.")]
    public async Task Built_TellsAnAgentTheDate(AIProfileType type, string instructions, string expected)
    {
        // Arrange
        var templates = new Mock<ITemplateService>();
        templates.Setup(service => service.RenderAsync(AgentDateCompletionContextBuilderHandler.PromptId, It.IsAny<IDictionary<string, object>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, IDictionary<string, object> values, CancellationToken _) => $"Today is {values["today"]}.");
        var handler = new AgentDateCompletionContextBuilderHandler(templates.Object, LiquidTestClocks.In("America/Chicago", _now));
        var context = new AICompletionContext { SystemMessage = instructions };

        // Act
        await handler.BuiltAsync(new AICompletionContextBuiltContext(new AIProfile { Type = type }, context));

        // Assert
        Assert.Equal(expected, context.SystemMessage);
    }
}
