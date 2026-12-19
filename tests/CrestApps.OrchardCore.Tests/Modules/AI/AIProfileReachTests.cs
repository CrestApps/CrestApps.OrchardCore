using CrestApps.Core;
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
    public async Task SubjectFlows_ReportAnInboundFlowAnsweredByTheProfile()
    {
        // Arrange
        var flows = new Mock<ISubjectFlowSettingsService>();
        flows.Setup(service => service.GetConfiguredFlowSettingsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SubjectFlowSettings { SubjectContentType = "SmsSupport", Channel = "SMS", Direction = SubjectDirection.Inbound, ProfileId = "bot" },
            new SubjectFlowSettings { SubjectContentType = "Reminder", Channel = "SMS", Direction = SubjectDirection.Outbound, ProfileId = "bot" },
        ]);
        var provider = new SubjectFlowAIProfileReachProvider(flows.Object);

        // Act
        var reach = await provider.GetReachAsync(new AIProfile { ItemId = "bot" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("SmsSupport", Assert.Single(reach));
    }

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
            provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>(),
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
