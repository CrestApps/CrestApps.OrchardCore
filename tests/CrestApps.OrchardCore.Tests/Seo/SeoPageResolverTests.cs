using CrestApps.OrchardCore.Seo.AI;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.ContentManagement.Routing;

namespace CrestApps.OrchardCore.Tests.Seo;

/// <summary>
/// How the SEO Expert's tools find the page a user names: the page they are on, a link they share, or a path.
/// </summary>
public sealed class SeoPageResolverTests
{
    private const string PageId = "4spring0sale0contoso";

    [Theory]
    [InlineData("/Admin/Contents/ContentItems/4spring0sale0contoso/Edit")]
    [InlineData("/Admin/Contents/ContentItems/4spring0sale0contoso/Display")]
    [InlineData("/Contents/ContentItems/4spring0sale0contoso")]
    [InlineData("/Admin/seo/pages/4spring0sale0contoso")]
    public void FindIdInPath_AnAddressThatNamesTheItem_ReturnsItsId(string path)
    {
        // Act & Assert
        Assert.Equal(PageId, SeoPageResolver.FindIdInPath(path));
    }

    [Theory]
    [InlineData("/blog/spring-sale")]
    [InlineData("/Admin/Contents/ContentTypes/BlogPost/Edit")]
    [InlineData("/Admin/seo/pages")]
    public void FindIdInPath_AnyOtherAddress_ReturnsNothing(string path)
    {
        // Act & Assert
        Assert.Null(SeoPageResolver.FindIdInPath(path));
    }

    [Theory]
    [InlineData("https://www.example.com/blog/spring-sale")]
    [InlineData("https://WWW.example.com/blog/spring-sale/?utm_source=chat#prices")]
    [InlineData("/blog/spring-sale")]
    [InlineData("blog/spring-sale")]
    [InlineData("/blog/spring-sale.md")]
    [InlineData("/blog/spring%2Dsale")]
    public async Task ResolveAsync_AnAddressOfThisSite_FindsTheItemByItsAutoroutePath(string url)
    {
        // Arrange
        var harness = new SeoToolHarness();
        harness.Autoroute.Setup(entries => entries.TryGetEntryByPathAsync("/blog/spring-sale")).ReturnsAsync((true, new AutorouteEntry(PageId, "/blog/spring-sale")));
        await using var services = harness.Build();

        // Act
        var (id, error) = await SeoPageResolver.ResolveAsync(services, null, url);

        // Assert
        Assert.Null(error);
        Assert.Equal(PageId, id);
    }

    [Fact]
    public async Task ResolveAsync_TheEditorAddressTheChatSends_FindsTheItemWithoutAutoroute()
    {
        // Arrange
        await using var services = new SeoToolHarness().Build();

        // Act
        var (id, _) = await SeoPageResolver.ResolveAsync(services, null, "https://www.example.com/Admin/Contents/ContentItems/4spring0sale0contoso/Edit?returnUrl=%2FAdmin");

        // Assert
        Assert.Equal(PageId, id);
    }

    [Theory]
    [InlineData("https://www.contoso.com/blog/spring-sale")]
    [InlineData("ftp://www.example.com/blog")]
    [InlineData("//www.contoso.com/blog")]
    public async Task ResolveAsync_AnAddressOfAnotherSite_Refuses(string url)
    {
        // Arrange
        await using var services = new SeoToolHarness().Build();

        // Act
        var (id, error) = await SeoPageResolver.ResolveAsync(services, null, url);

        // Assert
        Assert.Null(id);
        Assert.Contains("not an address of this site", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://www.example.com/")]
    [InlineData("/")]
    [InlineData("/index.md")]
    public async Task ResolveAsync_TheHomePage_FindsTheHomeContentItem(string url)
    {
        // Arrange
        var harness = new SeoToolHarness();
        harness.Site.HomeRoute = new RouteValueDictionary { ["contentItemId"] = "4home0page0contoso" };
        await using var services = harness.Build();

        // Act
        var (id, _) = await SeoPageResolver.ResolveAsync(services, null, url);

        // Assert
        Assert.Equal("4home0page0contoso", id);
    }

    [Fact]
    public async Task ResolveAsync_ATenantWithAUrlPrefix_LooksUpThePathWithoutThePrefix()
    {
        // Arrange
        var harness = new SeoToolHarness();
        harness.Site.BaseUrl = "https://www.example.com/contoso";
        harness.ShellSettings.RequestUrlPrefix = "contoso";
        harness.Autoroute.Setup(entries => entries.TryGetEntryByPathAsync("/about")).ReturnsAsync((true, new AutorouteEntry(PageId, "/about")));
        await using var services = harness.Build();

        // Act
        var (id, _) = await SeoPageResolver.ResolveAsync(services, null, "https://www.example.com/contoso/about");

        // Assert
        Assert.Equal(PageId, id);
    }

    [Fact]
    public async Task ResolveAsync_AnUnknownPath_SaysHowToFindThePage()
    {
        // Arrange
        var harness = new SeoToolHarness();
        harness.Autoroute.Setup(entries => entries.TryGetEntryByPathAsync(It.IsAny<string>())).ReturnsAsync((false, null));
        await using var services = harness.Build();

        // Act
        var (id, error) = await SeoPageResolver.ResolveAsync(services, null, "/nothing-here");

        // Assert
        Assert.Null(id);
        Assert.Contains("findSeoPages", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResolveAsync_AContentItemId_WinsOverTheUrl()
    {
        // Arrange
        await using var services = new SeoToolHarness().Build();

        // Act
        var (id, _) = await SeoPageResolver.ResolveAsync(services, PageId, "https://www.contoso.com/other");

        // Assert
        Assert.Equal(PageId, id);
    }

    [Fact]
    public async Task ResolveAsync_NeitherIdNorUrl_AsksForThePage()
    {
        // Arrange
        await using var services = new SeoToolHarness().Build();

        // Act
        var (id, error) = await SeoPageResolver.ResolveAsync(services, null, null);

        // Assert
        Assert.Null(id);
        Assert.Contains("contentItemId or in url", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResolveAsync_WithoutAutoroute_AsksForTheId()
    {
        // Arrange
        var harness = new SeoToolHarness();
        harness.Services.RemoveAll<IAutorouteEntries>();
        await using var services = harness.Build();

        // Act
        var (id, error) = await SeoPageResolver.ResolveAsync(services, null, "/blog/spring-sale");

        // Assert
        Assert.Null(id);
        Assert.Contains("Autoroute", error, StringComparison.Ordinal);
    }
}
