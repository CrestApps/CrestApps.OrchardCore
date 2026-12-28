using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// What a publish keeps, on a real SQLite store, and bringing it back.
/// </summary>
public sealed class ThemeDesignHistoryTests : IAsyncLifetime
{
    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Fact]
    public async Task PublishAsync_TheFirstTime_KeepsThatNothingWasThere()
    {
        // Act
        await PublishAsync("Menu", "first");

        // Assert
        var versions = await _harness.ListVersionsAsync("menu");
        Assert.Equal([ThemeDesignVersionSource.Published, ThemeDesignVersionSource.Original], versions.Select(version => version.Source));
        Assert.Equal([false, true], versions.Select(version => version.Removed));
        Assert.Equal([true, false], versions.Select(version => version.IsLive));
        Assert.Equal(["designer", null], versions.Select(version => version.UserName));
        Assert.All(versions, version => Assert.Equal(DateTimeKind.Utc, version.RecordedUtc.Kind));
    }

    [Fact]
    public async Task RestoreAsync_AnEarlierVersion_MakesItLiveAndKeepsWhatItReplaced()
    {
        // Arrange
        await PublishAsync("Menu", "first");
        await PublishAsync("Menu", "second");
        var first = (await _harness.ListVersionsAsync("Menu"))[1];

        // Act
        var result = await RestoreAsync(first.VersionId);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal("first", _harness.GetLiveTemplate("Menu"));
        var versions = await _harness.ListVersionsAsync("Menu");
        Assert.Equal(
            [ThemeDesignVersionSource.Restored, ThemeDesignVersionSource.Published, ThemeDesignVersionSource.Published, ThemeDesignVersionSource.Original],
            versions.Select(version => version.Source));
        Assert.Equal("second", (await _harness.History.GetAsync(versions[1].VersionId)).Content);
    }

    [Fact]
    public async Task RestoreAsync_NothingWasThere_RemovesTheTemplate()
    {
        // Arrange
        await PublishAsync("Menu", "first");
        var nothing = (await _harness.ListVersionsAsync("Menu"))[1];

        // Act
        await RestoreAsync(nothing.VersionId);

        // Assert
        Assert.Null(_harness.GetLiveTemplate("Menu"));
        Assert.False((await _harness.History.ListAsync(ThemeDesignChangeKind.SiteTemplate, "Menu", 0, 10)).IsLive);
    }

    [Fact]
    public async Task RestoreAsync_TheLiveVersion_ChangesNothing()
    {
        // Arrange
        await PublishAsync("Menu", "first");
        var live = (await _harness.ListVersionsAsync("Menu"))[0];

        // Act
        var result = await RestoreAsync(live.VersionId);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(2, (await _harness.ListVersionsAsync("Menu")).Count);
    }

    [Fact]
    public async Task RestoreAsync_AVersionAskingForAStylesheetThatIsGone_IsRefused()
    {
        // Arrange: the menu stopped asking for the stylesheet, and then the stylesheet was removed.
        await _harness.SaveStylesheetAsync("brand");
        await PublishAsync("Menu", "{% style name: \"brand\" %}");
        await PublishAsync("Menu", "plain");
        await _harness.History.RemoveAsync(ThemeDesignChangeKind.SiteResource, "brand");
        await _harness.Session.SaveChangesAsync(TestContext.Current.CancellationToken);
        var old = (await _harness.ListVersionsAsync("Menu"))[1];
        var stylesheet = (await _harness.ListVersionsAsync("brand", ThemeDesignChangeKind.SiteResource))[1];

        // Act
        var refused = await RestoreAsync(old.VersionId);
        var stylesheetRestored = await RestoreAsync(stylesheet.VersionId);
        var restored = await RestoreAsync(old.VersionId);

        // Assert
        Assert.Contains("asks for the stylesheet 'brand'", Assert.Single(refused.Errors));
        Assert.Empty(stylesheetRestored.Errors);
        Assert.Empty(restored.Errors);
    }

    [Fact]
    public async Task RemoveAsync_AStylesheetALiveTemplateAsksFor_IsRefused()
    {
        // Arrange
        await _harness.SaveStylesheetAsync("brand");
        await PublishAsync("Menu", "{% style name: \"brand\" %}");

        // Act
        var result = await _harness.History.RemoveAsync(ThemeDesignChangeKind.SiteResource, "brand");

        // Assert
        Assert.False(result.Succeeded);
        Assert.NotNull(_harness.GetLiveResource("brand"));
    }

    [Fact]
    public async Task RemoveAsync_AStylesheetTheDesignersDraftAsksFor_IsRefusedUnlessTheDraftHasItsOwn()
    {
        // Arrange: nothing live asks for the stylesheet, but every page the designer previews would fail without it.
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "brand", Content = "a{}" });
        await _harness.SaveTemplateAsync("Menu", "{% style name: \"brand\" %}");

        // Act
        var refused = await _harness.History.RemoveAsync(ThemeDesignChangeKind.SiteResource, "brand");
        await _harness.SaveStylesheetAsync("brand");
        var accepted = await _harness.History.RemoveAsync(ThemeDesignChangeKind.SiteResource, "brand");

        // Assert
        Assert.Equal(
            "Your draft needs what is live now. The template 'Menu' in your draft asks for the stylesheet 'brand'. Edit that template so it no longer asks for it, or drop it from your draft first.",
            Assert.Single(refused.Errors));
        Assert.Empty(accepted.Errors);
        Assert.Null(_harness.GetLiveResource("brand"));
    }

    [Fact]
    public async Task RestoreAsync_AVersionAskingForAStylesheetTheDesignersDraftRemoves_IsRefusedUntilThatChangeIsDropped()
    {
        // Arrange: the menu stopped asking for the stylesheet, and the draft removes the stylesheet.
        await _harness.SaveStylesheetAsync("brand");
        await PublishAsync("Menu", "{% style name: \"brand\" %}");
        await PublishAsync("Menu", "plain");
        await _harness.Drafts.RemoveResourceAsync("brand");
        var old = (await _harness.ListVersionsAsync("Menu"))[1];

        // Act
        var refused = await RestoreAsync(old.VersionId);
        var dropped = await _harness.Drafts.RevertAsync(ThemeDesignChangeKind.SiteResource, "brand");
        var restored = await RestoreAsync(old.VersionId);

        // Assert
        Assert.Equal(
            "Your draft needs what is live now. This version of the template 'Menu' asks for the stylesheet 'brand', which your draft takes away. Drop the change to 'brand' from your draft first.",
            Assert.Single(refused.Errors));
        Assert.Empty(dropped.Errors);
        Assert.Empty(restored.Errors);
    }

    [Fact]
    public async Task RestoreAsync_ASiteResource_BringsItsSettingsBack()
    {
        // Arrange
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "brand", Content = "a{}", Target = SiteResourceTarget.Everywhere, Position = 7, ServedContent = "a{}", Version = "v" });
        await _harness.SaveStylesheetAsync("brand", "b { color: red; }");
        await _harness.PublishAsync("SiteResource:brand");
        var original = (await _harness.ListVersionsAsync("brand", ThemeDesignChangeKind.SiteResource))[1];

        // Act
        var result = await RestoreAsync(original.VersionId);

        // Assert
        Assert.Empty(result.Errors);
        var live = _harness.GetLiveResource("brand");
        Assert.Equal("a{}", live.Content);
        Assert.Equal(SiteResourceTarget.Everywhere, live.Target);
        Assert.Equal(7, live.Position);
        Assert.Null((await _harness.History.GetAsync(original.VersionId)).Resource.ServedContent);
    }

    [Fact]
    public async Task ListAsync_WhenTheLiveTemplateWasChangedOnAnotherPage_SaysSoAndKeepsItWhenItIsReplaced()
    {
        // Arrange
        await PublishAsync("Menu", "ours");
        await _harness.SetLiveTemplateAsync("Menu", "changed elsewhere");

        // Act
        var before = await _harness.History.ListAsync(ThemeDesignChangeKind.SiteTemplate, "Menu", 0, 10);
        await RestoreAsync(before.Versions[0].VersionId);
        var after = await _harness.History.ListAsync(ThemeDesignChangeKind.SiteTemplate, "Menu", 0, 10);

        // Assert
        Assert.True(before.ChangedElsewhere);
        Assert.DoesNotContain(before.Versions, version => version.IsLive);
        Assert.False(after.ChangedElsewhere);
        Assert.Equal("ours", _harness.GetLiveTemplate("Menu"));
        Assert.Equal(ThemeDesignVersionSource.ChangedElsewhere, after.Versions[1].Source);
        Assert.Equal("changed elsewhere", (await _harness.History.GetAsync(after.Versions[1].VersionId)).Content);
    }

    [Fact]
    public async Task PublishAsync_ManyTimes_KeepsOnlyTheNewestVersions()
    {
        // Act
        for (var i = 1; i <= ThemeDesignHistoryStore.MaxVersions + 5; i++)
        {
            await PublishAsync("Menu", $"version {i}");
        }

        // Assert
        var page = await _harness.History.ListAsync(ThemeDesignChangeKind.SiteTemplate, "Menu", 0, 100);
        Assert.Equal(ThemeDesignHistoryStore.MaxVersions, page.TotalCount);
        Assert.Equal($"version {ThemeDesignHistoryStore.MaxVersions + 5}", (await _harness.History.GetAsync(page.Versions[0].VersionId)).Content);
        Assert.Equal("version 6", (await _harness.History.GetAsync(page.Versions[^1].VersionId)).Content);
    }

    [Fact]
    public async Task History_WithoutThePermission_ShowsAndRestoresNothing()
    {
        // Arrange
        await PublishAsync("Menu", "first");
        await PublishAsync("Menu", "second");
        var first = (await _harness.ListVersionsAsync("Menu"))[1];
        _harness.SignInWith([ThemeDesignerPermissions.ManageTemplates]);

        // Act
        var page = await _harness.History.ListAsync(ThemeDesignChangeKind.SiteTemplate, "Menu", 0, 10);
        var version = await _harness.History.GetAsync(first.VersionId);
        var result = await RestoreAsync(first.VersionId);

        // Assert
        Assert.Null(page);
        Assert.Null(version);
        Assert.False(result.Succeeded);
        Assert.Equal("second", _harness.GetLiveTemplate("Menu"));
    }

    private async Task PublishAsync(string name, string content)
    {
        Assert.Empty((await _harness.SaveTemplateAsync(name, content)).Errors);
        Assert.Empty((await _harness.PublishAsync($"SiteTemplate:{name}")).Errors);
    }

    private async Task<CrestApps.OrchardCore.ThemeDesigner.Services.ThemeDesignResult> RestoreAsync(string versionId)
    {
        var result = await _harness.History.RestoreAsync(versionId);

        await _harness.Session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }
}
