using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Tests.DataConnectors;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Filters;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.TagHelpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Descriptors;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Theming;
using OrchardCore.DynamicCache;
using OrchardCore.Environment.Cache;
using OrchardCore.Security.Permissions;
using LiquidPermissions = OrchardCore.Liquid.Permissions;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// The marks name the template Orchard Core renders each shape with, and only on the copy of a page a designer's previewer
/// asks for.
/// </summary>
public sealed class ThemeShapeTraceEventsTests
{
    private const string TraceId = "0123456789abcdef0123456789abcdef";

    private static readonly Permission[] _designer = [ThemeDesignerPermissions.ManageTemplates, LiquidPermissions.ManageLiquidTemplates];

    private readonly Dictionary<string, string> _themeTemplates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _madeTemplates = new(StringComparer.OrdinalIgnoreCase);

    [Theory]
    [InlineData(true, null)]
    [InlineData(true, "not-an-id")]
    [InlineData(false, TraceId)]
    public async Task APageNobodyMayMark_IsLeftAlone(bool isDesigner, string header)
    {
        // Arrange
        _themeTemplates["Content"] = "Areas/Theme/Views/Content.liquid";
        var trace = CreateTrace(header, isDesigner ? _designer : []);

        // Act
        var output = await RenderAsync(trace, CreateShape("Content"), "<p>x</p>");

        // Assert
        Assert.Equal("<p>x</p>", output);
    }

    [Fact]
    public async Task AShape_IsMarkedWithTheNameOrchardCoreFindsItsTemplateBy_AndEveryMoreSpecificOne()
    {
        // Arrange
        _themeTemplates["Content"] = "Areas/Theme/Views/Content.liquid";
        _themeTemplates["Content__Blog"] = "Areas/Theme/Views/Content-Blog.liquid";
        var shape = CreateShape("Content", "Content__Blog", "Content__1", "Content__2", "Content__3", "Content__4", "Content__5", "Content__6");
        shape.Metadata.Wrappers.Add("Content_Wrapper");
        _themeTemplates["Content_Wrapper"] = "Areas/Theme/Views/Content.Wrapper.cshtml";

        // Act
        var template = await RenderAndReadAsync(shape);

        // Assert
        Assert.Equal("Content__Blog", template.Name);
        Assert.Equal("Areas/Theme/Views/Content-Blog.liquid", template.Source);
        Assert.False(template.IsDrawnByCode);
        Assert.Equal(["Content__6", "Content__5", "Content__4", "Content__3", "Content__2", "Content__1"], template.MoreSpecificNames);
        Assert.Equal("Content_Wrapper", Assert.Single(template.Wrappers).Name);
    }

    [Fact]
    public async Task ATypeWithSegments_FallsBackToItsShorterForms()
    {
        // Arrange
        _themeTemplates["Widget"] = "Areas/Theme/Views/Widget.cshtml";

        // Act
        var template = await RenderAndReadAsync(CreateShape("Widget__Notice__Small"));

        // Assert
        Assert.Equal("Widget", template.Name);
        Assert.Equal(["Widget__Notice__Small", "Widget__Notice"], template.MoreSpecificNames);
    }

    [Fact]
    public async Task AShapeCodeDraws_IsMarkedWithWhatItsModelHas()
    {
        // Arrange
        _themeTemplates["Pager"] = "OrchardCore.Navigation.PagerShapes::Pager";
        var shape = CreateShape("Pager");
        shape.Properties["PageSize"] = 10;
        shape.Properties["Page"] = 2;

        // Act
        var template = await RenderAndReadAsync(shape);

        // Assert
        Assert.True(template.IsDrawnByCode);
        Assert.Equal(["Page", "PageSize"], template.ModelProperties);
    }

    [Fact]
    public async Task AShapeThatIsRenderedAgainUnderAnotherName_IsMarkedWithEachName()
    {
        // Arrange: how Orchard Core's code draws a pager.
        _themeTemplates["Pager"] = "OrchardCore.Navigation.PagerShapes::Pager";
        _themeTemplates["Pager_Links"] = "OrchardCore.Navigation.PagerShapes::Pager_Links";
        var events = CreateEvents(CreateTrace(TraceId, _designer));
        var shape = CreateShape("Pager");

        // Act
        var output = await RenderAsync(events, shape, async () =>
        {
            shape.Metadata.Type = "Pager_Links";

            return await RenderAsync(events, shape, "<ul></ul>");
        });

        // Assert
        var preview = ThemePagePreviewer.Parse(output, TraceId);

        Assert.Equal(["Pager", "Pager_Links"], preview.RenderedTemplates.Select(template => template.Name));
        Assert.Equal("<!--1--><!--2--><ul></ul><!--/2--><!--/1-->", preview.BodyMarkup);
    }

