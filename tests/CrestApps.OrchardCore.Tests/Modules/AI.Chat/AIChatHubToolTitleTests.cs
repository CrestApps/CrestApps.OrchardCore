using AGUI.Abstractions;
using CrestApps.Core.AI;
using CrestApps.Core.AI.AGUI;
using CrestApps.Core.AI.Chat.AGUI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Chat.Hubs;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat;

/// <summary>
/// The chat sends the title of a tool with its call, so a page never has to list the site's tools. These pin that the
/// title is sent only for a tool the caller may be offered.
/// </summary>
public sealed class AIChatHubToolTitleTests
{
    [Theory]
    [InlineData("searchProducts", "Search products")]
    [InlineData("deleteContent", null)]
    [InlineData("untitled", null)]
    [InlineData("unknown", null)]
    public async Task ARun_SendsTheTitleOfATool_OnlyWhenTheCallerMayBeOfferedIt(string toolName, string expected)
    {
        // Arrange
        using var services = CreateServices((subject, _) => ValueTask.FromResult(subject.Name != "deleteContent"));
        using var hub = new TestAIChatHub(services);
        var turn = CreateTurn();

        // Act
        await hub.RunAsync(turn, services);

        // Assert
        Assert.Equal(expected, await turn.Events.ToolDisplayTextResolver(toolName, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ARun_KeepsTheTitleOfAnAgent()
    {
        // Arrange
        using var services = CreateServices((_, _) => ValueTask.FromResult(true));
        using var hub = new TestAIChatHub(services);
        var turn = CreateTurn();
        turn.Events.ToolDisplayTextResolver = (name, _) => ValueTask.FromResult(name == "billing" ? "Billing agent" : null);

        // Act
        await hub.RunAsync(turn, services);

        // Assert
        Assert.Equal("Billing agent", await turn.Events.ToolDisplayTextResolver("billing", TestContext.Current.CancellationToken));
        Assert.Equal("Delete content item", await turn.Events.ToolDisplayTextResolver("deleteContent", TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Verifies that a rule that fails costs only the title, not the run.
    /// </summary>
    [Fact]
    public async Task ARun_WhoseToolRuleFails_SendsNoTitle()
    {
        // Arrange
        using var services = CreateServices((_, _) => throw new InvalidOperationException("The rule failed."));
        using var hub = new TestAIChatHub(services);
        var turn = CreateTurn();

        // Act
        await hub.RunAsync(turn, services);

        // Assert
        Assert.Null(await turn.Events.ToolDisplayTextResolver("deleteContent", TestContext.Current.CancellationToken));
    }

    private static ServiceProvider CreateServices(Func<AIToolAccessSubject, AIToolCaller, ValueTask<bool>> canOffer)
    {
        var gate = new Mock<IAIToolAccessGate>();
        gate
            .Setup(g => g.CanOfferAsync(It.IsAny<AIToolAccessSubject>(), It.IsAny<AIToolCaller>(), It.IsAny<CancellationToken>()))
            .Returns((AIToolAccessSubject subject, AIToolCaller caller, CancellationToken _) => canOffer(subject, caller));

        var services = new ServiceCollection().AddOptions().AddSingleton(gate.Object);
        services.AddCoreAITool<TestTool>("searchProducts").WithTitle("Search products");
        services.AddCoreAITool<TestTool>("deleteContent").WithTitle("Delete content item");
        services.AddCoreAITool<TestTool>("untitled");

        return services.BuildServiceProvider();
    }

    // A run without a profile ends with an error event, after the titles are set up.
    private static AGUIChatTurn CreateTurn()
        => new(
            AGUIRunRequest.From(new RunAgentInput { ThreadId = "thread", RunId = "run" }),
            new AGUIRunEventWriter("thread", "run", (_, _) => ValueTask.CompletedTask));

    private sealed class TestAIChatHub : AIChatHub
    {
        public TestAIChatHub(IServiceProvider services)
            : base(services, TimeProvider.System, NullLogger<AIChatHub>.Instance, new PassThroughLocalizer())
        {
        }

        public Task RunAsync(AGUIChatTurn turn, IServiceProvider services)
            => HandleRunAgentAsync(turn, services, TestContext.Current.CancellationToken);
    }

    private sealed class TestTool : AIFunction
    {
        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>(null);
    }

    private sealed class PassThroughLocalizer : IStringLocalizer<AIChatHub>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
