using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Templates.Models;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// Publishing some changes of a draft: what goes along, what is refused, and what is never overwritten without asking.
/// </summary>
public sealed class ThemeDesignPublisherTests : IAsyncLifetime
{
    private const string AsksForBrand = "{% style name: \"brand\" %}";

    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Fact]
    public async Task PublishAsync_OneChange_LeavesTheOthersInTheDraft()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.SaveTemplateAsync("Footer", "<footer></footer>");

        // Act
        var result = await _harness.PublishAsync("SiteTemplate:Menu");

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal("<ul></ul>", _harness.GetLiveTemplate("Menu"));
        Assert.Null(_harness.GetLiveTemplate("Footer"));
        Assert.Equal("Footer", Assert.Single((await _harness.Drafts.GetDraftAsync()).Templates).Name);
    }

    [Fact]
    public async Task PublishAsync_ATemplateStartedFromAThemesFile_RemembersTheFileUntilTheTemplateIsRemoved()
    {
        // Arrange
        var file = new ThemeTemplateFile { ExtensionId = "TheBlogTheme", RelativePath = "Views/Menu.liquid", Hash = "ABC" };
        await _harness.Drafts.SaveTemplateAsync(ThemeDesignScope.Site, "Menu", "<ul></ul>", null, file);

        // Act: a later edit by hand keeps where it came from.
        await _harness.SaveTemplateAsync("Menu", "<ol></ol>");
        await _harness.PublishAsync("SiteTemplate:Menu");
        var kept = _harness.Overrides.Stored.Overrides["Menu"];
        await _harness.History.RemoveAsync(ThemeDesignChangeKind.SiteTemplate, "Menu");

        // Assert
        Assert.Equal((file.ExtensionId, file.RelativePath, file.Hash), (kept.ExtensionId, kept.RelativePath, kept.Hash));
        Assert.Empty(_harness.Overrides.Stored.Overrides);
    }

    [Fact]
    public async Task PublishAsync_ATemplateAskingForADraftStylesheet_TakesTheStylesheetAndWhatItDependsOnAlong()
    {
        // Arrange
        await _harness.SaveStylesheetAsync("brand-base");
        await _harness.SaveStylesheetAsync("brand", dependencies: "brand-base");
        await _harness.SaveStylesheetAsync("unrelated");
        await _harness.SaveTemplateAsync("Menu", AsksForBrand);

        // Act
        var plan = await _harness.Publisher.GetPlanAsync(["SiteTemplate:Menu"]);
        var result = await _harness.PublishAsync("SiteTemplate:Menu");

        // Assert
        Assert.Equal(["Menu", "brand", "brand-base"], plan.Items.Select(item => item.Change.Name));
        Assert.Equal([true, false, false], plan.Items.Select(item => item.RequiredBecause is null));
        Assert.True(result.Succeeded);
        Assert.NotNull(_harness.GetLiveResource("brand"));
        Assert.NotNull(_harness.GetLiveResource("brand-base"));
        Assert.Null(_harness.GetLiveResource("unrelated"));
    }

    [Fact]
    public async Task PublishAsync_OnlyTheStylesheet_DoesNotNeedTheTemplate()
    {
        // Arrange
        await _harness.SaveStylesheetAsync("brand");
        await _harness.SaveTemplateAsync("Menu", AsksForBrand);

        // Act
        var plan = await _harness.Publisher.GetPlanAsync(["SiteResource:brand"]);

        // Assert
        Assert.Equal("brand", Assert.Single(plan.Items).Change.Name);
        Assert.True(plan.CanPublish);
    }

    [Fact]
    public async Task GetPlanAsync_RemovingAStylesheetALiveTemplateAsksFor_TakesTheTemplatesOwnChangeAlong()
    {
        // Arrange: the live menu asks for the stylesheet, and the draft's menu no longer does.
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "brand", Content = "a{}" });
        await _harness.SetLiveTemplateAsync("Menu", AsksForBrand);
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.Drafts.RemoveResourceAsync("brand");

        // Act
        var plan = await _harness.Publisher.GetPlanAsync(["SiteResource:brand"]);

        // Assert
        Assert.True(plan.CanPublish);
        Assert.Contains("'brand'", plan.Items.Single(item => item.Change.Name == "Menu").RequiredBecause);
    }

    [Fact]
    public async Task PublishAsync_ATemplateWhoseStylesheetIsGoneFromTheSite_PublishesNothing()
    {
        // Arrange: the stylesheet was live when the template was saved, and was removed on another page since.
        await _harness.SetLiveResourceAsync(new SiteResource { ItemId = "brand-id", Name = "brand", Content = "a{}" });
        await _harness.SaveTemplateAsync("Menu", AsksForBrand);
        await _harness.SaveTemplateAsync("Footer", "<footer></footer>");
        await RemoveLiveResourceAsync("brand-id");

        // Act
        var result = await _harness.Publisher.PublishAsync();

        // Assert
        Assert.Contains("'Menu' asks for the stylesheet 'brand'", Assert.Single(result.Errors));
        Assert.Null(_harness.Templates.Stored);
        Assert.Equal(2, (await _harness.Drafts.GetDraftAsync()).ChangeCount);
    }

    [Fact]
    public async Task PublishAsync_WhenAnotherLiveTemplateFailsAlready_IsNotBlamedForIt()
    {
        // Arrange
        await _harness.SetLiveTemplateAsync("Broken", "{% style name: \"never-defined\" %}");
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");

        // Act
        var result = await _harness.PublishAsync("SiteTemplate:Menu");

        // Assert
        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task PublishAsync_TwoStylesheetsThatTradeADependency_ArePublishedTogether()
    {
        // Arrange: checked against what is live, each alone would close a loop.
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "first", Content = "a{}", Dependencies = ["second"] });
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "second", Content = "b{}" });
        await _harness.SaveStylesheetAsync("first");
        await _harness.SaveStylesheetAsync("second", dependencies: "first");

        // Act
        var alone = await _harness.Publisher.GetPlanAsync(["SiteResource:second"]);
        var together = await _harness.Publisher.PublishAsync();

        // Assert
        Assert.False(alone.CanPublish);
        Assert.Empty(together.Errors);
        Assert.Equal(["first"], _harness.GetLiveResource("second").Dependencies);
    }

    [Fact]
    public async Task PublishAsync_WhenTheLiveTemplateChangedSinceTheDraft_NeedsAConfirmation()
    {
        // Arrange: someone saves the template on Orchard Core's own page after the draft change was started.
        await _harness.SetLiveTemplateAsync("Menu", "first");
        await _harness.SaveTemplateAsync("Menu", "draft");
        await _harness.SetLiveTemplateAsync("Menu", "newer");

        // Act
        var unconfirmed = await _harness.Publisher.PublishAsync();
        var plan = await _harness.Publisher.GetPlanAsync();
        var liveBefore = _harness.GetLiveTemplate("Menu");
        var confirmed = await _harness.Publisher.PublishAsync(null, plan.Token);

        // Assert
        Assert.Contains("'Menu' was changed on the site", Assert.Single(unconfirmed.Errors));
        Assert.Equal("newer", liveBefore);
        Assert.True(Assert.Single(plan.Items).HasConflict);
        Assert.True(confirmed.Succeeded);
        Assert.Equal("draft", _harness.GetLiveTemplate("Menu"));
        await _harness.Session.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.Contains(await _harness.ListVersionsAsync("Menu"), version => version.Source == ThemeDesignVersionSource.Original && version.Length == "newer".Length);
    }

    [Theory]
    [InlineData("first\r\nline", false)]
    [InlineData("draft", false)]
    [InlineData("newer", true)]
    public async Task GetPlanAsync_ALiveTemplateSavedAgain_IsAConflictOnlyWhenItReallyDiffers(string live, bool expected)
    {
        // Arrange: a browser posts other line endings, and someone may have published the same text.
        await _harness.SetLiveTemplateAsync("Menu", "first\nline");
        await _harness.SaveTemplateAsync("Menu", "draft");
        await _harness.SetLiveTemplateAsync("Menu", live);

        // Act
        var plan = await _harness.Publisher.GetPlanAsync();

        // Assert
        Assert.Equal(expected, plan.HasConflicts);
    }

    [Fact]
    public async Task PublishAsync_WhenTheDraftChangedSinceTheReview_AsksToReviewItAgain()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "reviewed");
        var plan = await _harness.Publisher.GetPlanAsync(["SiteTemplate:Menu"]);
        await _harness.SaveTemplateAsync("Menu", "not reviewed");

        // Act
        var result = await _harness.Publisher.PublishAsync(["SiteTemplate:Menu"], plan.Token);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(_harness.GetLiveTemplate("Menu"));
    }

    [Fact]
    public async Task PublishAsync_AStylesheetAnotherModulesRuleRefuses_IsNeitherPublishedNorSaved()
    {
        // Arrange: the rule comes in after the change was drafted.
        await _harness.SaveStylesheetAsync("brand");
        _harness.AddedRule = _ => "Not allowed here.";

        // Act
        var published = await _harness.PublishAsync("SiteResource:brand");
        var saved = await _harness.SaveStylesheetAsync("other");

        // Assert
        Assert.Equal(["brand: Not allowed here."], published.Errors);
        Assert.Equal(["Not allowed here."], saved.Errors);
        Assert.Null(_harness.GetLiveResource("brand"));
    }

    [Fact]
    public async Task PublishAsync_AfterThePermissionIsGone_PublishesNothing()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        _harness.SignInWith([ThemeDesignerPermissions.ManageTemplates]);

        // Act
        var result = await _harness.PublishAsync("SiteTemplate:Menu");

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(_harness.GetLiveTemplate("Menu"));
    }

    [Fact]
    public async Task PublishAsync_ARemovedTemplate_ForgetsThatItWasCloned()
    {
        // Arrange: Orchard Core would otherwise take a later template of the same name for the clone.
        await _harness.SetLiveTemplateAsync("Menu", "cloned");
        var overrides = new TemplateOverridesDocument();
        overrides.Overrides["Menu"] = new TemplateOverride();
        await _harness.Overrides.UpdateAsync(overrides);
        await _harness.Drafts.RemoveTemplateAsync(ThemeDesignScope.Site, "Menu");

        // Act
        await _harness.PublishAsync("SiteTemplate:Menu");

        // Assert
        Assert.Null(_harness.GetLiveTemplate("Menu"));
        Assert.Empty(_harness.Overrides.Stored.Overrides);
    }

    private async Task RemoveLiveResourceAsync(string itemId)
    {
        var document = await _harness.Resources.GetOrCreateMutableAsync(null);
        document.Records.Remove(itemId);
        await _harness.Resources.UpdateAsync(document);
    }
}
