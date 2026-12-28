using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Moq;
using OrchardCore.Security.Permissions;
using LiquidPermissions = OrchardCore.Liquid.Permissions;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ThemeDesignDraftServiceTests : IAsyncLifetime
{
    private const string CompleteLayout = ThemeDesignHarness.CompleteLayout;

    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Fact]
    public async Task SaveTemplateAsync_PutsTheTemplateInTheDraftWithoutPublishingIt()
    {
        // Arrange
        var service = CreateService(ThemeDesignerPermissions.ManageTemplates);

        // Act
        var result = await service.SaveTemplateAsync(ThemeDesignScope.Site, "Layout", CompleteLayout, "Main layout");

        // Assert
        Assert.True(result.Succeeded);
        var draft = await service.GetDraftAsync();
        var template = Assert.Single(draft.Templates);
        Assert.Equal("Layout", template.Name);
        Assert.Equal(ThemeDesignScope.Site, template.Scope);
        Assert.Null(_harness.Templates.Stored);
    }

    [Fact]
    public async Task SaveTemplateAsync_WhenTheLiquidDoesNotParse_KeepsTheDraftUnchanged()
    {
        // Arrange
        IEnumerable<string> errors = ["Unexpected end of tag."];
        _harness.Liquid.Setup(liquid => liquid.Validate(It.IsAny<string>(), out errors)).Returns(false);
        var service = CreateService(ThemeDesignerPermissions.ManageTemplates);

        // Act
        var result = await service.SaveTemplateAsync(ThemeDesignScope.Site, "Layout", "{% if %}", null);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Contains("Unexpected end of tag."));
        Assert.Null(await service.GetDraftAsync());
    }

    [Fact]
    public async Task SaveTemplateAsync_WithoutThePermission_IsRefused()
    {
        // Arrange
        var service = CreateService(SiteResourcesPermissions.ManageSiteResources);

        // Act
        var result = await service.SaveTemplateAsync(ThemeDesignScope.Site, "Layout", "x", null);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(await service.GetDraftAsync());
    }

    [Fact]
    public async Task SaveTemplateAsync_AnAdminTemplateWhileAdminTemplatesAreOff_IsRefused()
    {
        // Arrange
        var service = CreateService(adminTemplatesEnabled: false, ThemeDesignerPermissions.ManageAdminTemplates);

        // Act
        var result = await service.SaveTemplateAsync(ThemeDesignScope.Admin, "Layout", "x", null);

        // Assert
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task SaveTemplateAsync_ALayoutWithoutTheResourceTagsOrTheBody_IsRefused()
    {
        // Arrange
        var service = CreateService(ThemeDesignerPermissions.ManageTemplates);

        // Act
        var result = await service.SaveTemplateAsync(ThemeDesignScope.Site, "Layout", "<html><body>{% render_body %}</body></html>", null);

        // Assert
        Assert.False(result.Succeeded);
        var error = Assert.Single(result.Errors);
        Assert.Contains("FootScript", error);
        Assert.DoesNotContain("render_body", error);
        Assert.Null(await service.GetDraftAsync());
    }

    [Fact]
    public void GetMissingLayoutParts_ACompleteLayout_MissesNothing()
        => Assert.Empty(ThemeDesignChecks.GetMissingLayoutParts(CompleteLayout));

    [Theory]
    [InlineData("Layout", true)]
    [InlineData("layout__home", true)]
    [InlineData("Content", false)]
    [InlineData("LayoutWidget", false)]
    public void IsLayout_RecognizesTheLayoutAndItsAlternates(string name, bool expected)
        => Assert.Equal(expected, ThemeDesignChecks.IsLayout(name));

    [Theory]
    [InlineData("Layout", true)]
    [InlineData("Content_Summary__BlogPost", true)]
    [InlineData("Content__Alias__about-us", true)]
    [InlineData("has space", false)]
    [InlineData("../Layout", false)]
    [InlineData("", false)]
    public void IsValidTemplateName_AcceptsShapeNamesOnly(string name, bool expected)
        => Assert.Equal(expected, ThemeDesignChecks.IsValidTemplateName(name));

    [Fact]
    public async Task RemoveTemplateAsync_APublishedTemplate_IsMarkedForRemoval()
    {
        // Arrange
        await PublishTemplateAsync("Menu", "<ul></ul>");
        var service = CreateService(ThemeDesignerPermissions.ManageTemplates);

        // Act
        var result = await service.RemoveTemplateAsync(ThemeDesignScope.Site, "Menu");

        // Assert
        Assert.True(result.Succeeded);
        var change = Assert.Single((await service.GetChangesAsync()));
        Assert.Equal(ThemeDesignChangeStatus.Removed, change.Status);
    }

    [Fact]
    public async Task RemoveTemplateAsync_ATemplateOnlyTheDraftHas_DropsItFromTheDraft()
    {
        // Arrange
        var service = CreateService(ThemeDesignerPermissions.ManageTemplates);
        await service.SaveTemplateAsync(ThemeDesignScope.Site, "Footer", "<footer></footer>", null);

        // Act
        var result = await service.RemoveTemplateAsync(ThemeDesignScope.Site, "Footer");

        // Assert
        Assert.True(result.Succeeded);
        Assert.Null(await service.GetDraftAsync());
    }

    [Fact]
    public async Task RevertAsync_DropsTheChangeAndLeavesThePublishedTemplate()
    {
        // Arrange
        await PublishTemplateAsync("Layout", "published");
        var service = CreateService(ThemeDesignerPermissions.ManageTemplates);
        await service.SaveTemplateAsync(ThemeDesignScope.Site, "Layout", CompleteLayout, null);

        // Act
        var result = await service.RevertAsync(ThemeDesignChangeKind.SiteTemplate, "layout");

        // Assert
        Assert.True(result.Succeeded);
        Assert.Null(await service.GetDraftAsync());
        Assert.Equal("published", _harness.Templates.Stored.Templates["Layout"].Content);
    }

    [Fact]
    public async Task PublishAsync_AppliesTheTemplatesAndDeletesTheDraft()
    {
        // Arrange
        await PublishTemplateAsync("Menu", "old menu");
        var service = CreateService(ThemeDesignerPermissions.ManageTemplates);
        await service.SaveTemplateAsync(ThemeDesignScope.Site, "Layout", CompleteLayout, "Layout");
        await service.RemoveTemplateAsync(ThemeDesignScope.Site, "Menu");

        // Act
        var result = await _harness.Publisher.PublishAsync();

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(CompleteLayout, _harness.Templates.Stored.Templates["Layout"].Content);
        Assert.False(_harness.Templates.Stored.Templates.ContainsKey("Menu"));
        Assert.Null(await service.GetDraftAsync());
    }

    [Fact]
    public async Task PublishAsync_WhenTheUserCanNoLongerChangeTheResources_PublishesNothing()
    {
        // Arrange
        var designer = CreateService(ThemeDesignerPermissions.ManageTemplates, SiteResourcesPermissions.ManageSiteResources);
        await designer.SaveTemplateAsync(ThemeDesignScope.Site, "Layout", CompleteLayout, null);
        await designer.SaveResourceAsync(new SiteResource { Name = "brand", Content = "body { color: red; }" });
        var restricted = CreateService(ThemeDesignerPermissions.ManageTemplates);

        // Act
        var result = await _harness.Publisher.PublishAsync();

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(_harness.Templates.Stored);
        Assert.Equal(2, (await restricted.GetDraftAsync()).ChangeCount);
        Assert.Null(_harness.Resources.Stored);
    }

    [Fact]
    public async Task SaveResourceAsync_MinifiesTheResourceInTheDraft()
    {
        // Arrange
        var service = CreateService(SiteResourcesPermissions.ManageSiteResources);

        // Act
        var result = await service.SaveResourceAsync(new SiteResource { Name = "brand", Content = "body {\n  color: blue;\n}" });

        // Assert
        Assert.True(result.Succeeded);
        var resource = (await service.GetResourceAsync("brand")).Draft;
        Assert.Equal("body{color:#00f}", resource.ServedContent);
        Assert.False(string.IsNullOrEmpty(resource.Version));
    }

    [Fact]
    public async Task SaveResourceAsync_AScriptThatDoesNotParse_IsRefused()
    {
        // Arrange
        var service = CreateService(SiteResourcesPermissions.ManageSiteResources);

        // Act
        var result = await service.SaveResourceAsync(new SiteResource { Name = "broken", Type = SiteResourceType.Script, Content = "function ( {" });

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(await service.GetDraftAsync());
    }

    [Fact]
    public async Task PublishAsync_CreatesTheDraftsNewResource()
    {
        // Arrange
        var service = CreateService(SiteResourcesPermissions.ManageSiteResources);
        await service.SaveResourceAsync(new SiteResource { Name = "brand", Content = "body { color: red; }", Target = SiteResourceTarget.Everywhere });

        // Act
        var result = await _harness.Publisher.PublishAsync();

        // Assert
        Assert.True(result.Succeeded);
        var resource = _harness.GetLiveResource("brand");
        Assert.Equal("resource-1", resource.ItemId);
        Assert.Equal(SiteResourceTarget.Everywhere, resource.Target);
    }

    [Fact]
    public async Task SaveTemplateAsync_WithoutManageLiquidTemplates_IsRefused()
    {
        // Arrange: Orchard Core's own templates page asks for this permission too.
        _harness.SignInWith([ThemeDesignerPermissions.ManageTemplates]);

        // Act
        var result = await _harness.SaveTemplateAsync("Menu", "<ul></ul>");

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(await _harness.Drafts.GetDraftAsync());
    }

    [Theory]
    [InlineData("{% style name: \"brand\" %}", "stylesheet 'brand'")]
    [InlineData("{% script name: \"brand\" %}", "script 'brand'")]
    [InlineData("{% style name: \"site-colors\", version: \"2\" %}", "version 2 of 'site-colors'")]
    public async Task SaveTemplateAsync_ATemplateAskingForANameNothingDefines_IsRefused(string content, string expected)
    {
        // Arrange: site resources have no version, so asking for one never finds them.
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "site-colors", Content = "a{}" });

        // Act
        var result = await _harness.SaveTemplateAsync("Content__BlogPost", content);

        // Assert
        Assert.Contains(expected, Assert.Single(result.Errors));
        Assert.Null(await _harness.Drafts.GetDraftAsync());
    }

    [Theory]
    [InlineData("{% style name: \"bootstrap\" %}")]
    [InlineData("{% style name: \"site-colors\" %}")]
    [InlineData("{% style name: \"brand\", src: \"/brand.css\" %}{% style name: \"brand\" %}")]
    [InlineData("{% comment %}{% style name: \"brand\" %}{% endcomment %}")]
    public async Task SaveTemplateAsync_ATemplateAskingForWhatIsDefined_IsSaved(string content)
    {
        // Arrange
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "site-colors", Content = "a{}", Enabled = false });

        // Act
        var result = await _harness.SaveTemplateAsync("Content__BlogPost", content);

        // Assert
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task SaveTemplateAsync_ATemplateAskingForAStylesheetOfTheDraft_IsSaved()
    {
        // Arrange
        await _harness.SaveStylesheetAsync("brand");

        // Act
        var result = await _harness.SaveTemplateAsync("Content__BlogPost", "{% style name: \"brand\" %}");

        // Assert
        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task RevertAsync_AStylesheetATemplateOfTheDraftAsksFor_IsRefused()
    {
        // Arrange: without it, every page the designer previews with that template would fail.
        await _harness.SaveStylesheetAsync("brand");
        await _harness.SaveTemplateAsync("Content__BlogPost", "{% style name: \"brand\" %}");

        // Act
        var result = await _harness.Drafts.RevertAsync(ThemeDesignChangeKind.SiteResource, "brand");

        // Assert
        Assert.Contains("'Content__BlogPost' asks for the stylesheet 'brand'", Assert.Single(result.Errors));
        Assert.Equal(2, (await _harness.Drafts.GetDraftAsync()).ChangeCount);
    }

    [Fact]
    public async Task RemoveResourceAsync_AStylesheetALiveTemplateAsksFor_IsRefusedUntilTheTemplateChanges()
    {
        // Arrange
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "brand", Content = "a{}" });
        await _harness.SetLiveTemplateAsync("Menu", "{% style name: \"brand\" %}");

        // Act
        var refused = await _harness.Drafts.RemoveResourceAsync("brand");
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        var accepted = await _harness.Drafts.RemoveResourceAsync("brand");

        // Assert
        Assert.False(refused.Succeeded);
        Assert.True(accepted.Succeeded);
    }

    [Fact]
    public async Task SaveResourceAsync_AStylesheetTurnedIntoAScriptATemplateAsksForAsAStylesheet_IsRefused()
    {
        // Arrange
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "brand", Content = "a{}" });
        await _harness.SetLiveTemplateAsync("Menu", "{% style name: \"brand\" %}");

        // Act
        var result = await _harness.Drafts.SaveResourceAsync(new SiteResource { Name = "brand", Type = SiteResourceType.Script, Content = "var a = 1;" });

        // Assert
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task RevertAsync_WhenTheLiveTemplateFailsAlready_DropsTheChange()
    {
        // Arrange: the live menu asks for a stylesheet that is gone, and the draft's version doesn't.
        await _harness.SetLiveTemplateAsync("Menu", "{% style name: \"gone\" %}");
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");

        // Act
        var result = await _harness.Drafts.RevertAsync(ThemeDesignChangeKind.SiteTemplate, "Menu");

        // Assert
        Assert.Empty(result.Errors);
        Assert.Null(await _harness.Drafts.GetDraftAsync());
    }

    [Fact]
    public async Task RevertAsync_ATemplateWhoseLiveVersionAsksForWhatTheDraftRemoves_IsRefused()
    {
        // Arrange
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "brand", Content = "a{}" });
        await _harness.SetLiveTemplateAsync("Menu", "{% style name: \"brand\" %}");
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.Drafts.RemoveResourceAsync("brand");

        // Act
        var result = await _harness.Drafts.RevertAsync(ThemeDesignChangeKind.SiteTemplate, "Menu");

        // Assert
        Assert.Single(result.Errors);
    }

    [Fact]
    public async Task SaveResourceAsync_AfterThePublishedOneWasRemovedAndAddedAgain_SavesTheDraftsCopy()
    {
        // Arrange: the draft's copy has the id of the stylesheet that is gone.
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "brand", Content = "a{}" });
        await _harness.SaveStylesheetAsync("brand", "a { color: red; }");
        var document = await _harness.Resources.GetOrCreateMutableAsync(null);
        document.Records.Clear();
        await _harness.Resources.UpdateAsync(document);
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "brand", Content = "b{}" });

        // Act
        var opened = await _harness.Drafts.GetResourceAsync("brand");
        opened.Draft.Content = "a { color: blue; }";
        var result = await _harness.Drafts.SaveResourceAsync(opened.Draft);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(_harness.GetLiveResource("brand").ItemId, opened.Draft.ItemId);
        Assert.Equal("a { color: blue; }", (await _harness.Drafts.GetResourceAsync("brand")).Draft.Content);
    }

    [Fact]
    public async Task GetTemplateAsync_TheVersion_ChangesWithWhatIsLiveAndWithTheDraft()
    {
        // Arrange
        await _harness.SetLiveTemplateAsync("Menu", "one");

        // Act
        var opened = await GetMenuVersionAsync();
        var unchanged = await GetMenuVersionAsync();
        await _harness.SetLiveTemplateAsync("Menu", "two");
        var published = await GetMenuVersionAsync();
        await _harness.SaveTemplateAsync("Menu", "three");
        var drafted = await GetMenuVersionAsync();

        // Assert
        Assert.Equal(opened, unchanged);
        Assert.Equal(3, new[] { opened, published, drafted }.Distinct(StringComparer.Ordinal).Count());

        async Task<string> GetMenuVersionAsync()
            => (await _harness.Drafts.GetTemplateAsync(ThemeDesignScope.Site, "Menu")).Version;
    }

    private Task PublishTemplateAsync(string name, string content)
        => _harness.SetLiveTemplateAsync(name, content);

    private ThemeDesignDraftService CreateService(params Permission[] permissions)
        => CreateService(adminTemplatesEnabled: true, permissions);

    // The template permissions are given with the one for Liquid templates, which Orchard Core asks for as well.
    private ThemeDesignDraftService CreateService(bool adminTemplatesEnabled, params Permission[] permissions)
    {
        _harness.SignInWith([.. permissions, LiquidPermissions.ManageLiquidTemplates], adminTemplatesEnabled);

        return _harness.Drafts;
    }
}
