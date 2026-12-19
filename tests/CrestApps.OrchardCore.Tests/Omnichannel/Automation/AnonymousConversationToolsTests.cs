using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Tests.Architecture;
using Moq;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Automation;

public sealed class AnonymousConversationToolsTests
{
    [Fact]
    public async Task AConversationAnyoneMayStart_IsOfferedOnlyTheToolsAVisitorMayCall_PlusTheChannelsSystemTools()
    {
        // Arrange
        var registry = new Mock<IToolRegistry>();
        registry.Setup(tools => tools.GetAllAsync(It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            Entry("lookupOrder", AIToolAccessRule.AnonymousSafe),
            Entry("refundOrder", AIToolAccessRule.SignedInUser),
            new ToolRegistryEntry { Id = "unruled", Name = "unruled", Source = ToolRegistryEntrySource.Local },
        ]);
        var definitions = ChannelToolTestServices.CreateToolDefinitions().Value;
        var transfer = AIConversationTools.SystemTool(definitions, "transferToLiveAgent", "Transfers.");
        var context = new AICompletionContext();

        // Act
        var offered = await AIConversationTools.AttachForVisitorAsync(registry.Object, ChannelToolTestServices.CreateGate(), context, [transfer], TestContext.Current.CancellationToken);
        var withoutGate = await AIConversationTools.AttachForVisitorAsync(registry.Object, null, new AICompletionContext(), [transfer], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["lookupOrder", "transferToLiveAgent"], offered.Select(entry => entry.Name));
        Assert.Same(offered, context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey]);
        Assert.Empty(withoutGate);
    }

    [Fact]
    public void ASystemTool_CarriesTheRuleItsRegistrationDeclares()
    {
        // Arrange
        var definitions = ChannelToolTestServices.CreateToolDefinitions().Value;

        // Act
        var endCall = AIConversationTools.SystemTool(definitions, "endCall", "Ends the call.");
        var unknown = AIConversationTools.SystemTool(definitions, "notRegistered", "Nothing.");

        // Assert
        Assert.NotNull(endCall?.AccessSubject);
        Assert.True(endCall.AccessSubject.Rule.IsAnonymousSafe);
        Assert.Equal(AIToolKind.Write, endCall.Kind);
        Assert.Null(unknown);
    }

    [Fact]
    public void TimeLimitedAndMockedTools_KeepWhoMayCallThem()
    {
        // Arrange
        var context = new AICompletionContext();
        var entry = Entry("lookupOrder", AIToolAccessRule.SignedInUser);
        entry.CreateAsync = _ => ValueTask.FromResult<Microsoft.Extensions.AI.AITool>(null);
        context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = new List<ToolRegistryEntry> { entry };

        // Act
        var limited = AIConversationTools.LimitRunTime(context, TimeSpan.FromSeconds(1));
        AIConversationTools.Mock(context, new Dictionary<string, string> { ["lookupOrder"] = "{}" });
        var mocked = Assert.IsAssignableFrom<IEnumerable<ToolRegistryEntry>>(context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey]).Single();

        // Assert
        Assert.Same(entry.AccessSubject, Assert.Single(limited).AccessSubject);
        Assert.Same(entry.AccessSubject, mocked.AccessSubject);
        Assert.Equal(AIToolKind.Read, mocked.Kind);
    }

    private static ToolRegistryEntry Entry(string name, AIToolAccessRule rule)
        => new()
        {
            Id = name,
            Name = name,
            Source = ToolRegistryEntrySource.Local,
            Kind = AIToolKind.Read,
            AccessSubject = AIToolAccessSubject.Create(AIToolAccessSubjectType.CodeTool, name, null, rule, AIToolKind.Read),
        };

    [Theory]
    [InlineData("src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Handlers/SmsOmnichannelEventHandler.cs")]
    [InlineData("src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.Tools.cs")]
    [InlineData("src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.Tools.cs")]
    public void TextMessagingAndCallReplies_OfferTheSameVisitorTools(string path)
    {
        // Arrange
        var source = File.ReadAllText(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), path));

        // Assert
        Assert.Contains("AIConversationTools.AttachForVisitorAsync(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("AIConversationTools.AttachAsync(", source, StringComparison.Ordinal);
        Assert.Contains("SetVisitor()", path.Contains("VoiceAgentConversationLoop", StringComparison.Ordinal)
            ? File.ReadAllText(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.Completion.cs"))
            : source, StringComparison.Ordinal);
    }
}
