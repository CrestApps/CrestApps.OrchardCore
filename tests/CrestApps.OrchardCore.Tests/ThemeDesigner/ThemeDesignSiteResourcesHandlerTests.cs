using System.Security.Claims;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.Tests.AgenticCommerce;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Cache;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ThemeDesignSiteResourcesHandlerTests
{
    private const string UserId = "designer-1";

    // A draft stylesheet written for one theme is not given to the pages of another. A draft Layout that asks for it by
    // name then failed every page of the preview after the site's theme changed, because nothing defined the name.
    [Fact]
    public async Task ResolvingAsync_ADraftResourceThePageIsNotOffered_CanStillBeAskedForByName()
    {
        // Arrange
        var resourceManager = new ResourceManager(Options.Create(new ResourceManagementOptions()), Mock.Of<IFileVersionProvider>());
        var drafts = new InMemoryDocumentManager<ThemeDesignDraftsDocument>();
        var store = new ThemeDesignDraftStore(drafts, Mock.Of<ITagCache>());
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId)], "test")),
        };
        var httpContextAccessor = new HttpContextAccessor { HttpContext = httpContext };

        var resource = new SiteResource { ItemId = "1", Name = "site-theme", Themes = ["TheBlogTheme"] };
        await store.SaveAsync(new ThemeDesignDraft
        {
            UserId = UserId,
            Resources = [new SiteResourceDraft { Name = resource.Name, Resource = resource }],
        });

        var handler = new ThemeDesignSiteResourcesHandler(
            new ThemeDesignPreview(httpContextAccessor, store),
            httpContextAccessor,
            resourceManager);
        var service = new SiteResourceService(
            new InMemoryDocumentManager<DictionaryDocument<SiteResource>>(),
            [handler],
            httpContextAccessor,
            NullLogger<SiteResourceService>.Instance);

        // Act: the page another theme renders, and the draft template asking for the stylesheet.
        var offered = await service.GetPageResourcesAsync(isAdmin: false, "TheTheme");
        resourceManager.RegisterResource("stylesheet", "site-theme");
        var written = resourceManager.GetRequiredResources("stylesheet").ToArray();

        // Assert
        Assert.Empty(offered);
        Assert.Single(written);
    }
}
