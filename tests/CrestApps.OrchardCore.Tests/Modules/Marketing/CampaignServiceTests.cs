using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Commerce;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.Marketing;

/// <summary>
/// The Send button of a campaign's page, which moved from <c>CampaignsAdminController</c> into
/// <see cref="CampaignService.QueueSendAsync"/>. These pin what the page did before the move: with no base URL or no
/// e-mail address to send from nothing more is saved; a campaign whose time is still to come is saved as scheduled; any other is saved
/// as sending, with the time it started.
/// </summary>
public sealed class CampaignServiceTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc);

    private readonly Mock<ICampaignStore> _campaigns = new();
    private bool _hasSenderAddress = true;
    private readonly Mock<ISite> _site = new();

    public CampaignServiceTests()
    {
        _site.Setup(site => site.BaseUrl).Returns("https://shop.example.com");
    }

    /// <summary>
    /// A campaign with no send time, or one already past, is saved as sending, with the time it started.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task QueueSendAsync_WhenTheCampaignIsDue_SavesItAsSending(int? hoursFromNow)
    {
        // Arrange
        var campaign = Draft(hoursFromNow);

        // Act
        var start = await CreateService().QueueSendAsync(campaign, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CampaignSendStart.Sending, start);
        Assert.Equal(CampaignStatus.Sending, campaign.Status);
        Assert.Equal(_now, campaign.StartedUtc);
        _campaigns.Verify(store => store.UpdateAsync(campaign, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A campaign whose send time is still to come is saved as scheduled, and not started.
    /// </summary>
    [Fact]
    public async Task QueueSendAsync_WhenTheSendTimeIsToCome_SavesItAsScheduled()
    {
        // Arrange
        var campaign = Draft(2);

        // Act
        var start = await CreateService().QueueSendAsync(campaign, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CampaignSendStart.Scheduled, start);
        Assert.Equal(CampaignStatus.Scheduled, campaign.Status);
        Assert.Null(campaign.StartedUtc);
        _campaigns.Verify(store => store.UpdateAsync(campaign, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Without the site's base URL, which the unsubscribe link needs, the campaign stays a draft and nothing is saved.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task QueueSendAsync_WhenTheSiteHasNoBaseUrl_SavesNothing(string baseUrl)
    {
        // Arrange
        _site.Setup(site => site.BaseUrl).Returns(baseUrl);
        var campaign = Draft(null);

        // Act
        var start = await CreateService().QueueSendAsync(campaign, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CampaignSendStart.NotConfigured, start);
        Assert.Equal(CampaignStatus.Draft, campaign.Status);
        Assert.Null(campaign.StartedUtc);
        Assert.Empty(_campaigns.Invocations);
    }

    /// <summary>
    /// Without the e-mail address the campaign is sent from, such as one deleted since it was saved, the campaign stays a
    /// draft and nothing is saved.
    /// </summary>
    [Fact]
    public async Task QueueSendAsync_WhenTheSenderAddressIsGone_SavesNothing()
    {
        // Arrange
        _hasSenderAddress = false;
        var campaign = Draft(2);

        // Act
        var start = await CreateService().QueueSendAsync(campaign, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CampaignSendStart.NotConfigured, start);
        Assert.Equal(CampaignStatus.Draft, campaign.Status);
        Assert.Empty(_campaigns.Invocations);
    }

    private CampaignService CreateService()
    {
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(_site.Object);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        // The send uses only the campaigns, the site, the clock and the business's e-mail addresses.
        return new CampaignService(
            _campaigns.Object,
            segments: null,
            purchases: null,
            customers: null,
            liquid: null,
            siteService.Object,
            signedTokenService: null,
            unsubscribeLinks: null,
            clock.Object,
            new PassThroughStringLocalizer<CampaignService>(),
            MarketingMessagingDoubles.EndpointManager(_hasSenderAddress),
            conversationService: null,
            outreachEngine: null,
            progressReader: null,
            bulkSendChecks: [],
            Microsoft.Extensions.Logging.Abstractions.NullLogger<CampaignService>.Instance);
    }

    private static Campaign Draft(int? hoursFromNow)
        => new()
        {
            ItemId = "campaign-1",
            Name = "Winter sale",
            Status = CampaignStatus.Draft,
            SenderAddress = MarketingMessagingDoubles.SenderAddress,
            ScheduledUtc = hoursFromNow is { } hours ? _now.AddHours(hours) : null,
        };
}
