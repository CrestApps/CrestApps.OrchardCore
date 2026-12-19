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
            new ToolRegistryEntry { Id = "lookupOrder", Name = "lookupOrder", Source = ToolRegistryEntrySource.Local },
            new ToolRegistryEntry { Id = "refundOrder", Name = "refundOrder", Source = ToolRegistryEntrySource.Local },
        ]);
        var evaluator = new Mock<IAIToolAccessEvaluator>();
        evaluator.Setup(access => access.IsAuthorizedAsync(It.Is<System.Security.Claims.ClaimsPrincipal>(user => !user.Identity.IsAuthenticated), "lookupOrder")).ReturnsAsync(true);
        var context = new AICompletionContext();

        // Act
        var offered = await AIConversationTools.AttachForVisitorAsync(registry.Object, evaluator.Object, context, [AIConversationTools.SystemTool("transferToLiveAgent", "Transfers.")], TestContext.Current.CancellationToken);
        var withoutEvaluator = await AIConversationTools.AttachForVisitorAsync(registry.Object, null, new AICompletionContext(), [AIConversationTools.SystemTool("transferToLiveAgent", "Transfers.")], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["lookupOrder", "transferToLiveAgent"], offered.Select(entry => entry.Name));
        Assert.Same(offered, context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey]);
        Assert.Equal(["transferToLiveAgent"], withoutEvaluator.Select(entry => entry.Name));
    }

    [Theory]
    [InlineData("src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Handlers/SmsOmnichannelEventHandler.cs")]
    [InlineData("src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.Tools.cs")]
    public void TextAndMessagingReplies_OfferTheSameVisitorTools(string path)
    {
        // Arrange
        var source = File.ReadAllText(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), path));

        // Assert
        Assert.Contains("AIConversationTools.AttachForVisitorAsync(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("AIConversationTools.AttachAsync(", source, StringComparison.Ordinal);
        Assert.Contains("SetVisitor()", source, StringComparison.Ordinal);
    }
}
