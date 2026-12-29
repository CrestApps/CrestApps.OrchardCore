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
    [Fact]
    public async Task InvokeAsync_LayoutThatDropsStylesheetsMadeInCode_IsRefusedWithoutSuggestingTheirNames()
    {
        // Arrange
        var drafts = new Mock<IThemeDesignDraftService>();

        // Act
        var result = await SaveAsync(drafts, "Layout", "{% resources type: \"Stylesheet\" %}{% render_body %}");

        // Assert
        Assert.Contains("creates 'CrestAppsThemeSchemes' in code", result);
        Assert.DoesNotContain("{% style name: \"CrestApps", result);
        Assert.DoesNotContain("{% style name: \"TheTheme", result);
        drafts.Verify(service => service.SaveTemplateAsync(It.IsAny<ThemeDesignScope>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ThemeTemplateFile>()), Times.Never);
    }

    [Theory]
    [InlineData("Layout")]
    [InlineData("Content__BlogPost")]
    public async Task InvokeAsync_TemplateAskingForANameNothingDefines_IsNotSaved(string templateName)
    {
        // Arrange
        var drafts = new Mock<IThemeDesignDraftService>();

        // Act
        var result = await SaveAsync(drafts, templateName, "{% style name: \"CrestAppsTheme\" %}{% style name: \"bootstrap\" %}");

        // Assert
        Assert.StartsWith("The change was not made: this template asks for 'CrestAppsTheme' by name", result);
        drafts.Verify(service => service.SaveTemplateAsync(It.IsAny<ThemeDesignScope>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ThemeTemplateFile>()), Times.Never);
    }

    [Fact]
    public async Task InvokeAsync_TemplateAskingForAStylesheetOfTheDraft_IsSaved()
    {
        // Arrange
        var drafts = new Mock<IThemeDesignDraftService>();
        drafts
            .Setup(service => service.GetDraftAsync())
            .ReturnsAsync(new ThemeDesignDraft
            {
                Resources = [new SiteResourceDraft { Name = "site-card", Resource = new SiteResource { Name = "site-card" } }],
            });
        drafts
            .Setup(service => service.SaveTemplateAsync(It.IsAny<ThemeDesignScope>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ThemeTemplateFile>()))
            .ReturnsAsync(ThemeDesignResult.Success());

        // Act
        var result = await SaveAsync(drafts, "Content__BlogPost", "{% style name: \"site-card\" %}");

        // Assert
        Assert.Contains("is saved in the draft", result);
    }

    [Theory]
    [InlineData("{% style name: \"site-card\" %}", true)]
    [InlineData("{% style name: \"site-old\", version: \"1\" %}", false)]
    public async Task InvokeAsync_APublishedSiteResourceTheDraftRemovesOrAskedForWithAVersion_IsNotAccepted(string content, bool removed)
    {
        // Arrange: both would save and then fail the page, at publish for a removed one and at once for a version.
        var drafts = new Mock<IThemeDesignDraftService>();
        drafts
            .Setup(service => service.GetDraftAsync())
            .ReturnsAsync(new ThemeDesignDraft
            {
                Resources = removed ? [new SiteResourceDraft { Name = "site-card", Removed = true }] : [],
            });

        // Act
        var result = await SaveAsync(drafts, "Content__BlogPost", content, "site-card", "site-old");

        // Assert
        Assert.StartsWith("The change was not made", result);
        drafts.Verify(service => service.SaveTemplateAsync(It.IsAny<ThemeDesignScope>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ThemeTemplateFile>()), Times.Never);
    }

    private static readonly string[] _registered = ["bootstrap", "bootstrap-rtl", "font-awesome", "theme-head", "theme-manager"];

    private static async Task<string> SaveAsync(Mock<IThemeDesignDraftService> drafts, string name, string content, params string[] published)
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
            .Setup(service => service.GetShapeSourceAsync(It.IsAny<ThemeDesignScope>(), "Layout"))
            .ReturnsAsync(new ThemeShapeSource { Content = themeLayout });
        explorer
            .Setup(service => service.ListShapesAsync(It.IsAny<ThemeDesignScope>(), It.IsAny<string>(), It.IsAny<int>()))
            .ReturnsAsync(([], 0));

        // Modules register these; the theme's own stylesheets are not registered anywhere.
        var resourceManager = new Mock<IResourceManager>();
        resourceManager
            .Setup(manager => manager.FindResource(It.Is<RequireSettings>(settings => _registered.Contains(settings.Name))))
            .Returns(new ResourceDefinition(new ResourceManifest(), "stylesheet", "bootstrap"));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(explorer.Object)
            .AddSingleton(drafts.Object)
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
