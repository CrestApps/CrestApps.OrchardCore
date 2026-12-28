using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// The one list of what changes the look of the site: what is live, wherever it was added, and the designer's draft.
/// </summary>
public sealed class ThemeDesignOverviewTests : IAsyncLifetime
{
    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Fact]
    public async Task ListAsync_ATemplateThatIsLiveAndInTheDraft_IsOneRow()
    {
        // Arrange
        await _harness.SetLiveTemplateAsync("Footer", "<footer></footer>");
        await _harness.SetLiveTemplateAsync("Menu", "first");
        await _harness.SaveTemplateAsync("Menu", "draft");
        await _harness.SetLiveTemplateAsync("Menu", "newer");

        // Act
        var items = await _harness.Overview.ListAsync();

        // Assert
        Assert.Equal(["Menu", "Footer"], items.Select(item => item.Name));
        Assert.True(items[0].IsLive);
        Assert.True(items[0].HasConflict);
        Assert.Equal(ThemeDesignChangeStatus.Changed, items[0].DraftStatus);
        Assert.Null(items[1].DraftStatus);
    }

    [Theory]
    [InlineData(null, ThemeDesignItemType.Script, ThemeDesignItemShow.All, new[] { "live-script" })]
    [InlineData(null, null, ThemeDesignItemShow.Draft, new[] { "Menu" })]
    [InlineData(null, null, ThemeDesignItemShow.Live, new[] { "live-style", "live-script" })]
    [InlineData("STYLE", null, ThemeDesignItemShow.All, new[] { "live-style" })]
    public async Task ListAsync_FiltersByTypeStateAndText(string search, ThemeDesignItemType? type, ThemeDesignItemShow show, string[] expected)
    {
        // Arrange
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "live-style", Content = "a{}" });
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "live-script", Content = "var a;", Type = SiteResourceType.Script });
        await _harness.SaveTemplateAsync("Menu", "draft");

        // Act
        var items = await _harness.Overview.ListAsync(search, type, show);

        // Assert
        Assert.Equal(expected, items.Select(item => item.Name));
    }

    [Fact]
    public async Task ListAsync_SaysWhyALiveItemChangesNothing()
    {
        // Arrange
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "off", Content = "a{}", Enabled = false });
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "other", Content = "a{}", Themes = ["AnotherTheme"] });
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "used", Content = "a{}", Themes = ["SiteTheme"] });

        // Act
        var items = await _harness.Overview.ListAsync();

        // Assert
        Assert.Equal(
            [ThemeDesignItemNotice.TurnedOff, ThemeDesignItemNotice.OtherTheme, ThemeDesignItemNotice.None],
            items.Select(item => item.Notice));
    }

    [Fact]
    public async Task ListAsync_DescribesTheDraftsVersionOfAStylesheet_AndTheLiveOneWhenTheDraftRemovesIt()
    {
        // Arrange
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "changed", Content = "a{}", Target = SiteResourceTarget.Frontend });
        await _harness.SetLiveResourceAsync(new SiteResource { Name = "removed", Content = "a{}", Target = SiteResourceTarget.Admin });
        var result = await _harness.Drafts.SaveResourceAsync(new SiteResource { Name = "changed", Content = "b{color:red}", Target = SiteResourceTarget.Everywhere });
        Assert.True(result.Succeeded);
        Assert.True((await _harness.Drafts.RemoveResourceAsync("removed")).Succeeded);

        // Act
        var items = await _harness.Overview.ListAsync();

        // Assert
        Assert.Equal([SiteResourceTarget.Everywhere, SiteResourceTarget.Admin], items.Select(item => item.Resource.Target));
    }

    [Fact]
    public async Task ListAsync_WithoutThePermissionOfAKind_ShowsOnlyTheUsersOwnDraftOfIt()
    {
        // Arrange
        await _harness.SetLiveTemplateAsync("Footer", "live");
        await _harness.SaveTemplateAsync("Menu", "draft");
        _harness.SignInWith([SiteResourcesPermissions.ManageSiteResources]);

        // Act
        var item = Assert.Single(await _harness.Overview.ListAsync());

        // Assert
        Assert.Equal("Menu", item.Name);
        Assert.False(item.CanManage);
        Assert.Equal([ThemeDesignChangeKind.SiteResource], await _harness.Overview.GetAddableKindsAsync());
    }
}
