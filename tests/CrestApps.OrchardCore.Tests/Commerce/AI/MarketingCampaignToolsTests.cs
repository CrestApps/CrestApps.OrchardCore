using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Consent.Unsubscribe;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.Marketing;
using CrestApps.OrchardCore.Marketing.AI;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Fluid;
using Fluid.Values;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Liquid;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// The campaign writing tools need Manage marketing: <c>saveMarketingCampaign</c> creates a draft or changes a draft or
/// scheduled one with the campaign editor's rules (a scheduled one becomes a draft again, a sent one is refused, a mailing
/// list only for someone who may send to lists), <c>previewMarketingCampaign</c> renders it for a made-up recipient and
/// returns Liquid errors, and <c>getCampaignAudience</c> counts the audience without returning an address.
/// </summary>
public sealed class MarketingCampaignToolsTests
{
    private static readonly DateTime _now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private readonly Segment _segment = new()
    {
        ItemId = "segment-1",
        Name = "Lapsed buyers",
        Rules = new SegmentRules { LastOrderAtLeastDaysAgo = 90 },
    };

    private readonly Campaign _campaign = new()
    {
        ItemId = "campaign-1",
        Name = "Win back",
        AudienceKind = CampaignAudienceKinds.Segment,
        SegmentId = "segment-1",
        Subject = "We miss you",
        Body = "<p>Hi {{ Customer.FirstName }}</p>",
        Status = CampaignStatus.Draft,
        SenderAddress = MarketingMessagingDoubles.SenderAddress,
    };

    private readonly List<Campaign> _created = [];
    private readonly Mock<ICampaignStore> _campaigns = new();
    private readonly Mock<ISegmentStore> _segments = new();
    private readonly Mock<ICustomerPurchasesStore> _purchases = new();
    private readonly Mock<ICustomerStore> _customers = new();
    private readonly Mock<ILiquidTemplateManager> _liquid = new();
    private readonly Mock<ISite> _site = new();

