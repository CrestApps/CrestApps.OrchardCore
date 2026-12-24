using CrestApps.OrchardCore.AgenticCommerce.Feeds;
using CrestApps.OrchardCore.Products.Core.Feeds;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce.Feeds;

/// <summary>
/// The Agent feeds settings page's Push now button pushes through <see cref="AgentFeedPushService"/>. These tests pin
/// what the page did before the code moved there: nothing is pushed when neither the SFTP push nor a feed API is set up,
/// the SFTP push runs only when it is on, and every enabled feed API target with an address is pushed and named, by its
/// name or else its id. No push here reaches a server: each one stops at a missing host or key.
/// </summary>
public sealed class AgentFeedPushServiceTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    private readonly AgentFeedSettings _settings = new();
    private readonly InMemoryDocumentManager<AgentFeedStatusDocument> _status = new();

    /// <summary>
    /// With neither the SFTP push nor a feed API set up, nothing is pushed.
    /// </summary>
    [Fact]
    public async Task PushAsync_WithNothingSetUp_PushesNothing()
    {
        // Arrange
        _settings.FeedApiTargets = [new AcpFeedTarget { Id = "off", BaseUrl = "https://api.example.com", Enabled = false }, new AcpFeedTarget { Id = "no-address", Enabled = true }];

        // Act
        var run = await Service().PushAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.False(run.Pushed);
        Assert.Null(run.Sftp);
        Assert.False(run.HasTargets);
        Assert.Empty(run.Targets);
    }

    /// <summary>
    /// With the SFTP push on, it runs, and its outcome is reported.
    /// </summary>
    [Fact]
    public async Task PushAsync_WithTheSftpPushOn_RunsIt()
    {
        // Arrange
        _settings.Sftp = new AgentFeedSftpSettings { Enabled = true };

        // Act
        var run = await Service().PushAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.True(run.Pushed);
        Assert.NotNull(run.Sftp);
        Assert.False(run.Sftp.Succeeded);
        Assert.Equal("The SFTP host and user name aren't set.", run.Sftp.Message);
        Assert.Empty(run.Targets);
    }

    /// <summary>
    /// Every enabled feed API target with an address is pushed, named by its name or else its id; the others are not.
    /// </summary>
    [Fact]
    public async Task PushAsync_PushesEveryEnabledFeedApiTarget_ByName()
    {
        // Arrange
        _settings.FeedApiTargets =
        [
            new AcpFeedTarget { Id = "chatgpt", Name = "ChatGPT", BaseUrl = "https://api.example.com", Enabled = true },
            new AcpFeedTarget { Id = "unnamed", BaseUrl = "https://other.example.com", Enabled = true },
            new AcpFeedTarget { Id = "off", Name = "Off", BaseUrl = "https://off.example.com", Enabled = false },
        ];

        // Act
        var run = await Service().PushAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.True(run.Pushed);
        Assert.True(run.HasTargets);
        Assert.Null(run.Sftp);
        Assert.Equal([("chatgpt", "ChatGPT"), ("unnamed", "unnamed")], run.Targets.Select(target => (target.TargetId, target.Name)).Order());
        Assert.All(run.Targets, target => Assert.Equal("The feed API key isn't set.", target.Result.Message));
    }

    private AgentFeedPushService Service()
    {
        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<AgentFeedSettings>()).Returns(() => _settings);

        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var clock = Mock.Of<IClock>(value => value.UtcNow == _now);
        var dataProtection = new EphemeralDataProtectionProvider();
        var productFeeds = new Mock<IProductFeedService>();
        productFeeds.Setup(feeds => feeds.GetAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductFeed([], [], _now));

        return new AgentFeedPushService(
            siteService.Object,
            new AgentFeedSftpPusher(siteService.Object, null, _status, SecretServices.Create(dataProtection), clock, NullLogger<AgentFeedSftpPusher>.Instance),
            new AcpFeedPusher(siteService.Object, productFeeds.Object, null, _status, SecretServices.Create(dataProtection), clock, NullLogger<AcpFeedPusher>.Instance));
    }
}
