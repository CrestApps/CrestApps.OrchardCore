using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.AgenticCommerce.Feeds;
using CrestApps.OrchardCore.AI.Agent.RecordTools;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Classifieds;
using CrestApps.OrchardCore.Classifieds.AI;
using CrestApps.OrchardCore.Classifieds.Models;
using CrestApps.OrchardCore.Classifieds.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Marketplace;
using CrestApps.OrchardCore.Marketplace.AI;
using CrestApps.OrchardCore.Marketplace.Drivers;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Products.AI;
using CrestApps.OrchardCore.Products.Feeds;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Agent.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Entities;
using OrchardCore.Settings;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using MarketplaceAIToolsStartup = CrestApps.OrchardCore.Marketplace.AIToolsStartup;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// The sales channel and marketplace tools of M2 (issue #1412): a product's feed details and vendor are saved as their
/// cards save them, an ACP feed target is changed without its key ever passing through the chat, staff change a listing's
/// place and dates, and vendors are written by replaying the vendor editor (never deleted).
/// </summary>
public sealed class SalesChannelsAndMarketplaceToolsTests
{
    [Fact]
    public async Task SetProductFeedDetails_SavesTheCardsValues_InADraft()
    {
        // Arrange
        var harness = new ProductPartToolHarness(nameof(ProductFeedPart));
        using var services = harness.Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SetProductFeedDetailsTool(), services, new()
        {
            ["contentItemId"] = "gadget",
            ["brand"] = "  Acme  ",
            ["gtin"] = "4006381333931",
            ["condition"] = "new",
            ["showToAgents"] = "no",
        }));

        // Assert
        var part = harness.Product.Get<ProductFeedPart>(nameof(ProductFeedPart));

        Assert.Equal("Acme", part.Brand);
        Assert.Equal("4006381333931", part.Gtin);
        Assert.False(part.ShowToAgents);
        Assert.Null(part.AgentCheckout);
        Assert.False(json.GetProperty("published").GetBoolean());
        Assert.Contains("saveDraft", harness.Actions);
    }

    [Theory]
    [InlineData("gtin", "4006381333932", "check digit")]
    [InlineData("condition", "broken", "condition must be")]
    public async Task SetProductFeedDetails_RefusesWhatTheCardRefuses(string name, string value, string expected)
    {
        // Arrange
        var harness = new ProductPartToolHarness(nameof(ProductFeedPart));
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetProductFeedDetailsTool(), services, new() { ["contentItemId"] = "gadget", [name] = value });

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductFeedDetails_RefusesATypeWithoutTheFeedPart_AndACallerWhoMayNotEdit()
    {
        // Arrange
        var withoutPart = new ProductPartToolHarness();
        var withPart = new ProductPartToolHarness(nameof(ProductFeedPart));
        using var first = withoutPart.Build();
        using var second = withPart.Build(authorize: (permission, _) => permission.Name != CommonPermissions.EditContent.Name);
        using var anonymous = withPart.Build(signedIn: false);

        // Act
        var noPart = await AgentToolTestContext.InvokeAsync(new SetProductFeedDetailsTool(), first, new() { ["contentItemId"] = "gadget", ["brand"] = "Acme" });
        var notAllowed = await AgentToolTestContext.InvokeAsync(new SetProductFeedDetailsTool(), second, new() { ["contentItemId"] = "gadget", ["brand"] = "Acme" });
        var notSignedIn = await AgentToolTestContext.InvokeAsync(new SetProductFeedDetailsTool(), anonymous, new() { ["contentItemId"] = "gadget", ["brand"] = "Acme" });

        // Assert
        Assert.Contains("has no Product feed part", noPart, StringComparison.Ordinal);
        Assert.Equal(ProductsAIToolBase.NotAllowedMessage, notAllowed);
        Assert.Equal(ProductsAIToolBase.NotAllowedMessage, notSignedIn);
        Assert.Empty(withPart.Actions);
    }

    [Fact]
    public async Task SetProductVendor_SetsAndClearsTheVendor()
    {
        // Arrange
        var harness = new ProductPartToolHarness(nameof(VendorPart));
        var vendors = new Mock<IVendorStore>();
        vendors.Setup(store => store.FindByIdAsync("v1", It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult(new Vendor { ItemId = "v1", Name = "Potter's Wheel" }));
        using var services = harness.Build(configure: collection => collection.AddSingleton(vendors.Object));

        // Act
        var set = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SetProductVendorTool(), services, new() { ["contentItemId"] = "gadget", ["vendorId"] = "v1" }));
        var vendorAfterSet = harness.Product.Get<VendorPart>(nameof(VendorPart)).VendorId;
        await AgentToolTestContext.InvokeAsync(new SetProductVendorTool(), services, new() { ["contentItemId"] = "gadget", ["vendorId"] = null });

        // Assert
        Assert.Equal("v1", vendorAfterSet);
        Assert.Equal("Potter's Wheel", set.GetProperty("vendor").GetString());
        Assert.Null(harness.Product.Get<VendorPart>(nameof(VendorPart)).VendorId);
    }

    [Fact]
    public async Task SetProductVendor_RefusesAnUnknownVendor_AndACallerWithoutManageMarketplace()
    {
        // Arrange
        var harness = new ProductPartToolHarness(nameof(VendorPart));
        var vendors = new Mock<IVendorStore>();
        using var services = harness.Build(configure: collection => collection.AddSingleton(vendors.Object));
        using var notAllowed = harness.Build(authorize: (permission, _) => permission.Name != MarketplacePermissions.ManageMarketplace.Name, configure: collection => collection.AddSingleton(vendors.Object));

        // Act
        var unknown = await AgentToolTestContext.InvokeAsync(new SetProductVendorTool(), services, new() { ["contentItemId"] = "gadget", ["vendorId"] = "nope" });
        var refused = await AgentToolTestContext.InvokeAsync(new SetProductVendorTool(), notAllowed, new() { ["contentItemId"] = "gadget", ["vendorId"] = "v1" });

        // Assert
        Assert.Contains("no vendor has the id 'nope'", unknown, StringComparison.Ordinal);
        Assert.Equal(MarketplaceAIToolBase.NotAllowedMessage, refused);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetClassifiedListing_ChangesThePlaceAndDates_AndKeepsAnApprovedListingShown()
    {
        // Arrange
        var (listing, contentManager, services) = BuildClassifieds();

        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SetClassifiedListingTool(), services, new()
        {
            ["listingId"] = "listing-1",
            ["place"] = "Seattle",
            ["latitude"] = 47.6062,
            ["longitude"] = -122.3321,
            ["featuredUntil"] = "2026-12-20T09:00",
        }));

        // Assert
        var part = listing.Get<ClassifiedPart>(nameof(ClassifiedPart));

        Assert.Equal("Seattle", part.Place);
        Assert.Equal(47.6062, part.Latitude);
        Assert.NotNull(part.FeaturedUntilUtc);
        Assert.Equal("approved", json.GetProperty("status").GetString());
        contentManager.Verify(manager => manager.PublishAsync(listing), Times.Once);
        services.Dispose();
    }

    [Fact]
    public async Task SetClassifiedListing_RefusesHalfACoordinatePair_AndACallerWithoutModerate()
    {
        // Arrange
        var (listing, contentManager, services) = BuildClassifieds();
        var (_, _, notAllowed) = BuildClassifieds((permission, _) => permission.Name != ClassifiedsPermissions.ModerateClassifieds.Name);

        // Act
        var half = await AgentToolTestContext.InvokeAsync(new SetClassifiedListingTool(), services, new() { ["listingId"] = "listing-1", ["latitude"] = 47.6 });
        var refused = await AgentToolTestContext.InvokeAsync(new SetClassifiedListingTool(), notAllowed, new() { ["listingId"] = "listing-1", ["place"] = "Seattle" });

        // Assert
        Assert.StartsWith("Nothing was changed", half, StringComparison.Ordinal);
        Assert.Equal(ClassifiedsAIToolBase.NotAllowedMessage, refused);
        Assert.Equal("Denver", listing.Get<ClassifiedPart>(nameof(ClassifiedPart)).Place);
        contentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
        services.Dispose();
        notAllowed.Dispose();
    }

    [Fact]
    public async Task SaveAgentFeedTarget_AddsATargetOff_AndNeverTakesAKey()
    {
        // Arrange
        var site = new SiteSettings();
        using var services = BuildFeeds(site);

        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveAgentFeedTargetTool(), services, new()
        {
            ["name"] = "ChatGPT",
            ["baseUrl"] = "https://api.example.com/acp",
            ["targetCountry"] = "us",
        }));

        // Assert
        // Read the persisted settings as a fresh request would. The mock site service does not invalidate the settings cache.
        var saved = new SiteSettings { Properties = site.Properties.DeepClone().AsObject() };
        var target = Assert.Single(saved.GetOrCreate<AgentFeedSettings>().FeedApiTargets);

        Assert.False(target.Enabled);
        Assert.Equal("US", target.TargetCountry);
        Assert.False(json.GetProperty("hasKey").GetBoolean());
        Assert.False(json.TryGetProperty("bearerToken", out _));
    }

    [Theory]
    [InlineData("""{ "baseUrl": "http://api.example.com/acp" }""", "https address")]
    [InlineData("""{ "baseUrl": "https://api.example.com/acp", "enabled": true }""", "key is entered on the Agent feeds settings page")]
    [InlineData("""{ "baseUrl": "https://api.example.com/acp", "bearerToken": "secret" }""", "is not an argument")]
    public async Task SaveAgentFeedTarget_RefusesWhatThePageRefuses(string arguments, string expected)
    {
        // Arrange
        var site = new SiteSettings();
        using var services = BuildFeeds(site);
        var values = JsonNode.Parse(arguments).AsObject().ToDictionary(pair => pair.Key, pair => (object)pair.Value?.DeepClone());

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveAgentFeedTargetTool(), services, values);

        // Assert
        Assert.StartsWith("Nothing was", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(site.As<AgentFeedSettings>()?.FeedApiTargets ?? []);
    }

    [Fact]
    public async Task SaveAgentFeedTarget_ChangesATarget_KeepingItsKey_AndRemovesOne()
    {
        // Arrange
        var site = new SiteSettings();
        site.Put(new AgentFeedSettings { FeedApiTargets = [new AcpFeedTarget { Id = "t1", Name = "Old", BaseUrl = "https://api.example.com/acp", BearerToken = "protected-key", Enabled = true }] });
        using var services = BuildFeeds(site);

        // Act
        await AgentToolTestContext.InvokeAsync(new SaveAgentFeedTargetTool(), services, new() { ["targetId"] = "t1", ["name"] = "ChatGPT", ["currency"] = "usd" });
        var changed = site.As<AgentFeedSettings>().FeedApiTargets.Single();
        await AgentToolTestContext.InvokeAsync(new SaveAgentFeedTargetTool(), services, new() { ["targetId"] = "t1", ["remove"] = true });

        // Assert
        Assert.Equal("ChatGPT", changed.Name);
        Assert.Equal("USD", changed.Currency);
        Assert.Equal("protected-key", changed.BearerToken);
        Assert.True(changed.Enabled);
        Assert.Empty(site.As<AgentFeedSettings>().FeedApiTargets);
    }

    [Fact]
    public async Task VendorKind_IsWritable_ThroughTheVendorEditor_AndNeverDeleted()
    {
        // Arrange
        var stored = new List<Vendor>();
        var vendors = new Mock<IVendorStore>();
        vendors.Setup(store => store.CreateAsync(It.IsAny<Vendor>(), It.IsAny<CancellationToken>())).Callback((Vendor vendor, CancellationToken _) => stored.Add(vendor)).Returns(ValueTask.CompletedTask);
        vendors.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns((string id, CancellationToken _) => ValueTask.FromResult(stored.FirstOrDefault(vendor => vendor.ItemId == id)));
        var users = new Mock<IUserService>();
        users.Setup(service => service.GetUserAsync("maria")).ReturnsAsync(new User { UserId = "u-maria", UserName = "maria" });
        using var services = BuildVendorKind(vendors.Object, users.Object);

        // Act
        var saved = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "vendor",
            ["values"] = JsonNode.Parse("""{ "Name": "Potter's Wheel", "UserNames": "maria", "CommissionPercent": "12.5", "Country": "us" }"""),
        });
        var refused = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "vendor",
            ["values"] = JsonNode.Parse("""{ "Name": "Ghost", "UserNames": "nobody" }"""),
        });
        var deleted = await AgentToolTestContext.InvokeAsync(new DeleteRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "vendor",
            ["ids"] = new[] { stored[0].ItemId },
        });

        // Assert
        var vendor = Assert.Single(stored);

        Assert.Contains("\"saved\":true", saved);
        Assert.Equal(12.5m, vendor.CommissionPercent);
        Assert.Equal(["u-maria"], vendor.UserIds);
        Assert.Equal("US", vendor.Country);
        Assert.Contains("There's no user named nobody", refused, StringComparison.Ordinal);
        Assert.Contains("never deleted", deleted, StringComparison.Ordinal);
    }

    private static (ContentItem Listing, Mock<IContentManager> ContentManager, ServiceProvider Services) BuildClassifieds(Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize = null)
    {
        var listing = new ContentItem { ContentItemId = "listing-1", ContentType = "Listing", DisplayText = "Bike" };
        listing.Weld(new ClassifiedPart { Status = ClassifiedStatus.Approved, Place = "Denver" });

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync("listing-1", It.IsAny<VersionOptions>())).ReturnsAsync(listing);
        contentManager.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>())).Returns(Task.CompletedTask);
        contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).ReturnsAsync(true);

        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        services.AddSingleton(contentManager.Object);
        services.AddSingleton(new ClassifiedService(
            contentManager.Object,
            new Mock<IContentDefinitionManager>().Object,
            Mock.Of<global::YesSql.ISession>(),
            Mock.Of<ICommerceEmailSender>(),
            Mock.Of<global::OrchardCore.Modules.IClock>(),
            new PassThroughStringLocalizer<ClassifiedService>(),
            Mock.Of<IUserService>(),
            Mock.Of<ISiteService>()));

        return (listing, contentManager, services.BuildServiceProvider());
    }

    private static ServiceProvider BuildFeeds(ISite site)
    {
        var services = AgentToolTestContext.CreateServices();
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.LoadSiteSettingsAsync()).ReturnsAsync(site);
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(value => value.EnvironmentName).Returns(Environments.Production);

        services.AddLogging();
        services.AddLocalization();
        services.AddSingleton(siteService.Object);
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton(environment.Object);
        services.AddScoped<AcpFeedTargetRules>();

        return services.BuildServiceProvider();
    }

    private static ServiceProvider BuildVendorKind(IVendorStore vendors, IUserService users)
    {
        var services = AgentToolTestContext.CreateServices();

        services.AddLogging();
        services.AddLocalization();
        services.AddMvcCore().AddDataAnnotations();
        services.AddEditorDisplayManagement();
        services.AddScoped<AIRecordScopeChanges>();
        services.AddSingleton(vendors);
        services.AddSingleton(users);
        services.AddScoped<VendorRules>();
        services.AddSingleton<global::OrchardCore.Modules.IClock>(new CrestApps.OrchardCore.Tests.Taxation.Fakes.TestClock(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));
        services.AddScoped<IDisplayDriver<Vendor>, VendorEditDisplayDriver>();

        new MarketplaceAIToolsStartup(new RecordTestLocalizer<MarketplaceAIToolsStartup>()).ConfigureServices(services);

        return services.BuildServiceProvider();
    }
}
