using System.Security.Claims;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Tests.Architecture;
using Microsoft.AspNetCore.Http;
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
    [InlineData("src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Handlers/SmsOmnichannelEventHandler.Tools.cs")]
    [InlineData("src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.Tools.cs")]
    [InlineData("src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.Tools.cs")]
    public void TextMessagingAndCallReplies_OfferTheSameVisitorTools(string path)
    {
        // Arrange
        var source = File.ReadAllText(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), path));

        // Assert
        Assert.Contains("AIConversationTools.AttachForVisitorAsync(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("AIConversationTools.AttachAsync(", source, StringComparison.Ordinal);
        var turnPath = path.Contains("VoiceAgentConversationLoop", StringComparison.Ordinal)
            ? "src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.Completion.cs"
            : path.Contains("AutomatedConversationHandler", StringComparison.Ordinal)
                ? "src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.Compose.cs"
                : "src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Handlers/SmsOmnichannelEventHandler.cs";
        var turnSource = File.ReadAllText(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), turnPath));

        // A visitor scope, not the user setter: a scope opened around the turn would win over the setter.
        Assert.Contains("BeginVisitorScope()", turnSource, StringComparison.Ordinal);
        Assert.DoesNotContain("SetVisitor()", turnSource, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that a realtime voice call runs its tools for the person on the line: the visitor scope is opened in the
    /// method that runs the call, before the model's session opens, and held for the whole call, so whoever started the
    /// call (a staff member, a campaign, a service identity) is never the caller of the call's tools.
    /// </summary>
    [Fact]
    public void ARealtimeVoiceCall_RunsItsToolsAsAVisitor_FromBeforeTheSessionOpens()
    {
        // Arrange
        var root = ProjectReferenceRulesTests.FindRepositoryRoot();
        var runner = File.ReadAllText(Path.Combine(root, "src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeVoiceConversationRunner.cs"));
        var run = runner[runner.IndexOf("private async Task<bool> RunCoreAsync(", StringComparison.Ordinal)..];
        run = run[..run.IndexOf("private async Task<(IContactCenterVoiceMediaSession Media", StringComparison.Ordinal)];

        var loop = File.ReadAllText(Path.Combine(root, "src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.Completion.cs"));

        // Act
        var visitorAt = run.IndexOf("using var visitorScope = _userAccessor.BeginVisitorScope();", StringComparison.Ordinal);
        var voicePathAt = run.IndexOf("using var callPath = AIToolCallPath.Begin(AIToolCallPath.Voice);", StringComparison.Ordinal);
        var sessionAt = run.IndexOf("OpenSessionMeasuredAsync(", StringComparison.Ordinal);

        // Assert: the tools run as a visitor, and are audited as a voice call's, in both voice runners.
        Assert.InRange(visitorAt, 0, sessionAt);
        Assert.InRange(voicePathAt, 0, sessionAt);
        Assert.DoesNotContain("SetVisitor()", runner, StringComparison.Ordinal);
        Assert.Contains("using var visitorScope = _userAccessor.BeginVisitorScope();\n        using var callPath = AIToolCallPath.Begin(AIToolCallPath.Voice);", loop.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that the automated reply opens its scopes in the method that runs the completion, before it, and that the
    /// helper that builds the request opens none: a scope opened inside an async helper ends when the helper returns, so
    /// the tools would run for whoever started the reply.
    /// </summary>
    [Fact]
    public void TheAutomatedReply_OpensItsScopesWhereTheCompletionRuns()
    {
        // Arrange
        var root = ProjectReferenceRulesTests.FindRepositoryRoot();
        var handler = File.ReadAllText(Path.Combine(root, "src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.Compose.cs"));
        var helper = File.ReadAllText(Path.Combine(root, "src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.Tools.cs"));
        var compose = handler[handler.IndexOf("private async Task<string> ComposeAsync(", StringComparison.Ordinal)..];

        // Assert
        Assert.InRange(compose.IndexOf("BeginVisitorScope()", StringComparison.Ordinal), 0, compose.IndexOf("_completionService.CompleteAsync(", StringComparison.Ordinal));
        Assert.InRange(compose.IndexOf("AIInvocationScope.Begin()", StringComparison.Ordinal), 0, compose.IndexOf("_completionService.CompleteAsync(", StringComparison.Ordinal));
        Assert.DoesNotContain("BeginVisitorScope", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("Scope.Begin(", helper, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies why the scopes are opened where the completion runs: a visitor scope opened there is the caller of a tool
    /// that runs after later awaits, over a service identity's scope around the turn, while one opened inside an async
    /// helper is gone once the helper returns.
    /// </summary>
    [Fact]
    public async Task AVisitorScope_ReachesTheToolsOnlyWhenOpenedWhereTheyRun()
    {
        // Arrange
        var accessor = new UserAccessor(new HttpContextAccessor());
        var service = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "service")], "AIService"));

        using (accessor.BeginScope(service))
        {
            // Act: opened inside an async helper.
            await OpenInAHelperAsync(accessor);
            var afterHelper = await CallToolAsync(accessor);

            // Act: opened where the tool runs.
            bool whereItRuns;

            using (accessor.BeginVisitorScope())
            {
                whereItRuns = await CallToolAsync(accessor);
            }

            // Assert
            Assert.False(afterHelper);
            Assert.True(whereItRuns);
        }

        static async Task OpenInAHelperAsync(UserAccessor accessor)
        {
            await Task.Yield();
            accessor.BeginVisitorScope();
        }

        static async Task<bool> CallToolAsync(UserAccessor accessor)
        {
            await Task.Yield();

            return AIToolCaller.FromPrincipal(accessor.User).IsVisitor;
        }
    }

    /// <summary>
    /// Verifies that the visitor scope of a text or call turn wins over a scope opened around it, such as a service
    /// identity's, so the turn's tools are checked for a visitor, and that the outer caller comes back when it ends;
    /// setting the user instead would have left the outer scope's principal in force.
    /// </summary>
    [Fact]
    public void AVisitorScope_WinsOverAScopeAroundIt()
    {
        // Arrange
        var accessor = new UserAccessor(new HttpContextAccessor());
        var service = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "service")], "AIService"));

        using (accessor.BeginScope(service))
        {
            // Act
            using (accessor.BeginVisitorScope())
            {
                // Assert
                Assert.True(AIToolCaller.FromPrincipal(accessor.User).IsVisitor);
            }

            Assert.Same(service, accessor.User);

            accessor.SetVisitor();

            Assert.Same(service, accessor.User);
        }
    }
}