    [Theory]
    [InlineData("ThemeProfile/Content.liquid", ThemeRenderedTemplate.ProfileSource)]
    [InlineData("Templates/Content.liquid", ThemeRenderedTemplate.SiteSource)]
    [InlineData("AdminTemplates/Content.liquid", ThemeRenderedTemplate.SiteSource)]
    public async Task ATemplateSomeoneMade_WinsOverTheThemes(string source, string expected)
    {
        // Arrange
        _themeTemplates["Content"] = "Areas/Theme/Views/Content.liquid";
        _madeTemplates["Content"] = source;

        // Act
        var template = await RenderAndReadAsync(CreateShape("Content"));

        // Assert
        Assert.Equal(expected, template.Source);
        Assert.False(template.IsDrawnByCode);
    }

    [Fact]
    public async Task ATemplateTheProfileLeavesOut_IsNotTheOneThatDrawsTheShape()
    {
        // Arrange
        _themeTemplates["Content"] = "Areas/Theme/Views/Content.liquid";
        _madeTemplates["Content__Blog"] = ThemeProfileShapeBindingResolver.HiddenBindingSource;

        // Act
        var template = await RenderAndReadAsync(CreateShape("Content", "Content__Blog"));

        // Assert
        Assert.Equal("Content", template.Name);
        Assert.Equal(["Content__Blog"], template.MoreSpecificNames);
    }

    [Fact]
    public async Task AShapeThatDrawsNothing_StaysEmpty_AndIsNamedByTheNextMark()
    {
        // Arrange
        _themeTemplates["Messages"] = "Areas/Theme/Views/Messages.liquid";
        _themeTemplates["Layout"] = "Areas/Theme/Views/Layout.liquid";
        var trace = CreateTrace(TraceId, _designer);
        var events = CreateEvents(trace);

        // Act
        var messages = await RenderAsync(events, CreateShape("Messages"), " ");
        var layout = await RenderAsync(events, CreateShape("Layout"), "<p>x</p>");

        // Assert
        Assert.Equal(" ", messages);
        Assert.Equal(ThemeRenderedPlace.Nothing, ThemePagePreviewer.Parse(layout, TraceId).RenderedTemplates.Single(template => template.Name == "Messages").Place);
    }

    [Fact]
    public async Task AMarkedPage_NeitherReadsNorFillsDynamicCache()
    {
        // Arrange
        var cache = new Mock<IDynamicCacheService>();
        cache.Setup(service => service.GetCachedValueAsync(It.IsAny<CacheContext>())).ReturnsAsync("cached");
        var context = new CacheContext("block");

        // Act
        var marked = new ThemePreviewDynamicCacheService(cache.Object, CreateCacheServices(TraceId));
        var fromMarked = await marked.GetCachedValueAsync(context);
        await marked.SetCachedValueAsync(context, "marked");
        var other = await new ThemePreviewDynamicCacheService(cache.Object, CreateCacheServices(null)).GetCachedValueAsync(context);

        // Assert
        Assert.Null(fromMarked);
        cache.Verify(service => service.SetCachedValueAsync(It.IsAny<CacheContext>(), It.IsAny<string>()), Times.Never);
        Assert.Equal("cached", other);
    }

    [Theory]
    [InlineData(true, false, false, true, false)]
    [InlineData(false, true, false, true, false)]
    [InlineData(false, false, true, false, false)]
    [InlineData(false, false, false, false, true)]
    public async Task APage_IsPrivate_WhenItIsMarkedOrPreviewed_AndOnlyAnOrdinaryOneIsCached(bool isMarked, bool isPreview, bool leavesAdminAlone, bool isPrivate, bool isCached)
    {
        // Arrange
        var profile = new Mock<IThemeProfileContext>();
        profile.Setup(context => context.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ActiveThemeProfile { IsPreview = isPreview, LeavesAdminAlone = leavesAdminAlone });
        var rendering = new ThemePrivateRendering(CreateTrace(isMarked ? TraceId : null, _designer), profile.Object);
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var factory = new CacheTagHelperMemoryCacheFactory(Options.Create(new CacheTagHelperOptions()));
        var before = new CacheTagHelper(factory, HtmlEncoder.Default);
        var after = new CacheTagHelper(factory, HtmlEncoder.Default);

        // Act
        new ThemeCacheTagHelperInitializer<CacheTagHelper>(rendering).Initialize(before, null);
        await new ThemePrivateRenderingFilter(rendering).OnResultExecutionAsync(
            new ResultExecutingContext(actionContext, [], new ViewResult(), null),
            () => Task.FromResult(new ResultExecutedContext(actionContext, [], new ViewResult(), null)));
        new ThemeCacheTagHelperInitializer<CacheTagHelper>(rendering).Initialize(after, null);

        // Assert: nothing is cached until it is known who the page is for.
        Assert.False(before.Enabled);
        Assert.Equal(isPrivate, rendering.Known);
        Assert.Equal(isCached, after.Enabled);
    }

