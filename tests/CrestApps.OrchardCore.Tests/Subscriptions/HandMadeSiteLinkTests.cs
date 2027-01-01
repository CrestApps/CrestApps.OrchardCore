using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// A site an operator created by hand is linked to the subscription it was sold with, so it is suspended when the customer
/// stops paying. A tenant that only has the job's name, or belongs to another purchase, is never linked.
/// </summary>
public sealed class HandMadeSiteLinkTests
{
    private const string StoreHost = "store.example";

    private readonly TenantProvisioningJob _job = new() { ItemId = "job-1", TenantName = "bluebird", CheckoutSessionId = "session-1", SiteUrl = "https://store.example/bluebird" };
    private readonly Subscription _subscription = new() { ItemId = "sub-1", Status = SubscriptionStatus.Active, CurrentPeriodEndUtc = new DateTime(2027, 12, 1, 0, 0, 0, DateTimeKind.Utc) };

    [Theory]
    [InlineData("https://store.example/bluebird", "bluebird", null)]
    [InlineData("https://store.example/bluebird/", "bluebird", null)]
    [InlineData("/bluebird", "bluebird", null)]
    [InlineData("https://bluebird.example.com", null, "bluebird.example.com")]
    [InlineData("https://bluebird.example.com/", null, "www.example.com,bluebird.example.com:443")]
    public async Task TheSiteAtTheAddress_IsLinked(string siteUrl, string prefix, string host)
    {
        // Arrange
        _job.SiteUrl = siteUrl;

        // Act
        var link = await LinkAsync([Tenant("bluebird", prefix, host)]);

        // Assert
        Assert.Equal(HandMadeSiteLink.Linked, link);

        var entitlement = Assert.Single(_subscription.Entitlements);

        Assert.Equal("bluebird", entitlement.Value);
        Assert.Equal("id-bluebird", entitlement.Data[SubscriptionConstants.EntitlementData.TenantId]);
    }

    /// <summary>
    /// The store answers on more hosts than the one staff work on, and so does a site without a host of its own.
    /// </summary>
    [Theory]
    [InlineData("https://www.store.example/bluebird", HandMadeSiteLink.Linked)]
    [InlineData("https://shop.example/bluebird", HandMadeSiteLink.Linked)]
    [InlineData("https://elsewhere.example/bluebird", HandMadeSiteLink.SiteNotFound)]
    public async Task ASiteWithoutAHost_IsFoundOnEveryHostOfTheStore(string siteUrl, HandMadeSiteLink expected)
    {
        // Arrange
        _job.SiteUrl = siteUrl;

        // Act
        var link = await LinkAsync([Tenant(ShellSettings.DefaultShellName, prefix: null, "store.example,www.store.example"), Tenant("bluebird", "bluebird")]);

        // Assert
        Assert.Equal(expected, link);
    }

    [Fact]
    public async Task ASiteCreatedUnderAnotherName_IsLinkedUnderThatName()
    {
        // Arrange: the name the customer asked for was taken by somebody else's site.
        _job.SiteUrl = "https://store.example/bluebird2";

        // Act
        var link = await LinkAsync([Tenant("bluebird", "bluebird"), Tenant("bluebird2", "bluebird2")]);

        // Assert
        Assert.Equal(HandMadeSiteLink.Linked, link);
        Assert.Equal("bluebird2", _job.TenantName);
        Assert.Equal("bluebird2", Assert.Single(_subscription.Entitlements).Value);
    }

    [Theory]
    [InlineData("https://elsewhere.example/bluebird")]
    [InlineData("https://store.example/missing")]
    [InlineData("bluebird")]
    [InlineData(null)]
    public async Task AnAddressNoTenantAnswersAt_LinksNothing(string siteUrl)
    {
        // Arrange: a tenant has the job's name, which proves nothing.
        _job.SiteUrl = siteUrl;

        // Act
        var link = await LinkAsync([Tenant("bluebird", "bluebird")]);

        // Assert
        Assert.Equal(HandMadeSiteLink.SiteNotFound, link);
        Assert.Empty(_subscription.Entitlements);
    }

