using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Handlers;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Tests.Modules.AI;

public sealed class AIProfileReachTests
{
    [Fact]
    public async Task SavingAProfileCallersWhoAreNotSignedInReach_WithAToolNotSafeForThem_WarnsTheEditor()
    {
        // Arrange
        var notifier = new RecordingNotifier();
        var handler = CreateHandler(notifier, "a browser API key, which is public, may chat with it");
        var profile = CreateProfile("powerfulTool", "safeTool");

        // Act
        await handler.WarnAsync(profile, TestContext.Current.CancellationToken);

        // Assert
        var entry = Assert.Single(notifier.Entries);
        Assert.Equal(NotifyType.Warning, entry.Type);
    }

    [Fact]
    public async Task SavingAProfileOnlySignedInCallersReach_OrWithOnlySafeTools_DoesNotWarn()
    {
        // Arrange
        var notifier = new RecordingNotifier();

        // Act
        await CreateHandler(notifier).WarnAsync(CreateProfile("powerfulTool"), TestContext.Current.CancellationToken);
        await CreateHandler(notifier, "the Anonymous role may chat with it").WarnAsync(CreateProfile("safeTool"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(notifier.Entries);
    }

    [Fact]
    public async Task EntryPoints_ReportAnEnabledEntryPointAnsweredByTheProfile()
    {
        // Arrange
        var entryPoints = new Mock<IContactCenterEntryPointManager>();
        entryPoints.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new ContactCenterEntryPoint { Name = "Main line", TargetType = EntryPointTargetType.AIAgent, TargetAIProfileId = "bot" },
            new ContactCenterEntryPoint { Name = "Closed line", Enabled = false, TargetType = EntryPointTargetType.AIAgent, TargetAIProfileId = "bot" },
            new ContactCenterEntryPoint { Name = "Sales", TargetType = EntryPointTargetType.Queue, TargetAIProfileId = "bot" },
        ]);
        var provider = new EntryPointAIProfileReachProvider(entryPoints.Object);

        // Act
        var reach = await provider.GetReachAsync(new AIProfile { ItemId = "bot" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("Main line", Assert.Single(reach));
    }

    [Fact]
    public async Task SubjectFlowsAndBatches_ReportEveryFlowAndOutboundBatchThatUsesTheProfile()
    {
        // Arrange
        var flows = new Mock<ISubjectFlowSettingsService>();
        flows.Setup(service => service.GetConfiguredFlowSettingsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SubjectFlowSettings { SubjectContentType = "SmsSupport", Channel = "SMS", Direction = SubjectDirection.Inbound, ProfileId = "bot" },
            new SubjectFlowSettings { SubjectContentType = "Reminder", Channel = "SMS", Direction = SubjectDirection.Outbound, ProfileId = "bot" },
        ]);
        var batches = new Mock<ICatalogManager<OmnichannelActivityBatch>>();
        batches.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new OmnichannelActivityBatch { DisplayText = "Renewals", AIProfileId = "bot" },
            new OmnichannelActivityBatch { DisplayText = "Other", AIProfileId = "other" },
        ]);
        var provider = new SubjectFlowAIProfileReachProvider(flows.Object, batches.Object);

        // Act
        var reach = await provider.GetReachAsync(new AIProfile { ItemId = "bot" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(3, reach.Count);
        Assert.Contains(reach, reason => reason.Contains("SmsSupport", StringComparison.Ordinal));
        Assert.Contains(reach, reason => reason.Contains("Reminder", StringComparison.Ordinal));
        Assert.Contains(reach, reason => reason.Contains("Renewals", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NotSafeForVisitors_IncludesConnectionsAndTheToolsOfTheProfilesAgents()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddCoreAITool<StubTool>("powerfulTool").WithTitle("Powerful").Selectable();
        services.AddCoreAITool<StubTool>("safeTool").WithTitle("Safe").AnonymousSafe().Selectable();
        var researcher = CreateProfile("powerfulTool");
        researcher.Name = "researcher";
        var profiles = new Mock<global::CrestApps.Core.AI.Profiles.IAIProfileManager>();
        profiles.Setup(manager => manager.FindByNameAsync("researcher", It.IsAny<CancellationToken>())).ReturnsAsync(researcher);
        services.AddSingleton(profiles.Object);
        var provider = services.BuildServiceProvider();

        var profile = CreateProfile("safeTool");
        profile.Put(new AgentInvocationMetadata { Names = ["researcher"] });
        profile.Properties["AIProfileMcpMetadata"] = new System.Text.Json.Nodes.JsonObject { ["ConnectionIds"] = new System.Text.Json.Nodes.JsonArray("crm") };

        // Act
        var notSafe = await AIProfileReach.GetNotSafeForVisitorsAsync(provider, profile, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("the MCP connection 'crm'", notSafe);
        Assert.Contains("the agent 'researcher', which uses the tool 'powerfulTool'", notSafe);
        Assert.DoesNotContain(notSafe, item => item.Contains("safeTool", StringComparison.Ordinal));
    }

    [Fact]
    public void NotSafeForVisitors_WithoutTheRegisteredTools_CountsEveryTool()
        => Assert.Equal(["the tool 'anyTool'"], AIProfileReach.GetNotSafeForVisitors(CreateProfile("anyTool"), null));

    private static AIProfileReachWarningHandler CreateHandler(INotifier notifier, params string[] reach)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAIProfileReachProvider>(new FixedReachProvider(reach));
        services.AddCoreAITool<StubTool>("powerfulTool").WithTitle("Powerful").Selectable();
        services.AddCoreAITool<StubTool>("safeTool").WithTitle("Safe").AnonymousSafe().Selectable();
        var provider = services.BuildServiceProvider();

        var httpContextAccessor = new Mock<IHttpContextAccessor>();
        httpContextAccessor.Setup(accessor => accessor.HttpContext).Returns(new DefaultHttpContext());

        return new AIProfileReachWarningHandler(
            provider,
            httpContextAccessor.Object,
            notifier,
            new EchoHtmlLocalizer<AIProfileReachWarningHandler>());
    }

    private static AIProfile CreateProfile(params string[] toolNames)
    {
        var profile = new AIProfile { ItemId = "bot", Name = "bot" };
        profile.Put(new FunctionInvocationMetadata { Names = toolNames });

        return profile;
    }

    private sealed class FixedReachProvider : IAIProfileReachProvider
    {
        private readonly string[] _reach;

        public FixedReachProvider(string[] reach)
        {
            _reach = reach;
        }

        public Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(_reach);
    }

    private sealed class StubTool : AIFunction
    {
        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>(null);
    }
}
