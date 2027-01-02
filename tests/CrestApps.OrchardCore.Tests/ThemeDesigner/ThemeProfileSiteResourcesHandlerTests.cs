using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.Tests.AgenticCommerce;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ThemeProfileSiteResourcesHandlerTests
{
    private readonly ResourceManager _resourceManager = new(Options.Create(new ResourceManagementOptions()), Mock.Of<IFileVersionProvider>());

    // A stylesheet written for one theme is not given to the pages of another. A Layout of the profile that asks for it
    // by name then failed every page after the site's theme changed, because nothing defined the name.
    [Fact]
    public async Task ResolvingAsync_AResourceOfTheProfileThePageIsNotOffered_CanStillBeAskedForByName()
    {
        // Arrange
        var service = await CreateServiceAsync(isPreview: true, Stylesheet("site-theme", themes: "TheBlogTheme"));

        // Act: the page another theme renders, and the profile's template asking for the stylesheet.
        var offered = await service.GetPageResourcesAsync(isAdmin: false, "TheTheme", TestContext.Current.CancellationToken);
        _resourceManager.RegisterResource("stylesheet", "site-theme");
        var written = _resourceManager.GetRequiredResources("stylesheet").ToArray();

        // Assert
        Assert.Empty(offered);
        Assert.Single(written);
    }

    [Theory]
    [InlineData(false, "/appearance-and-styling/published/")]
    [InlineData(true, "/appearance-and-styling/preview/")]
    public async Task ResolvingAsync_AResourceOfTheProfile_TakesThePlaceOfTheSitesOwn(bool isPreview, string expected)
    {
        // Arrange
        var service = await CreateServiceAsync(isPreview, Stylesheet("brand"));

        // Act
        var offered = await service.GetPageResourcesAsync(isAdmin: false, "TheTheme", TestContext.Current.CancellationToken);

        // Assert: the other one of the site's own is still there.
        Assert.Equal(["brand", "site"], offered.Select(entry => entry.Resource.Name).Order(StringComparer.Ordinal));
        Assert.StartsWith(expected, offered.Single(entry => entry.Resource.Name == "brand").Url);
    }

    [Fact]
    public async Task ResolvingAsync_AResourceTheProfileLeavesOut_IsNotOnThePage()
    {
        // Arrange
        var service = await CreateServiceAsync(isPreview: false, new ThemeProfileItem { Kind = ThemeProfileItemKinds.Stylesheet, Name = "brand", Hidden = true });

        // Act & Assert
        Assert.Equal("site", Assert.Single(await service.GetPageResourcesAsync(isAdmin: false, "TheTheme", TestContext.Current.CancellationToken)).Resource.Name);
    }

    // A stylesheet that hides the admin would hide the page that can unpublish it too.
    [Fact]
    public async Task ResolvingAsync_OnThePagesThatManageTheProfiles_KeepsTheSitesOwnInsteadOfTheProfiles()
    {
        // Arrange
        var item = Stylesheet("brand");
        item.Resource.Target = SiteResourceTarget.Everywhere;
        var service = await CreateServiceAsync(isPreview: false, item, leavesAdminAlone: true, siteTarget: SiteResourceTarget.Everywhere);

        // Act
        var offered = await service.GetPageResourcesAsync(isAdmin: true, "TheAdmin", TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain("/appearance-and-styling/", Assert.Single(offered, entry => entry.Resource.Name == "brand").Url, StringComparison.Ordinal);
    }

    // A template of the site that asks for it by name still works there.
    [Fact]
    public async Task ResolvingAsync_OnThePagesThatManageTheProfiles_AResourceOnlyTheProfileHas_CanBeAskedForButIsEmpty()
    {
        // Arrange
        var item = Stylesheet("blank-admin");
        item.Resource.Target = SiteResourceTarget.Admin;
        var service = await CreateServiceAsync(isPreview: false, item, leavesAdminAlone: true);

        // Act
        var offered = await service.GetPageResourcesAsync(isAdmin: true, "TheAdmin", TestContext.Current.CancellationToken);
        _resourceManager.RegisterResource("stylesheet", "blank-admin");

        // Assert
        Assert.Empty(offered);
        Assert.Single(_resourceManager.GetRequiredResources("stylesheet"));
    }

    private static ThemeProfileItem Stylesheet(string name, params string[] themes)
        => new()
        {
            Kind = ThemeProfileItemKinds.Stylesheet,
            Name = name,
            Resource = new SiteResource { ItemId = "profile-" + name, Name = name, Content = "a{}", Themes = [.. themes] },
        };

    private async Task<SiteResourceService> CreateServiceAsync(bool isPreview, ThemeProfileItem item, bool leavesAdminAlone = false, SiteResourceTarget siteTarget = SiteResourceTarget.Frontend)
    {
        var httpContextAccessor = Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext());
        var context = new Mock<IThemeProfileContext>();
        context.Setup(service => service.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ActiveThemeProfile { Content = new ThemeProfileContent([item]), IsPreview = isPreview, LeavesAdminAlone = leavesAdminAlone });

        var site = new InMemoryDocumentManager<DictionaryDocument<SiteResource>>();
        var document = new DictionaryDocument<SiteResource>();

        if (item.Name == "brand")
        {
            document.Records["1"] = new SiteResource { ItemId = "1", Name = "brand", Content = "b{}", Target = siteTarget };
            document.Records["2"] = new SiteResource { ItemId = "2", Name = "site", Content = "c{}" };
        }

        await site.UpdateAsync(document);

        return new SiteResourceService(
            site,
            [new ThemeProfileSiteResourcesHandler(context.Object, httpContextAccessor, _resourceManager)],
            httpContextAccessor,
            NullLogger<SiteResourceService>.Instance);
    }
}