    /// <summary>
    /// The site of another purchase isn't linked. When it is disabled, staff aren't told to enable it either: billing can have
    /// suspended it.
    /// </summary>
    [Theory]
    [InlineData(true, true, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    public async Task ASiteOfAnotherPurchase_IsNeverLinked(bool savedByTheOtherJob, bool hasSubscription, bool isDisabled)
    {
        // Arrange
        var tenant = Tenant("bluebird", "bluebird");

        if (isDisabled)
        {
            tenant.AsDisabled();
        }

        TenantProvisioningJob[] others = [];

        if (savedByTheOtherJob)
        {
            tenant[SubscriptionConstants.ProvisioningJobSetting] = "job-2";
        }
        else
        {
            others = [new TenantProvisioningJob { ItemId = "job-2", TenantName = "bluebird", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) }];
        }

        // Act
        var link = await LinkAsync([tenant], others, hasSubscription);

        // Assert
        Assert.Equal(hasSubscription ? HandMadeSiteLink.SiteNotFound : HandMadeSiteLink.NoSubscription, link);
        Assert.Empty(_subscription.Entitlements);
    }

    [Fact]
    public async Task ASiteSoldWithoutASubscription_HasNothingToLink()
        => Assert.Equal(HandMadeSiteLink.NoSubscription, await LinkAsync([Tenant("bluebird", "bluebird")], hasSubscription: false));

    /// <summary>
    /// Staff may leave the address empty for the site the job saved itself. The customer gets one to open it all the same: the
    /// one the site has now, also when it was bought with another.
    /// </summary>
    [Theory]
    [InlineData(true, "bluebird", null, "/bluebird")]
    [InlineData(false, "bluebird", null, "/bluebird")]
    [InlineData(true, "bakery", null, "/bakery")]
    [InlineData(false, null, "bakery.example", "https://bakery.example")]
    public async Task TheJobsOwnSite_GetsItsAddress_WhenNoneWasTyped(bool hasSubscription, string prefix, string host, string expected)
    {
        // Arrange
        _job.SiteUrl = null;
        _job.Prefix = "bluebird";
        var tenant = Tenant("bluebird", prefix, host);
        tenant[SubscriptionConstants.ProvisioningJobSetting] = _job.ItemId;

        // Act
        var link = await LinkAsync([tenant], hasSubscription: hasSubscription);

        // Assert
        Assert.Equal(hasSubscription ? HandMadeSiteLink.Linked : HandMadeSiteLink.NoSubscription, link);
        Assert.Equal(expected, _job.SiteUrl);
    }

    /// <summary>
    /// The customer sees the site as ready, so staff are told that it is off, whether it has a subscription or not.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASiteThatIsDisabled_IsReportedSo(bool hasSubscription)
        => Assert.Equal(HandMadeSiteLink.SiteDisabled, await LinkAsync([Tenant("bluebird", "bluebird").AsDisabled()], hasSubscription: hasSubscription));

    private static ShellSettings Tenant(string name, string prefix, string host = null)
    {
        var tenant = new ShellSettings { Name = name, RequestUrlPrefix = prefix, RequestUrlHost = host }.AsRunning();

        tenant.VersionId = "id-" + name;

        return tenant;
    }

    private Task<HandMadeSiteLink> LinkAsync(ShellSettings[] tenants, TenantProvisioningJob[] otherJobs = null, bool hasSubscription = true)
    {
        var subscriptions = new Mock<ISubscriptionManager>();
        subscriptions.Setup(manager => manager.GetByCheckoutSessionAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(hasSubscription ? [_subscription] : []);

        var shellHost = new Mock<IShellHost>();
        shellHost.Setup(host => host.GetAllSettings()).Returns(tenants);
        shellHost.Setup(host => host.TryGetSettings(It.IsAny<string>(), out It.Ref<ShellSettings>.IsAny))
            .Returns((string name, out ShellSettings settings) =>
            {
                settings = tenants.FirstOrDefault(tenant => tenant.Name == name);

                return settings is not null;
            });

        var followUp = new TenantProvisioningFollowUp(
            subscriptions.Object,
            new InMemoryTenantProvisioningJobStore([_job, .. otherJobs ?? []]),
            shellHost.Object,
            Mock.Of<IShellSettingsManager>(),
            Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc)),
            [],
            [],
            null,
            TestSiteSettings.WithBaseUrl("https://shop.example/"),
            NullLogger<TenantProvisioningFollowUp>.Instance);

        return followUp.GrantHandMadeEntitlementAsync(_job, StoreHost, TestContext.Current.CancellationToken);
    }
}