    public MarketingCampaignToolsTests()
    {
        _campaigns.Setup(store => store.FindByIdAsync("campaign-1", It.IsAny<CancellationToken>())).ReturnsAsync(_campaign);
        _campaigns.Setup(store => store.CreateAsync(It.IsAny<Campaign>(), It.IsAny<CancellationToken>()))
            .Callback((Campaign campaign, CancellationToken _) => _created.Add(campaign))
            .Returns(ValueTask.CompletedTask);
        _campaigns.Setup(store => store.UpdateAsync(It.IsAny<Campaign>(), It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);
        _segments.Setup(store => store.FindByIdAsync("segment-1", It.IsAny<CancellationToken>())).ReturnsAsync(_segment);
        _purchases.Setup(store => store.CountAsync(It.IsAny<SegmentRules>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(2);
        _purchases.Setup(store => store.ListAsync(It.IsAny<SegmentRules>(), It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SegmentRules _, DateTime _, string afterId, int take, CancellationToken _) => afterId is null && take > 1
                ? [new CustomerPurchases { Id = 1, ItemId = "customer-1" }, new CustomerPurchases { Id = 2, ItemId = "customer-2" }]
                : []);
        _customers.Setup(store => store.FindByIdAsync("customer-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Customer { ItemId = "customer-1", FirstName = "Ann", Email = "ann@example.com", AcceptsMarketing = true, Status = CustomerStatus.Active });
        _customers.Setup(store => store.FindByIdAsync("customer-2", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Customer { ItemId = "customer-2", FirstName = "Bob", Email = "bob@example.com", AcceptsMarketing = false, Status = CustomerStatus.Active });

        IEnumerable<string> noErrors = [];
        IEnumerable<string> errors = ["Unknown tag 'bad'"];
        _liquid.Setup(manager => manager.Validate(It.IsAny<string>(), out noErrors)).Returns(true);
        _liquid.Setup(manager => manager.Validate("{% bad %}", out errors)).Returns(false);
        _liquid.Setup(manager => manager.RenderStringAsync(It.IsAny<string>(), It.IsAny<TextEncoder>(), It.IsAny<object>(), It.IsAny<IEnumerable<KeyValuePair<string, FluidValue>>>()))
            .ReturnsAsync((string template, TextEncoder _, object _, IEnumerable<KeyValuePair<string, FluidValue>> values) =>
                template.Replace("{{ Customer.FirstName }}", values.First(value => value.Key == "Customer").Value.ToObjectValue(new TemplateContext()) is CampaignCustomer customer ? customer.FirstName : string.Empty, StringComparison.Ordinal));

        _site.Setup(site => site.BaseUrl).Returns("https://shop.example.com");
        _site.Setup(site => site.SiteName).Returns("Shop");
        _site.Setup(site => site.GetOrCreate<CheckoutSettings>()).Returns(new CheckoutSettings { Currency = "USD" });
    }

    public static TheoryData<string> ToolNames => new()
    {
        SaveMarketingCampaignTool.TheName,
        PreviewMarketingCampaignTool.TheName,
        GetCampaignAudienceTool.TheName,
    };

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn_OrLacksManageMarketing(string toolName)
    {
        // Act
        var anonymous = await InvokeAsync(toolName, Build(signedIn: false), new() { ["campaignId"] = "campaign-1" });
        var unauthorized = await InvokeAsync(toolName, Build(authorize: (permission, _) => permission.Name != MarketingPermissions.ManageMarketing.Name), new() { ["campaignId"] = "campaign-1" });

        // Assert
        Assert.Equal(MarketingAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(MarketingAIToolBase.NotAllowedMessage, unauthorized);
        Assert.Empty(_created);
        _campaigns.Verify(store => store.UpdateAsync(It.IsAny<Campaign>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task SaveMarketingCampaign_CreatesADraft_SentFromTheFirstAddress()
    {
        // Act
        var result = await InvokeAsync(SaveMarketingCampaignTool.TheName, Build(), new()
        {
            ["name"] = "Winter sale",
            ["audience"] = "segment",
            ["segmentId"] = "segment-1",
            ["subject"] = "Winter is here",
            ["body"] = "<p>Hello {{ Customer.FirstName }}</p>",
            ["sendAt"] = "2026-12-24T09:00",
        });

        // Assert
        var created = Assert.Single(_created);
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("created").GetBoolean(), result);
        Assert.Equal(CampaignStatus.Draft, created.Status);
        Assert.Equal("Winter sale", created.Name);
        Assert.Equal(CampaignAudienceKinds.Segment, created.AudienceKind);
        Assert.Equal("segment-1", created.SegmentId);
        Assert.Equal(MarketingMessagingDoubles.SenderAddress, created.SenderAddress);
        Assert.Equal(new DateTime(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc), created.ScheduledUtc);
        Assert.Equal(AgentToolTestContext.UserName, created.CreatedBy);
        Assert.Contains("Nothing was sent", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveMarketingCampaign_MakesAScheduledCampaignADraft_KeepingWhatItIsNotGiven()
    {
        // Arrange
        _campaign.Status = CampaignStatus.Scheduled;
        _campaign.ScheduledUtc = new DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc);

        // Act
        var result = await InvokeAsync(SaveMarketingCampaignTool.TheName, Build(), new()
        {
            ["campaignId"] = "campaign-1",
            ["subject"] = "We really miss you",
        });

        // Assert
        Assert.Contains("\"status\":\"draft\"", result, StringComparison.Ordinal);
        Assert.Contains("send it again", result, StringComparison.Ordinal);
        Assert.Equal(CampaignStatus.Draft, _campaign.Status);
        Assert.Equal("We really miss you", _campaign.Subject);
        Assert.Equal("<p>Hi {{ Customer.FirstName }}</p>", _campaign.Body);
        Assert.Equal(new DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc), _campaign.ScheduledUtc);
        _campaigns.Verify(store => store.UpdateAsync(_campaign, It.IsAny<CancellationToken>()), Times.Once());
    }

    [Theory]
    [InlineData(CampaignStatus.Sending)]
    [InlineData(CampaignStatus.Sent)]
    [InlineData(CampaignStatus.Canceled)]
    public async Task SaveMarketingCampaign_RefusesACampaignThatIsNoLongerADraft(CampaignStatus status)
    {
        // Arrange
        _campaign.Status = status;

        // Act
        var result = await InvokeAsync(SaveMarketingCampaignTool.TheName, Build(), new() { ["campaignId"] = "campaign-1", ["subject"] = "Changed" });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Equal("We miss you", _campaign.Subject);
        _campaigns.Verify(store => store.UpdateAsync(It.IsAny<Campaign>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task SaveMarketingCampaign_RefusesAnAddressTheBusinessCantSendFrom_AndNamesTheOnesItCan()
    {
        // Act
        var result = await InvokeAsync(SaveMarketingCampaignTool.TheName, Build(), new() { ["campaignId"] = "campaign-1", ["senderAddress"] = "someone@else.example" });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains(MarketingMessagingDoubles.SenderAddress, result, StringComparison.Ordinal);
        Assert.Equal(MarketingMessagingDoubles.SenderAddress, _campaign.SenderAddress);
    }

    [Theory]
    [InlineData(false, true, "not allowed to send to mailing lists")]
    [InlineData(true, false, "Choose the mailing list")]
    public async Task SaveMarketingCampaign_ToAMailingList_FollowsTheListRules(bool canSend, bool available, string expected)
    {
        // Act
        var result = await InvokeAsync(SaveMarketingCampaignTool.TheName, Build(mailingLists: MailingLists(canSend, available)), new()
        {
            ["campaignId"] = "campaign-1",
            ["audience"] = "mailingList",
            ["mailingListId"] = "list-1",
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Equal(CampaignAudienceKinds.Segment, _campaign.AudienceKind);
    }

    [Fact]
    public async Task SaveMarketingCampaign_ToAnAvailableMailingList_ClearsTheSegment()
    {
        // Act
        var result = await InvokeAsync(SaveMarketingCampaignTool.TheName, Build(mailingLists: MailingLists(canSend: true, available: true)), new()
        {
            ["campaignId"] = "campaign-1",
            ["audience"] = "mailingList",
            ["mailingListId"] = "list-1",
        });

        // Assert
        Assert.Contains("\"audience\":\"mailingList\"", result, StringComparison.Ordinal);
        Assert.Equal(CampaignAudienceKinds.MailingList, _campaign.AudienceKind);
        Assert.Equal("list-1", _campaign.MailingListId);
        Assert.Null(_campaign.SegmentId);
    }

    [Fact]
    public async Task SaveMarketingCampaign_RefusesASendTimeItCantRead()
    {
        // Act
        var result = await InvokeAsync(SaveMarketingCampaignTool.TheName, Build(), new() { ["campaignId"] = "campaign-1", ["sendAt"] = "next Tuesday" });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Null(_campaign.ScheduledUtc);
    }

    [Fact]
    public async Task PreviewMarketingCampaign_RendersForTheMadeUpRecipient_NeverARealCustomer()
    {
        // Act
        var result = await InvokeAsync(PreviewMarketingCampaignTool.TheName, Build(), new() { ["campaignId"] = "campaign-1" });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("rendered").GetBoolean(), result);
        Assert.Contains("Hi Alex", json.GetProperty("html").GetString(), StringComparison.Ordinal);
        Assert.Contains("#unsubscribe", json.GetProperty("html").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Ann", result, StringComparison.Ordinal);
        Assert.DoesNotContain("ann@example.com", result, StringComparison.Ordinal);
        _customers.Verify(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task PreviewMarketingCampaign_ReturnsTheLiquidErrors()
    {
        // Act
        var result = await InvokeAsync(PreviewMarketingCampaignTool.TheName, Build(), new() { ["subject"] = "Hello", ["body"] = "{% bad %}" });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.False(json.GetProperty("rendered").GetBoolean());
        Assert.Equal("Unknown tag 'bad'", json.GetProperty("errors")[0].GetString());
    }

    [Fact]
    public async Task GetCampaignAudience_CountsTheSegment_WithoutAnAddress()
    {
        // Act
        var result = await InvokeAsync(GetCampaignAudienceTool.TheName, Build(), new() { ["campaignId"] = "campaign-1" });

        // Assert
        var segment = AgentToolTestContext.ReadJson(result).GetProperty("segment");

        Assert.Equal(2, segment.GetProperty("customersInSegment").GetInt32());
        Assert.Equal(1, segment.GetProperty("customersWhoCanBeEmailed").GetInt32());
        Assert.DoesNotContain("@example.com", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCampaignAudience_CountsTheMailingListsMembers_WithoutAnAddress()
    {
        // Arrange
        _campaign.AudienceKind = CampaignAudienceKinds.MailingList;
        _campaign.SegmentId = null;
        _campaign.MailingListId = "list-1";

        var source = new Mock<IOutreachAudienceSource>();
        source.SetupGet(value => value.Name).Returns(MailingListsConstants.OutreachAudienceSource);
        source.Setup(value => value.GetPageAsync(It.IsAny<OutreachRun>(), null, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutreachAudiencePage
            {
                Recipients = [new OutreachRecipient { Key = "m1", Address = "one@list.example" }, new OutreachRecipient { Key = "m2", Address = "two@list.example" }],
                NextCursor = "page-2",
            });
        source.Setup(value => value.GetPageAsync(It.IsAny<OutreachRun>(), "page-2", It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutreachAudiencePage { Recipients = [new OutreachRecipient { Key = "m3", Address = "three@list.example" }] });

        // Act
        var result = await InvokeAsync(GetCampaignAudienceTool.TheName, Build(mailingLists: MailingLists(canSend: true, available: true), audienceSource: source.Object), new() { ["campaignId"] = "campaign-1" });

        // Assert
        var list = AgentToolTestContext.ReadJson(result).GetProperty("mailingList");

        Assert.Equal(3, list.GetProperty("subscribedMembers").GetInt32());
        Assert.Equal("Newsletter", list.GetProperty("name").GetString());
        Assert.DoesNotContain("@list.example", result, StringComparison.Ordinal);
        source.Verify(value => value.GetPageAsync(It.Is<OutreachRun>(run => (string)run.Properties[MailingListsConstants.OutreachListIdProperty] == "list-1"), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task GetCampaignAudience_DoesNotCountAMailingList_ForSomeoneWhoMayNotSendToLists()
    {
        // Arrange
        _campaign.AudienceKind = CampaignAudienceKinds.MailingList;
        _campaign.MailingListId = "list-1";

        var source = new Mock<IOutreachAudienceSource>();
        source.SetupGet(value => value.Name).Returns(MailingListsConstants.OutreachAudienceSource);

        // Act
        var result = await InvokeAsync(GetCampaignAudienceTool.TheName, Build(mailingLists: MailingLists(canSend: false, available: true), audienceSource: source.Object), new() { ["campaignId"] = "campaign-1" });

        // Assert
        Assert.Contains("not allowed to send to mailing lists", result, StringComparison.Ordinal);
        source.Verify(value => value.GetPageAsync(It.IsAny<OutreachRun>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null, IOutreachAudienceProvider mailingLists = null, IOutreachAudienceSource audienceSource = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(_site.Object);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        services.AddLogging();
        services.AddLocalization();
        services.AddSingleton(_campaigns.Object);
        services.AddSingleton(_segments.Object);
        services.AddSingleton(siteService.Object);
        services.AddSingleton(clock.Object);
        services.AddSingleton(Mock.Of<YesSqlSession>());
        services.AddSingleton(Create<CampaignService>(
            _campaigns.Object,
            _segments.Object,
            _purchases.Object,
            _customers.Object,
            _liquid.Object,
            siteService.Object,
            clock.Object,
            new PassThroughStringLocalizer<CampaignService>(),
            Mock.Of<IUnsubscribeLinks>(),
            MarketingMessagingDoubles.EndpointManager(),
            Mock.Of<IMessagingConversationService>(),
            Mock.Of<IOutreachEngine>(),
            Array.Empty<IBulkSendCheck>()));
        services.AddScoped<CampaignEditorRules>();
        services.AddScoped<CampaignAudienceService>();

        if (mailingLists is not null)
        {
            services.AddSingleton(mailingLists);
        }

        if (audienceSource is not null)
        {
            services.AddSingleton(audienceSource);
        }

        return services.BuildServiceProvider();
    }

    // The audience provider of the Mailing Lists module, as the campaign page finds it.
    private static IOutreachAudienceProvider MailingLists(bool canSend, bool available)
    {
        var provider = new Mock<IOutreachAudienceProvider>();
        provider.SetupGet(value => value.Name).Returns(MailingListsConstants.OutreachAudienceSource);
        provider.Setup(value => value.CanSendAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(canSend);
        provider.Setup(value => value.FindAsync("list-1", It.IsAny<CancellationToken>())).ReturnsAsync(new OutreachAudienceOption("list-1", "Newsletter", available));

        return provider.Object;
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            SaveMarketingCampaignTool.TheName => new SaveMarketingCampaignTool(),
            PreviewMarketingCampaignTool.TheName => new PreviewMarketingCampaignTool(),
            _ => new GetCampaignAudienceTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }

    // Built from the services it's given, so a dependency these paths don't use is passed as null.
    private static T Create<T>(params object[] services)
    {
        var constructor = typeof(T).GetConstructors(BindingFlags.Public | BindingFlags.Instance).Single();
        var arguments = constructor.GetParameters()
            .Select(parameter => services.FirstOrDefault(service => service is not null && parameter.ParameterType.IsInstanceOfType(service)))
            .ToArray();

        return (T)constructor.Invoke(arguments);
    }
}
