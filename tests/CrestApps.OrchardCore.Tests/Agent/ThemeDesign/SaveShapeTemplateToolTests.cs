using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.Tests.AgenticCommerce;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Documents;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Tests.Agent.ThemeDesign;

/// <summary>
/// The CrestApps Theme defines its own stylesheets inside its layout. A Layout that asked for them by name was saved and
/// then failed every page, and the tool told the model to write exactly those lines.
/// </summary>
public sealed class SaveShapeTemplateToolTests
{
    private readonly Mock<IThemeProfileManager> _profiles = new();
    private readonly Mock<IThemeProfileItemManager> _items = new();

    public SaveShapeTemplateToolTests()
    {
        _items
            .Setup(service => service.SaveAsync(It.IsAny<string>(), It.IsAny<ThemeProfileItem>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ThemeDesignResult.Success("item"));
        SetProfile();
    }

    [Fact]
    public async Task InvokeAsync_LayoutThatDropsStylesheetsMadeInCode_IsRefusedWithoutSuggestingTheirNames()
    {
        // Act
        var result = await SaveAsync("Layout", "{% resources type: \"Stylesheet\" %}{% render_body %}");

        // Assert
        Assert.Contains("creates 'CrestAppsThemeSchemes' in code", result);
        Assert.DoesNotContain("{% style name: \"CrestApps", result);
        Assert.DoesNotContain("{% style name: \"TheTheme", result);
        VerifySaved(Times.Never());
    }

    [Theory]
    [InlineData("Layout")]
    [InlineData("Content__BlogPost")]
    public async Task InvokeAsync_TemplateAskingForANameNothingDefines_IsNotSaved(string templateName)
    {
        // Act
        var result = await SaveAsync(templateName, "{% style name: \"CrestAppsTheme\" %}{% style name: \"bootstrap\" %}");

        // Assert
        Assert.StartsWith("The change was not made: this template asks for 'CrestAppsTheme' by name", result);
        VerifySaved(Times.Never());
    }

    [Fact]
    public async Task InvokeAsync_TemplateAskingForAStylesheetOfTheProfile_IsSaved()
    {
        // Arrange
        SetProfile(new ThemeProfileItem { ItemId = "1", Kind = ThemeProfileItemKinds.Stylesheet, Name = "site-card", Resource = new SiteResource { Name = "site-card" } });

        // Act
        var result = await SaveAsync("Content__BlogPost", "{% style name: \"site-card\" %}");

        // Assert
        Assert.Contains("is saved in the profile 'Holiday'", result);
        VerifySaved(Times.Once());
    }

    [Theory]
    [InlineData("{% style name: \"site-card\" %}", true)]
    [InlineData("{% style name: \"site-old\", version: \"1\" %}", false)]
    public async Task InvokeAsync_AStylesheetOfTheSiteTheProfileLeavesOutOrAskedForWithAVersion_IsNotAccepted(string content, bool hidden)
    {
        // Arrange: both would save and then fail the page.
        SetProfile(hidden ? [new ThemeProfileItem { ItemId = "1", Kind = ThemeProfileItemKinds.Stylesheet, Name = "site-card", Hidden = true }] : []);

        // Act
        var result = await SaveAsync("Content__BlogPost", content, "site-card", "site-old");

        // Assert
        Assert.StartsWith("The change was not made", result);
        VerifySaved(Times.Never());
    }

    [Fact]
    public async Task InvokeAsync_ATemplateSomeoneElseChangedLast_IsNotReplacedWithoutReadingIt()
    {
        // Arrange
        SetProfile(new ThemeProfileItem { ItemId = "1", Kind = ThemeProfileItemKinds.SiteTemplate, Name = "Menu", Content = "<ul></ul>", ModifiedById = "2", ModifiedBy = "sam", Revision = "r1" });

        // Act
        var result = await SaveAsync("Menu", "<ol></ol>");

        // Assert
        Assert.StartsWith("The change was not made: sam changed 'Menu' last.", result);
        VerifySaved(Times.Never());
    }

    [Fact]
    public async Task InvokeAsync_WhenTheSiteHasNoProfile_CreatesOneAndShowsIt()
    {
        // Arrange
        _profiles.Setup(service => service.GetCurrentAsync(It.IsAny<CancellationToken>())).ReturnsAsync((ThemeProfile)null);
        _profiles.Setup(service => service.CreateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(ThemeDesignResult.Success("new"));
        _profiles.Setup(service => service.GetAsync("new", It.IsAny<CancellationToken>())).ReturnsAsync(new ThemeProfile { ProfileId = "new", Name = "New design" });

        // Act
        var result = await SaveAsync("Menu", "<ol></ol>");

        // Assert
        Assert.Contains("is saved in the profile 'New design'", result);
        _profiles.Verify(service => service.SetPreviewAsync("new", It.IsAny<CancellationToken>()), Times.Once);
        _items.Verify(service => service.SaveAsync("new", It.Is<ThemeProfileItem>(item => item.Name == "Menu"), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    private void SetProfile(params ThemeProfileItem[] items)
        => _profiles.Setup(service => service.GetCurrentAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => new ThemeProfile { ProfileId = "p", Name = "Holiday", Items = [.. items] });

    private void VerifySaved(Times times)
        => _items.Verify(service => service.SaveAsync(It.IsAny<string>(), It.IsAny<ThemeProfileItem>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), times);

    private static readonly string[] _registered = ["bootstrap", "bootstrap-rtl", "font-awesome", "theme-head", "theme-manager"];

    private async Task<string> SaveAsync(string name, string content, params string[] published)
    {
        var siteResources = new InMemoryDocumentManager<DictionaryDocument<SiteResource>>();
        var document = new DictionaryDocument<SiteResource>();

        foreach (var resource in published)
        {
            document.Records[resource] = new SiteResource { ItemId = resource, Name = resource };
        }

        await siteResources.UpdateAsync(document);

        var themeLayout = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "Themes", "CrestApps.OrchardCore.CrestAppsTheme", "Views", "Layout.cshtml"));

        var explorer = new Mock<IThemeShapeExplorer>();
        explorer
            .Setup(service => service.GetShapeSourceAsync(It.IsAny<ThemeDesignScope>(), "Layout", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ThemeShapeSource { Content = themeLayout });
        explorer
            .Setup(service => service.ListShapesAsync(It.IsAny<ThemeDesignScope>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(([], 0));

        // Modules register these; the theme's own stylesheets are not registered anywhere.
        var resourceManager = new Mock<IResourceManager>();
        resourceManager
            .Setup(manager => manager.FindResource(It.Is<RequireSettings>(settings => _registered.Contains(settings.Name))))
            .Returns(new ResourceDefinition(new ResourceManifest(), "stylesheet", "bootstrap"));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(explorer.Object)
            .AddSingleton(_profiles.Object)
            .AddSingleton(_items.Object)
            .AddSingleton(resourceManager.Object)
            .AddSingleton<IDocumentManager<DictionaryDocument<SiteResource>>>(siteResources)
            .BuildServiceProvider();

        var arguments = new AIFunctionArguments(new Dictionary<string, object> { ["name"] = name, ["content"] = content })
        {
            Services = services,
        };

        return (await new SaveShapeTemplateTool().InvokeAsync(arguments, TestContext.Current.CancellationToken))?.ToString();
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
