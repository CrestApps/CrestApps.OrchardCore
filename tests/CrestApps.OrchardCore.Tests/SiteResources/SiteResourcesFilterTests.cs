using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources.Filters;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.Tests.AgenticCommerce;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Theming;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Tests.SiteResources;

public sealed class SiteResourcesFilterTests
{
    // The filter runs before the layout asks for the theme's stylesheets. Site stylesheets were written first, so every
    // rule of the theme with the same weight won and a restyle showed no change.
    [Theory]
    [InlineData(SiteResourcePlacement.Global)]
    [InlineData(SiteResourcePlacement.OnDemand)]
    public async Task SiteStylesheets_AreWrittenAfterTheThemesOwn(SiteResourcePlacement placement)
    {
        // Arrange
        var resourceManager = new ResourceManager(Options.Create(new ResourceManagementOptions()), Mock.Of<IFileVersionProvider>());
        var filter = CreateFilter(resourceManager, Entry("site-theme", placement), Entry("site-extra", placement));

        // Act: the filter first, then what a template and the layout ask for.
        await RunAsync(filter);

        if (placement == SiteResourcePlacement.OnDemand)
        {
            resourceManager.RegisterResource("stylesheet", "site-theme");
            resourceManager.RegisterResource("stylesheet", "site-extra");
        }

        resourceManager.InlineManifest.DefineStyle("the-theme").SetUrl("/theme.css");
        resourceManager.RegisterResource("stylesheet", "the-theme");

        var names = resourceManager.GetRequiredResources("stylesheet").Select(context => context.Resource.Name);

        // Assert
        Assert.Equal(["the-theme", "site-theme", "site-extra"], names);
    }

    private static SiteResourcesFilter CreateFilter(ResourceManager resourceManager, params SiteResourceEntry[] entries)
    {
        var siteResources = new Mock<ISiteResourceService>();
        siteResources
            .Setup(service => service.GetPageResourcesAsync(It.IsAny<bool>(), It.IsAny<string>()))
            .ReturnsAsync(entries);

        return new SiteResourcesFilter(
            siteResources.Object,
            new InMemoryDocumentManager<DictionaryDocument<SiteResource>>(),
            resourceManager,
            Mock.Of<IThemeManager>());
    }

    private static SiteResourceEntry Entry(string name, SiteResourcePlacement placement)
        => new(new SiteResource { ItemId = name, Name = name, Type = SiteResourceType.Stylesheet, Placement = placement }, $"/site-resources/{name}.css");

    private static Task RunAsync(SiteResourcesFilter filter)
    {
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var context = new ResultExecutingContext(actionContext, [], new ViewResult(), controller: null);

        return filter.OnResultExecutionAsync(context, () => Task.FromResult(new ResultExecutedContext(actionContext, [], context.Result, controller: null)));
    }
}