    private static ServiceProvider CreateCacheServices(string header)
        => new ServiceCollection()
            .AddSingleton(CreateTrace(header, _designer))
            .AddSingleton(Mock.Of<IThemeProfileContext>())
            .AddSingleton<ThemePrivateRendering>()
            .BuildServiceProvider();

    private async Task<ThemeRenderedTemplate> RenderAndReadAsync(IShape shape)
    {
        var output = await RenderAsync(CreateTrace(TraceId, _designer), shape, "<p>x</p>");
        var preview = ThemePagePreviewer.Parse(output, TraceId);

        Assert.Equal("<!--1--><p>x</p><!--/1-->", preview.BodyMarkup);

        return Assert.Single(preview.RenderedTemplates);
    }

    private Task<string> RenderAsync(ThemeShapeTrace trace, IShape shape, string content)
        => RenderAsync(CreateEvents(trace), shape, content);

    private Task<string> RenderAsync(ThemeShapeTraceEvents events, IShape shape, string content)
        => RenderAsync(events, shape, () => Task.FromResult(content));

    // The steps of Orchard Core's own rendering the events take part in.
    private async Task<string> RenderAsync(ThemeShapeTraceEvents events, IShape shape, Func<Task<string>> render)
    {
        var resolver = new Mock<IShapeBindingResolver>();
        resolver
            .Setup(service => service.GetShapeBindingAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => _madeTemplates.TryGetValue(name, out var source) ? new ShapeBinding { BindingName = name, BindingSource = source } : null);

        var context = new ShapeDisplayContext
        {
            Shape = shape,
            ServiceProvider = new ServiceCollection().AddSingleton(resolver.Object).BuildServiceProvider(),
        };

        await events.DisplayingAsync(context);

        foreach (var processing in shape.Metadata.ProcessingAsync)
        {
            await processing(shape);
        }

        shape.Metadata.Wrappers.Clear();
        context.ChildContent = new HtmlString(await render());

        await events.DisplayedAsync(context);
        await events.DisplayingFinalizedAsync(context);

        return ((HtmlString)context.ChildContent).Value;
    }

    private ThemeShapeTraceEvents CreateEvents(ThemeShapeTrace trace)
    {
        var shapeTable = new ShapeTable(
            new Dictionary<string, ShapeDescriptor>(),
            _themeTemplates.ToDictionary(template => template.Key, template => new ShapeBinding { BindingName = template.Key, BindingSource = template.Value }, StringComparer.OrdinalIgnoreCase));
        var shapeTables = new Mock<IShapeTableManager>();
        shapeTables.Setup(manager => manager.GetShapeTableAsync(It.IsAny<string>())).ReturnsAsync(shapeTable);

        return new ThemeShapeTraceEvents(trace, Mock.Of<IThemeManager>(), shapeTables.Object, HtmlEncoder.Default);
    }

    private static ThemeShapeTrace CreateTrace(string header, Permission[] permissions)
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "designer"), .. permissions.Select(permission => new Claim(Permission.ClaimType, permission.Name))],
                "Test")),
        };

        if (header is not null)
        {
            httpContext.Request.Headers[ThemeShapeTrace.Header] = header;
        }

        var accessor = new HttpContextAccessor { HttpContext = httpContext };
        var options = new ThemeProfileItemOptions();
        options.AddSource(ThemeProfileItemKinds.SiteTemplate, source => source.Permissions = _designer);

        return new ThemeShapeTrace(accessor, new ThemeDesignAccess(accessor, new PermissionClaimsAuthorizationService(), Options.Create(options), ThemeDesignHarness.Localizer<ThemeDesignAccess>()));
    }

    private static Shape CreateShape(string type, params string[] alternates)
    {
        var shape = new Shape();
        shape.Metadata.Type = type;

        foreach (var alternate in alternates)
        {
            shape.Metadata.Alternates.Add(alternate);
        }

        return shape;
    }
}
