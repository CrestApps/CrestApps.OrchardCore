using System.Text.Encodings.Web;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Descriptors;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Theming;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ThemeProfileShapeBindingResolverTests
{
    [Fact]
    public async Task GetShapeBindingAsync_AShapeTheProfileChanges_IsRenderedWithTheProfile()
    {
        // Arrange
        var resolver = CreateResolver([new ThemeProfileItem { Kind = ThemeProfileItemKinds.SiteTemplate, Name = "Layout", Content = "<html></html>" }]);

        // Act
        var binding = await resolver.GetShapeBindingAsync("layout");

        // Assert
        Assert.NotNull(binding);
        Assert.Equal("ThemeProfile/layout.liquid", binding.BindingSource);
    }

    [Fact]
    public async Task GetShapeBindingAsync_AShapeTheProfileLeavesAlone_IsLeftToTheOtherResolvers()
    {
        // Arrange
        var resolver = CreateResolver([new ThemeProfileItem { Kind = ThemeProfileItemKinds.SiteTemplate, Name = "Layout", Content = "<html></html>" }]);

        // Act & Assert
        Assert.Null(await resolver.GetShapeBindingAsync("Menu"));
    }

    [Fact]
    public async Task GetShapeBindingAsync_AnAdminTemplateOnAFrontEndPage_IsIgnored()
    {
        // Arrange
        var resolver = CreateResolver([new ThemeProfileItem { Kind = ThemeProfileItemKinds.AdminTemplate, Name = "Layout", Content = "<html></html>" }]);

        // Act & Assert
        Assert.Null(await resolver.GetShapeBindingAsync("Layout"));
    }

    // A Layout that breaks the admin would take the page that can unpublish it down too.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task GetShapeBindingAsync_OnThePagesThatManageTheProfiles_LeavesOutWhatTheProfileAddsToTheAdmin(bool leavesAdminAlone, bool isRendered)
    {
        // Arrange
        var resolver = CreateResolver([new ThemeProfileItem { Kind = ThemeProfileItemKinds.AdminTemplate, Name = "Layout", Content = "<html></html>" }], isAdmin: true, leavesAdminAlone: leavesAdminAlone);

        // Act & Assert
        Assert.Equal(isRendered, await resolver.GetShapeBindingAsync("Layout") is not null);
    }

    [Fact]
    public async Task GetShapeBindingAsync_ATemplateTheProfileLeavesOut_FallsBackToTheThemesOwn()
    {
        // Arrange
        var resolver = CreateResolver([new ThemeProfileItem { Kind = ThemeProfileItemKinds.SiteTemplate, Name = "Menu", Hidden = true }],
            themeBindings: [ThemeBinding("Menu", "theme menu")]);

        // Act
        var binding = await resolver.GetShapeBindingAsync("Menu");
        var html = await binding.BindingAsync(new DisplayContext { Value = new Shape() });

        // Assert
        Assert.Equal("Theme/Menu.liquid", binding.BindingSource);
        Assert.Equal("theme menu", html.ToString());
    }

    /// <summary>
    /// The theme has no file for the template the profile leaves out, so the shape is rendered with its next template, not
    /// blank and not with the site's own template.
    /// </summary>
    [Fact]
    public async Task GetShapeBindingAsync_ATemplateTheProfileLeavesOut_FallsBackToTheShapesNextTemplate_WhenTheThemeHasNoneForIt()
    {
        // Arrange: the profile also leaves out the next alternate, and the theme renders articles with its Content template.
        var resolver = CreateResolver(
            [
                new ThemeProfileItem { Kind = ThemeProfileItemKinds.SiteTemplate, Name = "Content_Summary__Article", Hidden = true },
                new ThemeProfileItem { Kind = ThemeProfileItemKinds.SiteTemplate, Name = "Content__Article", Hidden = true },
            ],
            themeBindings: [ThemeBinding("Content", "theme content")]);

        var shape = new Shape();
        shape.Metadata.Type = "Content";
        shape.Metadata.Alternates.Add("Content__Article");
        shape.Metadata.Alternates.Add("Content_Summary__Article");

        // Act
        var binding = await resolver.GetShapeBindingAsync("Content_Summary__Article");
        var html = await binding.BindingAsync(new DisplayContext { Value = shape });

        // Assert
        Assert.Equal(ThemeProfileShapeBindingResolver.HiddenBindingSource, binding.BindingSource);
        Assert.Equal("theme content", html.ToString());
    }

    /// <summary>
    /// A wrapper is rendered around what the shape rendered already, which has to stay when the wrapper is left out.
    /// </summary>
    [Fact]
    public async Task GetShapeBindingAsync_AWrapperTheProfileLeavesOut_KeepsWhatItWraps()
    {
        // Arrange
        var resolver = CreateResolver([new ThemeProfileItem { Kind = ThemeProfileItemKinds.SiteTemplate, Name = "Widget_Wrapper__Aside", Hidden = true }]);
        var shape = new Shape();
        shape.Metadata.Type = "Widget";
        shape.Metadata.ChildContent = new HtmlString("<p>Opening hours</p>");

        // Act
        var binding = await resolver.GetShapeBindingAsync("Widget_Wrapper__Aside");
        var html = await binding.BindingAsync(new DisplayContext { Value = shape });

        // Assert
        Assert.Equal("<p>Opening hours</p>", html.ToString());
    }

    [Fact]
    public void GetNextTemplates_FollowsTheOrderOrchardCoreLooksTemplatesUpIn()
    {
        // Arrange
        var shape = new Shape();
        shape.Metadata.Type = "Content__Article";
        shape.Metadata.Alternates.Add("Content_Summary");
        shape.Metadata.Alternates.Add("Content_Summary__Article");

        // Act & Assert: the alternates, the last one first, then the type and its shorter forms.
        Assert.Equal(["Content_Summary", "Content__Article", "Content"], ThemeProfileShapeBindingResolver.GetNextTemplates("Content_Summary__Article", shape));
        Assert.Equal(["Content"], ThemeProfileShapeBindingResolver.GetNextTemplates("content__article", shape));
        Assert.Empty(ThemeProfileShapeBindingResolver.GetNextTemplates("Content", shape));

        // A wrapper is not one of the shape's own templates: only its shorter forms come after it.
        Assert.Equal(["Widget_Wrapper"], ThemeProfileShapeBindingResolver.GetNextTemplates("Widget_Wrapper__Aside", shape));
    }

    private static ShapeBinding ThemeBinding(string shapeType, string html)
        => new()
        {
            BindingName = shapeType,
            BindingSource = $"Theme/{shapeType}.liquid",
            BindingAsync = _ => Task.FromResult<IHtmlContent>(new HtmlString(html)),
        };

    private static ThemeProfileShapeBindingResolver CreateResolver(ThemeProfileItem[] items, ShapeBinding[] themeBindings = null, bool isAdmin = false, bool leavesAdminAlone = false)
    {
        var httpContext = new DefaultHttpContext();

        if (isAdmin)
        {
            AdminAttribute.Apply(httpContext);
        }

        var context = new Mock<IThemeProfileContext>();
        context.Setup(service => service.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ActiveThemeProfile { Content = new ThemeProfileContent(items), LeavesAdminAlone = leavesAdminAlone });

        var shapeTable = new ShapeTable(
            new Dictionary<string, ShapeDescriptor>(StringComparer.OrdinalIgnoreCase),
            (themeBindings ?? []).ToDictionary(binding => binding.BindingName, StringComparer.OrdinalIgnoreCase));
        var shapeTableManager = new Mock<IShapeTableManager>();
        shapeTableManager.Setup(manager => manager.GetShapeTableAsync(It.IsAny<string>())).ReturnsAsync(shapeTable);

        return new ThemeProfileShapeBindingResolver(
            context.Object,
            Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == httpContext),
            Mock.Of<ILiquidTemplateManager>(),
            Mock.Of<IThemeManager>(),
            shapeTableManager.Object,
            HtmlEncoder.Default);
    }
}
