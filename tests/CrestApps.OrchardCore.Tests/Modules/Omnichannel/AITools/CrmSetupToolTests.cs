using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.AI;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.AITools;

/// <summary>
/// The CRM setup additions of issue #1412's part C6: a subject's flow settings, a new activity load of a source and its
/// record kind that only changes a new load, and AI calls queued to several people, each screened on its own.
/// </summary>
public sealed class CrmSetupToolTests
{
    [Fact]
    public async Task SaveSubjectFlowSettings_StoresTheSettingsOnTheSubjectType()
    {
        var harness = new ManagementToolHarness();
        harness.AddSubjectType();
        harness.Campaigns.Items.Add(new OmnichannelCampaign { ItemId = "campaign-1", DisplayText = "Renewals" });
        ContentTypeDefinition stored = null;

        harness.Configure = services =>
        {
            var definitions = new Mock<IContentDefinitionManager>();
            definitions.Setup(manager => manager.GetTypeDefinitionAsync("SalesCall")).ReturnsAsync(harness.ContentTypes["SalesCall"]);
            definitions.Setup(manager => manager.LoadTypeDefinitionAsync("SalesCall")).ReturnsAsync(harness.ContentTypes["SalesCall"]);
            definitions.Setup(manager => manager.StoreTypeDefinitionAsync(It.IsAny<ContentTypeDefinition>()))
                .Callback((ContentTypeDefinition definition) => stored = definition)
                .Returns(Task.CompletedTask);

            services.AddSingleton(definitions.Object);
            services.AddSingleton(Options.Create(new ActivityChannelOptions()));
            services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
            services.AddScoped<SubjectFlowSettingsRules>();
        };

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveSubjectFlowSettingsTool(), harness.Build(), new Dictionary<string, object>
        {
            ["subjectContentType"] = "SalesCall",
            ["defaultCampaignId"] = "campaign-1",
            ["requireDisposition"] = false,
        }));

        Assert.Equal("campaign-1", result.GetProperty("saved").GetProperty("defaultCampaignId").GetString());
        Assert.NotNull(stored);
        var settings = stored.Parts.Single(part => part.PartDefinition.Name == OmnichannelConstants.ContentParts.OmnichannelSubject).GetSettings<OmnichannelSubjectPartSettings>();
        Assert.Equal("campaign-1", settings.DefaultCampaignId);
        Assert.False(settings.RequireDisposition);
        Assert.Equal(SubjectDirection.Outbound, settings.Direction);
    }

    [Fact]
    public async Task SaveSubjectFlowSettings_RefusesAnInboundSubjectWithoutAChannel()
    {
        var harness = new ManagementToolHarness();
        harness.AddSubjectType();
        var definitions = new Mock<IContentDefinitionManager>();

        harness.Configure = services =>
        {
            definitions.Setup(manager => manager.GetTypeDefinitionAsync("SalesCall")).ReturnsAsync(harness.ContentTypes["SalesCall"]);
            services.AddSingleton(definitions.Object);
            services.AddSingleton(Options.Create(new ActivityChannelOptions()));
            services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
            services.AddScoped<SubjectFlowSettingsRules>();
        };

        var result = await AgentToolTestContext.InvokeAsync(new SaveSubjectFlowSettingsTool(), harness.Build(), new Dictionary<string, object>
        {
            ["subjectContentType"] = "SalesCall",
            ["direction"] = "Inbound",
        });

        Assert.Equal("Nothing was saved: A channel is required for inbound subjects.", result);
        definitions.Verify(manager => manager.StoreTypeDefinitionAsync(It.IsAny<ContentTypeDefinition>()), Times.Never);
    }

    [Fact]
    public async Task ActivityBatchKind_ChangesOnlyANewLoad()
    {
        var batches = new FakeCatalogManager<OmnichannelActivityBatch>();
        batches.Items.Add(new OmnichannelActivityBatch { ItemId = "batch-1", Source = ActivitySources.Manual, Status = OmnichannelActivityBatchStatus.Loaded });
        batches.Items.Add(new OmnichannelActivityBatch { ItemId = "batch-2", Source = ActivitySources.Manual, Status = OmnichannelActivityBatchStatus.New });

        var services = new ServiceCollection();
        services.AddSingleton<ICatalogManager<OmnichannelActivityBatch>>(batches);
        using var provider = services.BuildServiceProvider();

        var loaded = await OmnichannelRecordKinds.ValidateActivityBatchAsync(provider, new OmnichannelActivityBatch { ItemId = "batch-1" }, CancellationToken.None);
        var fresh = await OmnichannelRecordKinds.ValidateActivityBatchAsync(provider, new OmnichannelActivityBatch { ItemId = "batch-2", Source = ActivitySources.Manual }, CancellationToken.None);
        var unknown = await OmnichannelRecordKinds.ValidateActivityBatchAsync(provider, new OmnichannelActivityBatch(), CancellationToken.None);

        Assert.False(loaded.Succeeded);
        Assert.Contains("already loaded", loaded.Errors.Single().ErrorMessage);
        Assert.True(fresh.Succeeded);
        Assert.False(unknown.Succeeded);
        Assert.Contains("saveActivityBatch", unknown.Errors.Single().ErrorMessage);
    }

    [Fact]
    public async Task SaveActivityBatch_CreatesAnEmptyLoadOfASource()
    {
        var harness = new OmnichannelToolHarness();

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveActivityBatchTool(), WithSources(harness), new Dictionary<string, object>
        {
            ["source"] = ActivitySources.Manual,
            ["displayText"] = "December calls",
        }));

        Assert.Equal("created", result.GetProperty("saved").GetString());
        var batch = Assert.Single(harness.Batches.Created);
        Assert.Equal(ActivitySources.Manual, batch.Source);
        Assert.Equal("December calls", batch.DisplayText);
    }

    [Fact]
    public async Task SaveActivityBatch_RefusesASourceNoFeatureAdds()
    {
        var harness = new OmnichannelToolHarness();

        var result = await AgentToolTestContext.InvokeAsync(new SaveActivityBatchTool(), WithSources(harness), new Dictionary<string, object>
        {
            ["source"] = "Carrier pigeon",
            ["displayText"] = "December calls",
        });

        Assert.StartsWith("Nothing was saved: give cloneFromId to copy a load, or source to create one:", result);
        Assert.Empty(harness.Batches.Created);
    }

    [Fact]
    public async Task StartAIActivity_QueuesEachRecipientAndRefusesTheOneWhoOptedOut()
    {
        var harness = new ManagementToolHarness();
        harness.OptedOutAddresses.Add("+15550102031");

        var response = await AgentToolTestContext.InvokeAsync(new StartAIActivityTool(), harness.Build(), new Dictionary<string, object>
        {
            ["channel"] = "call",
            ["aiProfileId"] = "profile-1",
            ["recipients"] = new[]
            {
                new Dictionary<string, object> { ["to"] = "+15550102030" },
                new Dictionary<string, object> { ["to"] = "+15550102031" },
            },
            ["variables"] = new Dictionary<string, object> { ["appointmentTime"] = "Tuesday 10:00" },
        });

        Assert.StartsWith("{", response.ToString());
        var result = AgentToolTestContext.ReadJson(response);
        Assert.Single(result.GetProperty("activities").EnumerateArray());
        var refused = Assert.Single(result.GetProperty("refused").EnumerateArray());
        Assert.Equal("+15550102031", refused.GetProperty("to").GetString());
        Assert.Single(harness.CreatedActivities);
    }

    // The harness's services with the activity load sources the Manual and Dialer features add.
    private static SourcesServiceProvider WithSources(OmnichannelToolHarness harness)
    {
        var inner = harness.Build();
        var sources = new ActivityBatchSourceOptions();
        sources.AddSource(ActivitySources.Manual);

        return new SourcesServiceProvider(inner, Options.Create(sources));
    }

    private sealed class SourcesServiceProvider : IServiceProvider
    {
        private readonly IServiceProvider _inner;
        private readonly IOptions<ActivityBatchSourceOptions> _sources;

        public SourcesServiceProvider(IServiceProvider inner, IOptions<ActivityBatchSourceOptions> sources)
        {
            _inner = inner;
            _sources = sources;
        }

        public object GetService(Type serviceType)
            => serviceType == typeof(IOptions<ActivityBatchSourceOptions>) ? _sources : _inner.GetService(serviceType);
    }
}
