using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Tests.AgenticCommerce;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.DisplayManagement.Descriptors;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Theming;
using OrchardCore.Environment.Cache;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ThemeDesignPreviewShapeBindingResolverTests
{
    private const string UserId = "designer-1";

    [Fact]
    public async Task GetShapeBindingAsync_AShapeTheDraftChanges_IsRenderedWithTheDraft()
    {
        // Arrange
        var resolver = CreateResolver(new ThemeDesignDraft
        {
            UserId = UserId,
            Templates = [new TemplateDraft { Scope = ThemeDesignScope.Site, Name = "Layout", Content = "<html></html>" }],
        });

        // Act
        var binding = await resolver.GetShapeBindingAsync("layout");

        // Assert
        Assert.NotNull(binding);
        Assert.Equal("ThemeDraft/layout.liquid", binding.BindingSource);
    }

    [Fact]
    public async Task GetShapeBindingAsync_AShapeTheDraftLeavesAlone_IsLeftToTheOtherResolvers()
    {
        // Arrange
        var resolver = CreateResolver(new ThemeDesignDraft
        {
            UserId = UserId,
            Templates = [new TemplateDraft { Scope = ThemeDesignScope.Site, Name = "Layout", Content = "<html></html>" }],
        });

        // Act & Assert
        Assert.Null(await resolver.GetShapeBindingAsync("Menu"));
    }

    [Fact]
    public async Task GetShapeBindingAsync_AnAdminTemplateOnAFrontEndPage_IsIgnored()
    {
        // Arrange
        var resolver = CreateResolver(new ThemeDesignDraft
        {
            UserId = UserId,
            Templates = [new TemplateDraft { Scope = ThemeDesignScope.Admin, Name = "Layout", Content = "<html></html>" }],
        });

        // Act & Assert
        Assert.Null(await resolver.GetShapeBindingAsync("Layout"));
    }

    [Fact]
    public async Task GetShapeBindingAsync_WhenThePreviewIsOff_ShowsThePublishedSite()
    {
        // Arrange
        var resolver = CreateResolver(new ThemeDesignDraft
        {
            UserId = UserId,
            Preview = false,
            Templates = [new TemplateDraft { Scope = ThemeDesignScope.Site, Name = "Layout", Content = "<html></html>" }],
        });

        // Act & Assert
        Assert.Null(await resolver.GetShapeBindingAsync("Layout"));
    }

    [Fact]
    public async Task GetShapeBindingAsync_ForAnAnonymousVisitor_ShowsThePublishedSite()
    {
        // Arrange
        var resolver = CreateResolver(
            new ThemeDesignDraft
            {
                UserId = UserId,
                Templates = [new TemplateDraft { Scope = ThemeDesignScope.Site, Name = "Layout", Content = "<html></html>" }],
            },
            signedIn: false);

        // Act & Assert
        Assert.Null(await resolver.GetShapeBindingAsync("Layout"));
    }

    /// <summary>
    /// A cache block around a shape keeps what it renders under the key every visitor reads, so whatever the draft
    /// renders differently inside one is kept for the designer alone and dropped when the draft changes.
    /// </summary>
    [Theory]
    [InlineData("Layout", false)]
    [InlineData("Menu", true)]
    [InlineData("Content__Article", true)]
    public async Task AShapeTheDraftChanges_InsideACacheBlock_IsCachedForTheDesignerAlone(string shapeType, bool removed)
    {
        // Arrange: the theme has a template of its own for the menu, and none for the article.
        var cacheBlock = new OpenCacheBlock();
        var resolver = CreateResolver(
            new ThemeDesignDraft
            {
                UserId = UserId,
                Templates = [new TemplateDraft { Scope = ThemeDesignScope.Site, Name = shapeType, Content = "<html></html>", Removed = removed }],
            },
            cacheBlock: cacheBlock,
            themeBindings: [ThemeBinding("Menu", "theme menu")]);
        var binding = await resolver.GetShapeBindingAsync(shapeType);

        // Act
        await binding.BindingAsync(new DisplayContext { Value = new Shape() });

        // Assert
        Assert.Equal(["user"], cacheBlock.Contexts);
        Assert.Equal([ThemeDesignDraftStore.GetCacheTag(UserId)], cacheBlock.Tags);
    }

    [Fact]
    public async Task GetShapeBindingAsync_ATemplateTheDraftRemoves_FallsBackToTheThemesOwn()
    {
        // Arrange
        var resolver = CreateResolver(
            new ThemeDesignDraft
            {
                UserId = UserId,
                Templates = [new TemplateDraft { Scope = ThemeDesignScope.Site, Name = "Menu", Removed = true }],
            },
            themeBindings: [ThemeBinding("Menu", "theme menu")]);

        // Act
        var binding = await resolver.GetShapeBindingAsync("Menu");
        var html = await binding.BindingAsync(new DisplayContext { Value = new Shape() });

        // Assert
        Assert.Equal("Theme/Menu.liquid", binding.BindingSource);
        Assert.Equal("theme menu", html.ToString());
    }

    /// <summary>
    /// The theme has no file for the removed template, so once the draft is published the shape is rendered with its next
    /// template. The preview shows that, not a blank, and not the published template the draft removes.
    /// </summary>
    [Fact]
    public async Task GetShapeBindingAsync_ATemplateTheDraftRemoves_FallsBackToTheShapesNextTemplate_WhenTheThemeHasNoneForIt()
    {
        // Arrange: the draft also removes the next alternate, and the theme renders articles with its Content template.
        var resolver = CreateResolver(
            new ThemeDesignDraft
            {
                UserId = UserId,
                Templates =
                [
                    new TemplateDraft { Scope = ThemeDesignScope.Site, Name = "Content_Summary__Article", Removed = true },
                    new TemplateDraft { Scope = ThemeDesignScope.Site, Name = "Content__Article", Removed = true },
                ],
            },
            themeBindings: [ThemeBinding("Content", "theme content")]);

        var shape = new Shape();
        shape.Metadata.Type = "Content";
        shape.Metadata.Alternates.Add("Content__Article");
        shape.Metadata.Alternates.Add("Content_Summary__Article");

        // Act
        var binding = await resolver.GetShapeBindingAsync("Content_Summary__Article");
        var html = await binding.BindingAsync(new DisplayContext { Value = shape });

        // Assert
        Assert.Equal(ThemeDesignPreviewShapeBindingResolver.RemovedBindingSource, binding.BindingSource);
        Assert.Equal("theme content", html.ToString());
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
        Assert.Equal(["Content_Summary", "Content__Article", "Content"], ThemeDesignPreviewShapeBindingResolver.GetNextTemplates("Content_Summary__Article", shape));
        Assert.Equal(["Content"], ThemeDesignPreviewShapeBindingResolver.GetNextTemplates("content__article", shape));
        Assert.Empty(ThemeDesignPreviewShapeBindingResolver.GetNextTemplates("Content", shape));

        // A wrapper is not one of the shape's own templates: only its shorter forms come after it.
        Assert.Equal(["Widget_Wrapper"], ThemeDesignPreviewShapeBindingResolver.GetNextTemplates("Widget_Wrapper__Aside", shape));
    }

    private static ShapeBinding ThemeBinding(string shapeType, string html)
        => new()
        {
            BindingName = shapeType,
            BindingSource = $"Theme/{shapeType}.liquid",
            BindingAsync = _ => Task.FromResult<IHtmlContent>(new HtmlString(html)),
        };

    // Synchronous on purpose: the HTTP context accessor keeps its context in an AsyncLocal, which an async helper would
    // not hand back to the test.
    private static ThemeDesignPreviewShapeBindingResolver CreateResolver(
        ThemeDesignDraft draft,
        bool signedIn = true,
        ICacheScopeManager cacheBlock = null,
        ShapeBinding[] themeBindings = null)
    {
        var drafts = new InMemoryDocumentManager<ThemeDesignDraftsDocument>();
        var document = new ThemeDesignDraftsDocument();
        document.Drafts[draft.UserId] = draft;
        drafts.UpdateAsync(document).GetAwaiter().GetResult();

        var user = signedIn
            ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId)], "Test"))
            : new ClaimsPrincipal(new ClaimsIdentity());

        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = user },
        };

        var preview = new ThemeDesignPreview(httpContextAccessor, new ThemeDesignDraftStore(drafts, Mock.Of<ITagCache>()));

        var shapeTable = new ShapeTable(
            new Dictionary<string, ShapeDescriptor>(StringComparer.OrdinalIgnoreCase),
            (themeBindings ?? []).ToDictionary(binding => binding.BindingName, StringComparer.OrdinalIgnoreCase));
        var shapeTableManager = new Mock<IShapeTableManager>();
        shapeTableManager.Setup(manager => manager.GetShapeTableAsync(It.IsAny<string>())).ReturnsAsync(shapeTable);

        return new ThemeDesignPreviewShapeBindingResolver(
            preview,
            httpContextAccessor,
            Mock.Of<ILiquidTemplateManager>(),
            Mock.Of<IThemeManager>(),
            shapeTableManager.Object,
            cacheBlock ?? new OpenCacheBlock(),
            HtmlEncoder.Default);
    }

    // A cache block that is open while a shape renders, as inside a dynamic-cache tag.
    private sealed class OpenCacheBlock : ICacheScopeManager
    {
        public List<string> Contexts { get; } = [];

        public List<string> Tags { get; } = [];

        public void AddContexts(params string[] contexts)
            => Contexts.AddRange(contexts);

        public void AddDependencies(params string[] dependencies)
            => Tags.AddRange(dependencies);

        public void EnterScope(CacheContext context)
        {
        }

        public void ExitScope()
        {
        }

        public void WithExpiryOn(DateTimeOffset expiryOn)
        {
        }

        public void WithExpiryAfter(TimeSpan expiryAfter)
        {
        }

        public void WithExpirySliding(TimeSpan expirySliding)
        {
        }
    }
}
