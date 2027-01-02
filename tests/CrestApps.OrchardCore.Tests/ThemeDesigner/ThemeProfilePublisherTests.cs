using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using LayersPermissions = OrchardCore.Layers.Permissions;
using Moq;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// What visitors see: one profile as it was when it was last published, or none.
/// </summary>
public sealed class ThemeProfilePublisherTests : IAsyncLifetime
{
    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Fact]
    public async Task GetPlanAsync_AnotherProfileIsPublished_SaysWhatIsTakenDownAndWhatVisitorsStopSeeing()
    {
        // Arrange: the holiday look has another menu, the same footer, no stylesheet, and a banner of its own. The standard
        // look also leaves out one of the site's own templates, which visitors get back.
        await _harness.SetLiveTemplateAsync("Search", "<p>search</p>");
        await _harness.SaveTemplateAsync("Menu", "<ul>standard</ul>");
        await _harness.SaveTemplateAsync("Footer", "<p>footer</p>");
        await _harness.SaveStylesheetAsync("brand");
        Assert.Empty((await _harness.Items.HideAsync(_harness.ProfileId, ThemeProfileItemKinds.SiteTemplate, "Search", TestContext.Current.CancellationToken)).Errors);
        Assert.Empty((await _harness.PublishAsync()).Errors);
        var holiday = await _harness.CreateProfileAsync("Holiday");
        await _harness.SaveTemplateAsync("Menu", "<ul>holiday</ul>", holiday);
        await _harness.SaveTemplateAsync("Footer", "<p>footer</p>", holiday);
        await _harness.SaveTemplateAsync("Banner", "<p>banner</p>", holiday);

        // Act
        var plan = await _harness.Publisher.GetPlanAsync(holiday, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Standard", plan.UnpublishedName);
        Assert.Equal(
            [("Menu", ThemeDesignChangeStatus.Changed), ("brand", ThemeDesignChangeStatus.Removed)],
            plan.UnpublishedItems.Select(item => (item.Name, item.Status)));
        Assert.Equal(["Banner", "Menu", "Search"], plan.PublishedItems.Select(item => item.Name));
    }

    [Fact]
    public async Task GetPlanAsync_NothingElseIsPublished_SaysNothingAboutUnpublishing()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>");
        await _harness.SaveTemplateAsync("Footer", "<p>footer</p>");

        // Act: the first publish, and the next one of the same profile, which has one item less.
        var first = await _harness.Publisher.GetPlanAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        await _harness.PublishAsync();
        await _harness.Items.RemoveAsync(_harness.ProfileId, (await _harness.FindTemplateAsync("Footer")).ItemId, TestContext.Current.CancellationToken);
        await _harness.CommitAsync();
        var again = await _harness.Publisher.GetPlanAsync(_harness.ProfileId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(first.UnpublishedName);
        Assert.Empty(first.UnpublishedItems);
        Assert.Equal(["Footer", "Menu"], first.PublishedItems.Select(item => item.Name));
        Assert.Null(again.UnpublishedName);
        Assert.Empty(again.UnpublishedItems);
        Assert.Equal(("Footer", ThemeDesignChangeStatus.Removed), (Assert.Single(again.PublishedItems).Name, again.PublishedItems[0].Status));
    }

    [Fact]
    public async Task PublishAndUnpublish_EndThePreviewOfWhoDidIt_AndNobodyElses()
    {
        // Arrange: two designers preview the profile.
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.Profiles.SetPreviewAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        _harness.SignInWith(ThemeDesignHarness.Everything, "designer-2");
        await _harness.Profiles.SetPreviewAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Act: the second one publishes, previews again and unpublishes.
        Assert.Empty((await _harness.PublishAsync()).Errors);
        var afterPublish = (await _harness.Profiles.GetSummaryAsync(_harness.ProfileId, TestContext.Current.CancellationToken)).IsPreviewed;
        await _harness.Profiles.SetPreviewAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        var previewing = (await _harness.Profiles.GetSummaryAsync(_harness.ProfileId, TestContext.Current.CancellationToken)).IsPreviewed;
        Assert.Empty((await _harness.Publisher.UnpublishAsync(TestContext.Current.CancellationToken)).Errors);
        await _harness.CommitAsync();
        var afterUnpublish = await _harness.Profiles.GetSummaryAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        _harness.SignInWith(ThemeDesignHarness.Everything);
        var other = (await _harness.Profiles.GetSummaryAsync(_harness.ProfileId, TestContext.Current.CancellationToken)).IsPreviewed;

        // Assert: the profile is still the one the second designer works on.
        Assert.False(afterPublish);
        Assert.True(previewing);
        Assert.False(afterUnpublish.IsPreviewed);
        Assert.True(afterUnpublish.IsCurrent);
        Assert.True(other);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RestoreAsync_EndsThePreviewOnlyWhenVisitorsGetTheVersionToo(bool publish)
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>");
        await _harness.PublishAsync();
        var version = (await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 1, TestContext.Current.CancellationToken)).Versions[0].VersionId;
        await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>");
        await _harness.Profiles.SetPreviewAsync(_harness.ProfileId, TestContext.Current.CancellationToken);

        // Act: visitors see that version already, so publishing it changes nothing for them.
        Assert.Empty((await _harness.Publisher.RestoreAsync(version, publish, TestContext.Current.CancellationToken)).Errors);

        // Assert
        Assert.Equal(!publish, (await _harness.Profiles.GetSummaryAsync(_harness.ProfileId, TestContext.Current.CancellationToken)).IsPreviewed);
    }

    [Fact]
    public async Task PublishAsync_WhenItIsRefused_KeepsThePreview()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.Profiles.SetPreviewAsync(_harness.ProfileId, TestContext.Current.CancellationToken);

        // Act
        var result = await _harness.Publisher.PublishAsync(_harness.ProfileId, "another plan", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.True((await _harness.Profiles.GetSummaryAsync(_harness.ProfileId, TestContext.Current.CancellationToken)).IsPreviewed);
    }

    [Fact]
    public async Task PublishAsync_SwitchesTheWholeSiteToAnotherProfileAndBack()
    {
        // Arrange: the standard look has a menu and a stylesheet, the holiday look only another menu.
        await _harness.SaveTemplateAsync("Menu", "<ul>standard</ul>");
        await _harness.SaveStylesheetAsync("brand");
        await _harness.PublishAsync();
        var holiday = await _harness.CreateProfileAsync("Holiday");
        await _harness.SaveTemplateAsync("Menu", "<ul>holiday</ul>", holiday);

        // Act
        await _harness.PublishAsync(holiday);
        var duringTheHolidays = (await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).Content;
        await _harness.PublishAsync();
        var after = (await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).Content;

        // Assert: nothing of one stays behind in the other, and the site's own templates are never touched.
        Assert.Equal("<ul>holiday</ul>", Assert.Single(duringTheHolidays.Items).Content);
        Assert.Equal(2, after.Items.Count);
        Assert.Equal("<ul>standard</ul>", await _harness.GetPublishedTemplateAsync("Menu"));
        Assert.Null(_harness.GetLiveTemplate("Menu"));
        Assert.Null(_harness.GetLiveResource("brand"));
        _harness.TagCache.Verify(cache => cache.RemoveTagAsync(ThemeProfileContext.PublishedCacheTag), Times.Exactly(3));
    }

    [Fact]
    public async Task PublishAsync_ThenRenderingInTheSameRequest_LeavesTheCacheForTheNextRequestToClear()
    {
        // Arrange: this server rendered a page with the first version.
        await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>");
        await _harness.PublishAsync();
        _harness.SignInWith(ThemeDesignHarness.Everything);
        await _harness.Context.GetActiveAsync(TestContext.Current.CancellationToken);
        _harness.SignInWith(ThemeDesignHarness.Everything);

        // Act
        await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>");
        await _harness.PublishAsync();
        var active = await _harness.Context.GetActiveAsync(TestContext.Current.CancellationToken);

        // Assert: until the commit, another request can still cache a part of a page with the first version.
        Assert.Equal("<ul>two</ul>", Assert.Single(active.Content.Items).Content);
        Assert.True(_harness.Monitor.HasChanged((await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).VersionId));
    }

    [Fact]
    public async Task PublishAsync_ThenEditing_ChangesNothingForVisitorsUntilItIsPublishedAgain()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>");
        await _harness.PublishAsync();

        // Act
        await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>");
        var before = await _harness.GetPublishedTemplateAsync("Menu");
        var summary = await _harness.Profiles.GetSummaryAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        await _harness.PublishAsync();

        // Assert
        Assert.Equal("<ul>one</ul>", before);
        Assert.True(summary.IsPublished && summary.HasUnpublishedChanges);
        Assert.Equal("<ul>two</ul>", await _harness.GetPublishedTemplateAsync("Menu"));
    }

    [Fact]
    public async Task GetPlanAsync_ListsWhatChangesForVisitors()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.SaveTemplateAsync("Content", "<div></div>");
        await _harness.PublishAsync();
        var holiday = await _harness.CreateProfileAsync("Holiday");
        await _harness.SaveTemplateAsync("Menu", "<ul>holiday</ul>", holiday);
        await _harness.SaveTemplateAsync("Footer", "<footer></footer>", holiday);

        // Act
        var plan = await _harness.Publisher.GetPlanAsync(holiday, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(plan.CanPublish);
        Assert.Equal("Standard", plan.PublishedName);
        Assert.Equal(
            [("Content", ThemeDesignChangeStatus.Removed), ("Footer", ThemeDesignChangeStatus.Added), ("Menu", ThemeDesignChangeStatus.Changed)],
            plan.Changes.Select(change => (change.Name, change.Status)).OrderBy(change => change.Name, StringComparer.Ordinal));
    }

    // Who publishes must see that colleagues get a change too, and that the site loses what it has of its own.
    [Fact]
    public async Task GetPlanAsync_TellsWhatChangesForVisitorsFromWhatChangesInTheAdmin()
    {
        // Arrange
        await _harness.SetLiveTemplateAsync("Menu", "<ul>site</ul>");
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.SaveTemplateAsync("Content", "<div></div>");
        await _harness.SaveResourceAsync(new SiteResource { Name = "admin-look", Content = "a{}", Target = SiteResourceTarget.Admin });
        await _harness.SaveResourceAsync(new SiteResource { Name = "brand", Content = "a{}", Target = SiteResourceTarget.Everywhere });

        // Act
        var plan = await _harness.Publisher.GetPlanAsync(_harness.ProfileId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Content", "Menu", "brand"], plan.PublishedItems.Select(change => change.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["admin-look", "brand"], plan.AdminItems.Select(change => change.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Menu", Assert.Single(plan.Changes, change => change.ReplacesSite).Name);
    }

    [Fact]
    public async Task PublishAsync_WhenTheProfileChangedSinceTheReview_AsksToReviewItAgain()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>");
        var plan = await _harness.Publisher.GetPlanAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>");

        // Act
        var result = await _harness.Publisher.PublishAsync(_harness.ProfileId, plan.Token, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(await _harness.GetPublishedTemplateAsync("Menu"));
    }

    [Fact]
    public async Task PublishAsync_ATemplateWhoseStylesheetIsGoneFromTheSite_PublishesNothing()
    {
        // Arrange: the site's own stylesheet was deleted on another page after the profile used it.
        await _harness.SetLiveResourceAsync(new SiteResource { ItemId = "brand", Name = "brand", Content = "a{}" });
        await _harness.SaveTemplateAsync("Menu", "{% style name: \"brand\" %}");
        var document = await _harness.Resources.GetOrCreateMutableAsync(null);
        document.Records.Clear();
        await _harness.Resources.UpdateAsync(document);

        // Act
        var plan = await _harness.Publisher.GetPlanAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        var result = await _harness.PublishAsync();

        // Assert
        Assert.False(plan.CanPublish);
        Assert.Contains("brand", Assert.Single(result.Errors));
        Assert.Null(await _harness.GetPublishedTemplateAsync("Menu"));
    }

    [Fact]
    public async Task PublishAsync_WithoutThePermissionOfAKindThatChanges_PublishesNothing()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.SaveStylesheetAsync("brand");
        _harness.SignInWith([.. ThemeDesignHarness.Everything.Except([SiteResourcesPermissions.ManageSiteResources])]);

        // Act
        var result = await _harness.PublishAsync();

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(await _harness.GetPublishedTemplateAsync("Menu"));
    }

    [Fact]
    public async Task UnpublishAsync_ShowsTheThemeAsItIsAndKeepsTheProfile()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.PublishAsync();

        // Act
        var result = await _harness.Publisher.UnpublishAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Null(await _harness.GetPublishedTemplateAsync("Menu"));
        Assert.NotNull(await _harness.FindTemplateAsync("Menu"));
        Assert.True((await _harness.PublishAsync()).Succeeded);
    }

    /// <summary>
    /// Orchard Core fails every page whose template asks by name for a stylesheet nothing defines.
    /// </summary>
    [Fact]
    public async Task UnpublishAsync_AStylesheetTheSitesOwnTemplateAsksFor_IsRefused()
    {
        // Arrange
        await _harness.SaveStylesheetAsync("brand");
        Assert.Empty((await _harness.PublishAsync()).Errors);
        await _harness.SetLiveTemplateAsync("Menu", """{% style name: "brand" %}""");

        // Act
        var result = await _harness.Publisher.UnpublishAsync(TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Assert
        Assert.Contains("brand", Assert.Single(result.Errors));
        Assert.Equal(_harness.ProfileId, (await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).ProfileId);
    }

    [Fact]
    public async Task RestoreAsync_AndPublishWhenThatIsRefused_LeavesTheProfileAsItWas()
    {
        // Arrange: two published versions, and work after them that nobody published yet.
        await _harness.AddLayerAsync();
        var banner = _harness.CreateWidget("Banner", position: 1);
        banner.ItemId = (await _harness.SaveAsync(banner)).Id;
        Assert.Empty((await _harness.PublishAsync()).Errors);

        foreach (var position in new[] { 2, 3 })
        {
            var moved = _harness.CreateWidget("Banner", position: position);
            moved.ItemId = banner.ItemId;
            Assert.Empty((await _harness.SaveAsync(moved)).Errors);

            if (position == 2)
            {
                Assert.Empty((await _harness.PublishAsync()).Errors);
            }
        }

        var first = (await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 10, TestContext.Current.CancellationToken)).Versions[^1];
        _harness.SignInWith([LayersPermissions.ManageLayers, CommonPermissions.EditContent]);

        // Act
        var result = await _harness.Publisher.RestoreAsync(first.VersionId, publish: true, cancellationToken: TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Assert
        Assert.Contains("you may not publish content of the type 'Notice'", Assert.Single(result.Errors));
        Assert.Equal(3, _harness.Widgets.Read((await _harness.GetContentAsync()).FindById(banner.ItemId)).Position);
    }

    [Fact]
    public async Task RestoreAsync_AndPublishTheVersionEveryoneSees_TakesTheProfileBack()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>");
        await _harness.PublishAsync();
        await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>");
        var version = Assert.Single((await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 10, TestContext.Current.CancellationToken)).Versions);

        // Act
        var result = await _harness.Publisher.RestoreAsync(version.VersionId, publish: true, cancellationToken: TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal("<ul>one</ul>", (await _harness.FindTemplateAsync("Menu")).Content);
    }

    [Fact]
    public async Task RestoreItemAsync_WhenItWasTakenOutAndAddedAgain_TakesThePlaceOfTheNewOne()
    {
        // Arrange
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>")).Id;
        await _harness.PublishAsync();
        await _harness.Items.RemoveAsync(_harness.ProfileId, menu, TestContext.Current.CancellationToken);
        await _harness.CommitAsync();
        await _harness.SaveTemplateAsync("Menu", "<ul>again</ul>");
        var version = Assert.Single((await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 10, TestContext.Current.CancellationToken)).Versions);

        // Act
        var result = await _harness.Publisher.RestoreItemAsync(version.VersionId, menu, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(result.Errors);
        var item = Assert.Single((await _harness.GetContentAsync()).Items);
        Assert.Equal((menu, "<ul>one</ul>"), (item.ItemId, item.Content));
    }

    /// <summary>
    /// The rules of a kind come with its feature. While that is off nobody checks who may change such items, so only
    /// someone who may do everything can.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PublishAndUnpublish_ItemsOfAFeatureThatIsOff_NeedSomeoneWhoMayDoEverything(bool mayDoEverything)
    {
        // Arrange: the widget is published, and then taken out of the profile.
        await _harness.AddLayerAsync();
        var banner = (await _harness.SaveAsync(_harness.CreateWidget("Banner"))).Id;
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        Assert.Empty((await _harness.PublishAsync()).Errors);
        Assert.Empty((await _harness.Items.RemoveAsync(_harness.ProfileId, banner, TestContext.Current.CancellationToken)).Errors);
        await _harness.CommitAsync();

        _harness.HasLayers = false;
        _harness.SignInWith(mayDoEverything
            ? [.. ThemeDesignHarness.Everything, new Permission("ChangeAppearanceItemsOfMissingFeatures")]
            : ThemeDesignHarness.Everything);

        // Act
        var published = await _harness.PublishAsync();
        var unpublished = await _harness.Publisher.UnpublishAsync(TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Assert
        Assert.Equal(mayDoEverything, published.Succeeded);
        Assert.Equal(mayDoEverything, unpublished.Succeeded);
        Assert.Equal(mayDoEverything, (await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).ProfileId is null);
        Assert.All(published.Errors.Concat(unpublished.Errors), error => Assert.Contains("is off", error));
    }

    /// <summary>
    /// The page of a profile offers to take such an item out to the same people, as nothing else can be done with it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ListAsync_AnItemOfAFeatureThatIsOff_CanOnlyBeTakenOutByWhoMayDoEverything(bool mayDoEverything)
    {
        // Arrange
        await _harness.AddLayerAsync();
        await _harness.SaveAsync(_harness.CreateWidget("Banner"));
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");

        _harness.HasLayers = false;
        _harness.SignInWith(mayDoEverything
            ? [.. ThemeDesignHarness.Everything, new Permission("ChangeAppearanceItemsOfMissingFeatures")]
            : ThemeDesignHarness.Everything);

        // Act
        var rows = await _harness.Items.ListAsync(_harness.ProfileId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var banner = Assert.Single(rows, row => row.Item.Name == "Banner");
        var menu = Assert.Single(rows, row => row.Item.Name == "Menu");
        Assert.False(banner.CanManage);
        Assert.Equal(mayDoEverything, banner.CanTakeOut);
        Assert.True(menu.CanManage);
        Assert.True(menu.CanTakeOut);
        Assert.Equal(mayDoEverything, (await _harness.Items.RemoveAsync(_harness.ProfileId, banner.Item.ItemId, TestContext.Current.CancellationToken)).Succeeded);
    }

    [Fact]
    public async Task PublishAsync_WhenTheItemsOfAFeatureThatIsOffAreTheSame_IsNotInTheWay()
    {
        // Arrange
        await _harness.AddLayerAsync();
        await _harness.SaveAsync(_harness.CreateWidget("Banner"));
        Assert.Empty((await _harness.PublishAsync()).Errors);
        _harness.HasLayers = false;
        _harness.SignInWith(ThemeDesignHarness.Everything);
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");

        // Act
        var result = await _harness.PublishAsync();

        // Assert
        Assert.Empty(result.Errors);
        Assert.Single((await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).Content.OfKind(ThemeProfileItemKinds.Widget));
    }

    [Fact]
    public async Task RestoreAsync_TakesTheWholeProfileBackAndPublishesOnlyWhenAsked()
    {
        // Arrange: the first version has a menu, the second another menu and a stylesheet.
        await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>");
        await _harness.PublishAsync();
        await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>");
        await _harness.SaveStylesheetAsync("brand");
        await _harness.PublishAsync();
        var versions = (await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 10, TestContext.Current.CancellationToken)).Versions;

        // Act
        await _harness.Publisher.RestoreAsync(versions[1].VersionId, publish: false, cancellationToken: TestContext.Current.CancellationToken);
        await _harness.CommitAsync();
        var inProfile = (await _harness.GetContentAsync()).Items;
        var stillPublished = await _harness.GetPublishedTemplateAsync("Menu");
        await _harness.Publisher.RestoreAsync(versions[1].VersionId, publish: true, cancellationToken: TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Assert
        Assert.Equal([2, 1], versions.Select(version => version.Number));
        Assert.Equal("<ul>one</ul>", Assert.Single(inProfile).Content);
        Assert.Equal("<ul>two</ul>", stillPublished);
        Assert.Equal("<ul>one</ul>", await _harness.GetPublishedTemplateAsync("Menu"));
    }

    [Fact]
    public async Task RestoreItemAsync_TakesOneItemBackAndLeavesTheOthers()
    {
        // Arrange
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>")).Id;
        await _harness.SaveTemplateAsync("Content", "<div>one</div>");
        await _harness.PublishAsync();
        await _harness.Items.RemoveAsync(_harness.ProfileId, menu, TestContext.Current.CancellationToken);
        await _harness.SaveTemplateAsync("Content", "<div>two</div>");
        var version = (await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 10, TestContext.Current.CancellationToken)).Versions[0];

        // Act
        var result = await _harness.Publisher.RestoreItemAsync(version.VersionId, menu, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("<ul>one</ul>", (await _harness.FindTemplateAsync("Menu")).Content);
        Assert.Equal("<div>two</div>", (await _harness.FindTemplateAsync("Content")).Content);
    }

    [Fact]
    public async Task ListVersionsAsync_ManyPublishes_KeepsOnlyTheNewest()
    {
        // Act
        for (var i = 1; i <= 52; i++)
        {
            await _harness.SaveTemplateAsync("Menu", $"<ul>{i}</ul>");
            await _harness.PublishAsync();
        }

        // Assert
        var page = await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 100, TestContext.Current.CancellationToken);
        Assert.Equal((50, 52), (page.TotalCount, page.Versions[0].Number));
        Assert.True(page.Versions[0].IsLive);

        // The database gives the time back without a kind, and the pages then showed UTC as if it were local.
        Assert.Equal(DateTimeKind.Utc, page.Versions[0].PublishedUtc.Kind);
    }
}
